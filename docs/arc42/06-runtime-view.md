# 6. Runtime View

## 6.1 Register a Customer

A garage employee registers a new customer through the web application.

![Register Customer](img/06-register-customer.png)

*Diagram source: [diagrams/06-register-customer.puml](diagrams/06-register-customer.puml)*

1. Employee submits the customer form in the WebApp. The antiforgery token in the form is validated.
2. WebApp creates the customer id once and sends a `RegisterCustomer` command to the Customer Management API via HTTP POST. The POST is **not** retried ([ADR-0016](../ADRs/0016-webapp-http-resilience.md)).
3. The API validates the command. Invalid input → 400 `ValidationProblemDetails`; an existing customer id → 409. The WebApp shows the message above the form.
4. The API stores the customer and a `CustomerRegistered` outbox message in **one transaction**, returns, and signals the outbox dispatcher. The request doesn't wait for RabbitMQ.
5. The `OutboxDispatcher` publishes the event to RabbitMQ and deletes the outbox message ([ADR-0014](../ADRs/0014-transactional-outbox.md), [section 6.7](#67-rabbitmq-is-down-while-an-api-handles-a-command)).
6. The WorkshopManagementEventHandler, NotificationService, InvoiceService and AuditlogService consume the event. The first three cache the customer data in their local databases; a redelivered event is ignored ([ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)).

Registering a vehicle follows the same flow (`RegisterVehicle` → `VehicleRegistered`, license number normalized to upper case).

## 6.2 Plan a Maintenance Job

![Plan Maintenance Job](img/06-plan-maintenance-job.png)

*Diagram source: [diagrams/06-plan-maintenance-job.puml](diagrams/06-plan-maintenance-job.puml)*

1. Employee opens the "new maintenance job" form. The WebApp generates the job id at this moment and puts it in the form.
2. Employee selects a vehicle and a time slot and submits. WebApp sends a `PlanMaintenanceJob` command (with the job id from the form) to the Workshop Management API.
3. The API loads all events for the `WorkshopPlanning` aggregate (identified by date) from the event store.
4. Events are replayed to reconstruct the aggregate's current state.
5. The command is executed on the aggregate, which checks the business rules (see [section 5.3](05-building-block-view.md#business-rules)). A violation → 409 ProblemDetails, shown in the form. Submitting the same form twice is rejected by `MaintenanceJobIdMustBeUnique`.
6. On success the aggregate produces a `MaintenanceJobPlanned` event (and a `WorkshopPlanningCreated` event if this is the first job for that day).
7. The new events are stored in the event store with `Published = false`, and the command handler signals the outbox dispatcher. The API returns.
8. The `OutboxDispatcher` publishes the events to RabbitMQ, in order, and sets `Published = true`.
9. The WorkshopManagementEventHandler updates the read-model; NotificationService and InvoiceService store the job.

## 6.3 Day Passes — Notifications and Invoices

![Day Passes](img/06-day-passes.png)

*Diagram source: [diagrams/06-day-passes.puml](diagrams/06-day-passes.puml)*

1. The TimeService checks the date every minute and publishes a `DayHasPassed` event at the first check after local midnight. The event carries the date that just started (`Date`).
2. The NotificationService queries its local database for maintenance jobs planned on that date (today, for an event without a date) and sends a reminder email to each customer. A customer that can't be handled (unknown customer, no email address, mail failure) is logged and skipped; the others still get their reminder.
3. The InvoiceService handles the day as shown below.

```mermaid
sequenceDiagram
    participant TS as TimeService
    participant MQ as RabbitMQ
    participant IS as InvoiceService
    participant DB as Invoicing DB
    participant Mail as MailDev (PrestoPrint)

    TS->>MQ: DayHasPassed
    MQ->>IS: DayHasPassed
    IS->>DB: Get unsent invoices (Sent = false)
    loop each unsent invoice
        IS->>Mail: Resend invoice email
        IS->>DB: Mark invoice as sent (Sent = true)
    end
    IS->>DB: Get finished, uninvoiced jobs
    loop each customer with finished jobs
        IS->>DB: Get customer (missing → log warning, skip)
        Note over IS,DB: One transaction
        IS->>DB: Insert invoice (Sent = false)
        IS->>DB: Mark jobs as invoiced (InvoiceSent = true)
        IS->>Mail: Send HTML invoice email (3 retries)
        IS->>DB: Mark invoice as sent (Sent = true)
    end
    IS-->>MQ: ack
```

- If the mail can't be sent, the invoice stays `Sent = false` and is resent on the next `DayHasPassed`. It is never created twice.
- A failure for one customer is logged and the loop continues; that customer's jobs stay uninvoiced and are picked up the next day.
- Only a failure of the whole batch (for example the job query) dead-letters the `DayHasPassed` message.

## 6.4 Finish a Maintenance Job

![Finish Maintenance Job](img/06-finish-maintenance-job.png)

*Diagram source: [diagrams/06-finish-maintenance-job.puml](diagrams/06-finish-maintenance-job.puml)*

The flow is identical to planning a job: load aggregate from event store, replay, execute command, store the new events (`Published = false`), signal the dispatcher, which publishes `MaintenanceJobFinished`. Downstream services (Notification, Invoice, EventHandler, Auditlog) consume this event.

Error responses: an unknown job → 404, an already finished job → 409, a job id in the URL that differs from the body → 400. Actual start and end time are required in the form.

## 6.5 A Message Can't Be Processed (Dead-Lettering)

Example: PostgreSQL is unavailable while the WorkshopManagementEventHandler receives a `CustomerRegistered` event.

```mermaid
sequenceDiagram
    participant API as CustomerManagementAPI
    participant EX as Exchange (fanout)
    participant Q as Queue
    participant H as RabbitMQMessageHandler
    participant W as EventHandlerWorker
    participant DLX as Dead-letter exchange (queue.dlx)
    participant DLQ as Dead-letter queue (queue.dlq)

    API->>EX: CustomerRegistered
    EX->>Q: route to every bound queue
    Q->>H: deliver (at most PrefetchCount unacked)
    H->>W: HandleMessageAsync(type, body)
    W-->>H: false (database error)
    H->>Q: BasicNack(requeue: false)
    Q->>DLX: dead-letter
    DLX->>DLQ: store
    Note over DLQ: Message waits for inspection<br/>and manual replay
```

| Callback result | Handler action | Message ends up in |
|-----------------|----------------|--------------------|
| `true` | `BasicAck` | removed |
| `false` | `BasicNack(requeue: false)` | `<queue>.dlq` |
| exception | `BasicNack(requeue: false)` | `<queue>.dlq` |
| no `MessageType` header | `BasicNack(requeue: false)` | `<queue>.dlq` |

**Replay:** move the message from `<queue>.dlq` back to `<queue>` (for example with *Move messages* in the RabbitMQ management UI, which needs the shovel plugin). Consumers are idempotent, so a message that was partly processed before can be replayed safely ([ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)).

A redelivered event that already exists in a read model is **not** a failure: the consumer skips it and acks.

## 6.6 The WebApp Calls an API That Is Unavailable

```mermaid
flowchart TD
    A["Controller calls API<br/>(Refit client)"] --> B{"HTTP method"}
    B -- GET --> C["TransientRetryHandler<br/>attempt with 10 s timeout"]
    B -- "POST / PUT" --> D["Send once"]
    C --> E{"Result"}
    E -- "network error, timeout,<br/>408 or 5xx" --> F{"Retries left?<br/>(max 3, exponential<br/>backoff + jitter)"}
    F -- yes --> C
    F -- no --> G["OfflineFallback:<br/>offline page"]
    E -- "2xx" --> H["Show result"]
    E -- "404" --> I["NullIfNotFound():<br/>404 page or message"]
    E -- "other 4xx" --> J["Show ProblemDetails<br/>message in the form"]
    D --> K{"Result"}
    K -- "2xx" --> H
    K -- "4xx" --> J
    K -- "network error,<br/>timeout or 5xx" --> G
    E -- "unexpected exception<br/>(bug)" --> L["Error page"]
```

## 6.7 RabbitMQ Is Down While an API Handles a Command

Example: an employee registers a customer while RabbitMQ is unavailable. The same applies to vehicles and to the Workshop Management API, where the event store is the outbox.

```mermaid
sequenceDiagram
    participant WebApp
    participant API as CustomerManagementAPI
    participant DB as CustomerManagement DB
    participant D as OutboxDispatcher
    participant MQ as RabbitMQ

    WebApp->>API: POST RegisterCustomer
    Note over API,DB: One transaction
    API->>DB: Insert customer
    API->>DB: Insert OutboxMessage (CustomerRegistered)
    API->>D: IOutboxSignal.Notify()
    API-->>WebApp: 201 Created
    D->>DB: GetPendingAsync (oldest first)
    D-xMQ: Publish fails (broker down)
    Note over D: Cycle stops at the first failure,<br/>logged once to Seq
    loop every 5 s (polling interval)
        D->>DB: GetPendingAsync
        D-xMQ: Publish fails
    end
    Note over MQ: RabbitMQ is back
    D->>DB: GetPendingAsync
    D->>MQ: Publish CustomerRegistered
    D->>DB: MarkPublishedAsync (delete the row)
```

- The request succeeds as soon as the transaction commits; it never waits for the broker.
- Pending messages are published in order. A cycle stops at the first message that fails, so a later event is never published before an earlier one.
- A message is marked as published *after* the publish. A crash in between, or a second instance of the API on the same database, can publish it twice. Consumers are idempotent ([ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)).
- While the publisher can't connect, each attempt also waits for the connection retries (9 × 5 s). That delays the dispatcher, not the requests.

---
[← Back to arc42 index](arc42.md)
