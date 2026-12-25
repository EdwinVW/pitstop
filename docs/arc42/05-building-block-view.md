# 5. Building Block View

## 5.1 Level 1 — System Context

The entire Pitstop system decomposes into the following top-level building blocks:

![Building Blocks Level 1](img/05-building-blocks-L1.png)

*Diagram source: [diagrams/05-building-blocks-L1.puml](diagrams/05-building-blocks-L1.puml)*

## 5.2 Level 2 — Building Blocks

### WebApp

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Web-based front-end for garage employees. Manages customers, vehicles, and workshop planning. |
| **Technology** | ASP.NET Core MVC (`AddControllersWithViews` + `MapDefaultControllerRoute`), Razor views, Bootstrap, jQuery + jquery-validation. Front-end libraries are pnpm packages bundled by Vite (see [ADR-0017](../ADRs/0017-front-end-libraries-via-pnpm-and-vite.md) and the [WebApp README](../../src/WebApp/README.md)). |
| **Communication** | Calls Customer, Vehicle, and Workshop Management APIs via Refit-generated HTTP clients. Has no knowledge of the message broker or other services. |
| **Resilience** | `TransientRetryHandler` retries GET requests only, on transient errors. `OfflineFallback` shows the offline page when an API is unavailable and the error page for anything else. See [ADR-0016](../ADRs/0016-webapp-http-resilience.md). |
| **Security** | Antiforgery tokens are validated on every POST (global `AutoValidateAntiforgeryTokenAttribute`, registered in `MvcOptionsSetup`). |
| **Internal structure** | `Controllers`, `Views`, `ViewModels`, `Models` (API responses, including the `MaintenanceJobStatus` enum read from the API), `Commands` (created from the view models with `RegisterCustomer.CreateFrom(...)` / `RegisterVehicle.CreateFrom(...)`, which also generate the message id and, for a customer, the new customer id), `RESTClients` (Refit interfaces, `RestClientRegistration`, `TransientRetryHandler`, `ApiCallExtensions` with `NullIfNotFound()` and `GetProblemMessageAsync()`), `Assets` (front-end sources for Vite). |

### Customer Management API

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Manages customers — register and retrieve (list/by ID). |
| **Bounded context** | Customer Management (supporting). |
| **Design approach** | CRUD with Entity Framework Core code-first. Migrates the database once, asynchronously, at startup (`MigrateDBAsync`). |
| **Commands handled** | `RegisterCustomer` |
| **Events published** | `CustomerRegistered`, via the transactional outbox: the controller adds an `OutboxMessage` in the same `SaveChangesAsync` as the customer and signals the `OutboxDispatcher`. `EfOutboxStore` deletes a message once it is published. See [ADR-0014](../ADRs/0014-transactional-outbox.md). |
| **Validation** | All fields required, at most 50 characters, valid email address → otherwise 400 `ValidationProblemDetails`. Duplicate customer id → 409. See [ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md). |
| **Feature flag** | `Features:LoyaltyLevel` (`FeatureSettings`, default `false`). When on, customer responses include `LoyaltyLevel` (Amsterdam 3, Den Haag 2, otherwise 1; `Customer.CalculateLoyaltyLevel()`); when off, the property is left out of the JSON. The Kubernetes "v2" deployment is this same image with the flag on. See [ADR-0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md). |
| **Database** | `CustomerManagement` (PostgreSQL): `Customer` and `OutboxMessage` tables. |

### Vehicle Management API

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Manages vehicles — register and retrieve (list/by license number). |
| **Bounded context** | Vehicle Management (supporting). |
| **Design approach** | CRUD with Entity Framework Core code-first. Migrates the database once, asynchronously, at startup (`MigrateDBAsync`). |
| **Commands handled** | `RegisterVehicle` |
| **Events published** | `VehicleRegistered`, via the transactional outbox (same setup as the Customer Management API). |
| **Validation** | License number required and in a valid format; brand, type and owner id required → otherwise 400. Duplicate license number → 409. License numbers are stored and published in upper case; lookups ignore casing. The owner id is **not** checked for existence (keeps the services decoupled). |
| **Database** | `VehicleManagement` (PostgreSQL): `Vehicle` and `OutboxMessage` tables. |

### Workshop Management API

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Manages maintenance jobs — plan and finish jobs. Core bounded context of the system. |
| **Bounded context** | Workshop Management (core). |
| **Design approach** | DDD with Aggregates + Event Sourcing. Commands are transformed into events; aggregate state is reconstructed by replaying stored events. The status of a maintenance job (`MaintenanceJobStatus`: `Planned`, `Completed`) is determined only in the domain; `MaintenanceJobDTO.Status` carries it as text. |
| **Commands handled** | `PlanMaintenanceJob`, `FinishMaintenanceJob` |
| **Events published** | `WorkshopPlanningCreated`, `MaintenanceJobPlanned`, `MaintenanceJobFinished`. The event store is the outbox: new events are stored with `Published = false`, and the `OutboxDispatcher` publishes them and sets `Published = true`. See [ADR-0014](../ADRs/0014-transactional-outbox.md). |
| **Error handling** | `DomainExceptionHandler` maps domain exceptions to ProblemDetails: invalid value → 400, unknown job → 404, business-rule violation or concurrency conflict → 409. See [ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md). |
| **Databases** | `WorkshopManagementEventStore` (event store, created at startup), `WorkshopManagement` (read-model / reference data, owned by the Event Handler) |

### Workshop Management Event Handler

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Consumes events from the message broker and builds a read-model with cached Customer and Vehicle data for the Workshop Management bounded context. |
| **Events handled** | `CustomerRegistered`, `VehicleRegistered`, `MaintenanceJobPlanned`, `MaintenanceJobFinished` |
| **Data access** | Entity Framework Core. A new `DbContext` **per message** (`IDbContextFactory`), so one failing message can't affect the next. Migrations run once at startup (`DBInitializer.InitializeAsync`). |
| **Failure handling** | A duplicate (redelivered) event is skipped; any other database error, invalid JSON or a `MaintenanceJobFinished` for an unknown job is dead-lettered. See [ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md). |
| **Design note** | Ensures Workshop Management can operate autonomously even when Customer or Vehicle services are offline. |
| **Database** | `WorkshopManagement` (shared with Workshop Management API) |

### Notification Service

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Sends email notifications to customers who have a maintenance job planned for the current day: the `Date` in the `DayHasPassed` event, or today (from the injected `TimeProvider`) for an event without a date. |
| **Events handled** | `CustomerRegistered`, `DayHasPassed`, `MaintenanceJobPlanned`, `MaintenanceJobFinished` |
| **Failure handling** | Each customer is handled separately: a missing customer or email address is logged and skipped, the rest of the batch continues. A reminder that fails is not retried. |
| **External dependency** | SMTP (MailDev: port 1025 in a container, `localhost:25` from the host). 3 retries with a 2 s delay on `SmtpException`. |
| **Database** | `Notification` (PostgreSQL, Dapper) — caches customer and job data. |

### Invoice Service

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Creates and emails invoices for finished maintenance jobs. Invoices are HTML emails sent to PrestoPrint (fictitious). |
| **Events handled** | `CustomerRegistered`, `DayHasPassed`, `MaintenanceJobPlanned`, `MaintenanceJobFinished` |
| **Reliability** | An invoice is stored (with `Sent = false`) and its jobs marked as invoiced in **one transaction**, then mailed, then marked `Sent = true`. Every `DayHasPassed` first resends unsent invoices. Each customer is handled separately. See [section 6.3](06-runtime-view.md#63-day-passes--notifications-and-invoices). |
| **Invoice id** | `yyyyMMddHHmmss-XXXXXXXX` (local time from the injected `TimeProvider`, 24-hour clock, invariant culture + 8 random hex characters). |
| **External dependency** | SMTP (MailDev: port 1025 in a container, `localhost:25` from the host). 3 retries with a 2 s delay on `SmtpException`. All customer and job data in the HTML is encoded. |
| **Database** | `Invoicing` (PostgreSQL, Dapper) — caches customer and job data and stores invoices. |

### Time Service

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Publishes `DayHasPassed` events to signal time progression. Enables deterministic, testable time-dependent behaviour. |
| **Events published** | `DayHasPassed` |
| **Implementation** | `BackgroundService` with a `PeriodicTimer` (1 minute) on an injected `TimeProvider`. Publishes when the local date differs from the date at the previous check, i.e. at the first check after local midnight. The event carries that new date (`Date`). A failed publish is logged and retried at the next check. Stops cleanly on shutdown. |
| **Design note** | No database. Externalises time as an event rather than relying on system clocks or cron jobs. See [ADR-0005](../ADRs/0005-time-service-for-time-progression.md). |

### Auditlog Service

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Consumes all events from the message broker and appends them to an audit log for later reference. |
| **Events handled** | All domain events. |
| **Storage** | Daily text file `<yyyy-MM-dd>-auditlog.txt` in `/var/log/pitstop/auditlog` (no database). One line per message: `<timestamp> - MessageType: <type from the MessageType header>, Content: <message JSON>`. The day and the timestamp per entry come from the injected `TimeProvider` (local time). Docker Compose mounts this folder on `.containerdata/auditlog`; Kubernetes on the PersistentVolumeClaim `auditlog-pvc`. Locally (`dotnet run`, Development) the setting `Auditlog:path` is the relative path `pitstop/auditlog`, which is resolved against the temp folder of the OS (e.g. `%TEMP%\pitstop\auditlog` on Windows, `$TMPDIR/pitstop/auditlog` on macOS, `/tmp/pitstop/auditlog` on Linux). An absolute path is used as-is. |
| **Logging** | Only the message type and id go to Seq; the full message (which contains personal data) only goes to the audit file. |

### Infrastructure.Messaging (Shared Library)

| Aspect | Description |
|--------|-------------|
| **Responsibility** | Provides broker-agnostic abstractions (`IMessagePublisher`, `IMessageHandler`, `IMessageHandlerCallback`), the RabbitMQ implementation and the transactional outbox dispatcher. Published as the NuGet package `Pitstop.Infrastructure.Messaging` (version pinned in `src/Directory.Packages.props`) and consumed as a package by all services ([ADR-0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md)). |
| **Key interfaces** | `IMessagePublisher.PublishMessageAsync(messageType, message, routingKey)`, `IMessageHandler.StartAsync(callback)` / `StopAsync()`, `IMessageHandlerCallback.HandleMessageAsync(messageType, message)` returning `true` (processed) or `false` (failed). |
| **Implementation** | `RabbitMQMessagePublisher` — singleton with one connection and channel, durable fanout exchange, `MessageType` header, concurrent publishes serialized. `RabbitMQMessageHandler` — singleton, declares exchange, queue and dead-letter topology, prefetch via `BasicQos`, acks on `true`, nacks without requeue on `false`/exception/missing header. Connecting is retried 9 times with a 5 s delay (Polly `ResiliencePipeline`). |
| **Transactional outbox** | Namespace `Pitstop.Infrastructure.Messaging.Outbox`. `AddOutbox(storeFactory)` registers the `OutboxDispatcher` (hosted service), the `IOutboxSignal` and the application's `IOutboxStore` (scoped, one DI scope per cycle). The application implements `IOutboxStore` (`GetPendingAsync`, `MarkPublishedAsync`) on its own database. The dispatcher publishes in batches of 100, in order, right after a signal or otherwise every 5 seconds, and stops a cycle at the first failing message. See [section 8.1](08-cross-cutting-concepts.md#transactional-outbox). |
| **Configuration** | `UseRabbitMQMessagePublisher` / `UseRabbitMQMessageHandler` read the `RabbitMQPublisher` / `RabbitMQHandler` config sections into a `RabbitMQSettings` record per registration. Optional `PrefetchCount` (default 10). |
| **Design note** | Broker can be swapped by providing a new implementation of the interfaces. See [ADR-0009](../ADRs/0009-infrastructure-messaging-abstraction.md) and [ADR-0011](../ADRs/0011-dead-letter-failed-messages.md). Library documentation and release notes: [README](../../src/Infrastructure.Messaging/README.md). |

## 5.3 Level 3 — Workshop Management API (Core Domain)

The Workshop Management API is the most architecturally interesting component, using DDD and Event Sourcing:

![Building Blocks Level 3](img/05-building-blocks-L3.png)

*Diagram source: [diagrams/05-building-blocks-L3.puml](diagrams/05-building-blocks-L3.puml)*

- **Controllers** receive HTTP commands and delegate to command handlers. `FinishMaintenanceJob` rejects a request (400) when the job id in the URL differs from the one in the body.
- **Command Handlers** load the aggregate from the event store (by replaying events), execute the command, persist the new events, and signal the outbox dispatcher (`IOutboxSignal.Notify()`). They don't publish.
- **WorkshopPlanning Aggregate** encapsulates business rules. Commands are transformed into events internally; the aggregate handles events to mutate its state.
- **Event Source Repository** (`IEventSourceRepository`) reads/writes events from/to the `WorkshopManagementEventStore` database. New events are stored with `Published = false` and a UTC `Timestamp` (injected `TimeProvider`), in the same transaction as the aggregate. It is a singleton; the database is created once at startup. A concurrent first creation of the same day's planning results in a `ConcurrencyException` (409).
- **Event type registry** (`EventTypes`) maps each stored message type to its event class. An unknown message type gives an exception that names it. Renaming or moving an event class doesn't break reading stored events, and mapping an old message type to a new class (upcasting) is one entry.
- **Outbox Store** (`PostgresWorkshopPlanningOutboxStore`) returns the unpublished events in order (`Timestamp`, `Id`, `Version`, covered by the partial index `IX_WorkshopPlanningEvent_Unpublished`) and marks them as published.
- **Outbox Dispatcher** (from `Infrastructure.Messaging`) publishes the pending events to RabbitMQ in the background.
- **Ref Data Repository** reads cached Customer and Vehicle data from the `WorkshopManagement` database (populated by the Event Handler).
- **DomainExceptionHandler** maps domain exceptions to ProblemDetails responses.

### Business rules

| Rule | Applies to | Violation |
|------|------------|-----------|
| `PlannedMaintenanceJobShouldFallWithinOneBusinessDay` | `PlanMaintenanceJob` | 409 |
| `MaintenanceJobMustStartOnThePlanningDate` | `PlanMaintenanceJob` — the job's start date must equal the planning's date | 409 |
| `MaintenanceJobIdMustBeUnique` | `PlanMaintenanceJob` — protects against duplicate submissions | 409 |
| `NumberOfParallelMaintenanceJobsMustNotExceedAvailableWorkStations` | `PlanMaintenanceJob` — at most 3 jobs in parallel | 409 |
| `NumberOfParallelMaintenanceJobsOnAVehicleMustNotExceedOne` | `PlanMaintenanceJob` — license numbers compared case-insensitively (normalized to upper case) | 409 |
| `FinishedMaintenanceJobCanNotBeFinished` | `FinishMaintenanceJob` | 409 |

## 5.4 Test Projects

| Project | Covers |
|---------|--------|
| `WorkshopManagement.UnitTests` | Domain (aggregate, rules, value objects), `DomainExceptionHandler`, `WorkshopPlanningController`, command handlers (store and signal, no publish), the `EventTypes` registry and event serialization. |
| `CustomerManagementAPI.UnitTests`, `VehicleManagementAPI.UnitTests` | Controller validation and status codes, the outbox row stored with the data, and `EfOutboxStore`, against in-memory SQLite. The model (lowercase names, `DateTime` column types). |
| `WorkshopManagementEventHandler.UnitTests` | Event handling, duplicate handling, dead-lettering decisions, against in-memory SQLite. The model (lowercase names, `DateTime` column types). |
| `InvoiceService.UnitTests`, `NotificationService.UnitTests` | Workers (including batch isolation, invoice resend, the date in `DayHasPassed` and the fallback to today), SMTP channels (with a fake send). |
| `TimeService.UnitTests` | Date-boundary logic and the date in the published event. |
| `AuditlogService.UnitTests` | Audit file writing (file per local day) and what is logged to Seq. |
| `Infrastructure.Messaging.UnitTests` | Configuration parsing, ack/nack settlement and topology declaration (mocked `IChannel`), and the `OutboxDispatcher` (order, mark after publish, stop at the first failure, wake-up signal). |
| `WebApp.UnitTests` | `TransientRetryHandler`, `OfflineFallback`, API error extraction, CSRF filter, controllers — using the real Refit clients over a fake `HttpMessageHandler`. |
| `UITest` | End-to-end browser tests (Playwright) against the running system (Docker Compose). Waits for eventual consistency by polling instead of fixed delays; `DatabaseCleaner` also empties the `OutboxMessage` tables. |
| `TestUtils` | Shared test helpers: the hand-written `FakeTimeProvider` (used by the TimeService, Invoice, Notification, Auditlog and WebApp tests) and test data builders. |

---
[← Back to arc42 index](arc42.md)
