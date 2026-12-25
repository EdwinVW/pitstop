# ADR-0011: Dead-Letter Failed Messages

## Status
Accepted

## Date
2026-12-22

## Context
Consumers (InvoiceService, NotificationService, WorkshopManagementEventHandler, AuditlogService) receive events from RabbitMQ through the `IMessageHandler` of the `Infrastructure.Messaging` library ([ADR-0009](0009-infrastructure-messaging-abstraction.md)).

A consumer can fail to process a message: the database or the mail server is briefly down, the message is invalid, or the code has a bug. Without an explicit rule for that case, there are two bad outcomes:

- The consumer swallows the error and acknowledges the message. A short outage then loses the message **for good**.
- The message is neither acknowledged nor rejected. It stays unacknowledged until the channel closes, and blocks a prefetch slot until then.

Without a prefetch limit, the broker also pushes an unlimited number of messages to a consumer.

A failed message needs a defined, visible destination. RabbitMQ also refuses to change the arguments of an existing queue (`PRECONDITION_FAILED`), which matters for *where* the dead-letter configuration lives.

## Decision
The message handler **settles every message**:

- Callback returns `true` → `BasicAck`.
- Callback returns `false`, throws, or the `MessageType` header is missing → `BasicNack(requeue: false)`.

The **library declares the dead-letter topology itself**: per queue a fanout dead-letter exchange `<queue>.dlx` and a dead-letter queue `<queue>.dlq`, and the main queue is declared with the `x-dead-letter-exchange` argument. A rejected message ends up in `<queue>.dlq`.

Consumers set a prefetch limit with `BasicQos` (optional setting `PrefetchCount`, default 10).

This is part of `Pitstop.Infrastructure.Messaging` since version **7.0.0**.

### Exception: per-customer batches in `DayHasPassed`
InvoiceService and NotificationService handle `DayHasPassed` as a **batch**: one message leads to work (and a mail) for many customers. They catch a failure *per customer*, log it and continue with the next customer. The message is then **acknowledged, not dead-lettered**, even when the mail server is down.

This is deliberate. Dead-lettering the whole message would stop the work for every customer because of one failure, and replaying it would redo the whole batch. The services handle a failed customer as follows:

| Service | What fails | Recovery | Log message |
|---|---|---|---|
| InvoiceService | Invoicing a customer (query, registration or mail) | **State-driven retry.** Jobs that weren't invoiced keep `InvoiceSent = 0`. An invoice that was registered but not mailed keeps `Sent = 0`. The next `DayHasPassed` first resends unsent invoices, then invoices open jobs ([ADR-0013](0013-idempotent-consumers-and-at-least-once-delivery.md)). | `Error while invoicing customer {CustomerId}. The jobs or the unsent invoice are retried on the next DayHasPassed. ...` |
| InvoiceService | Resending an unsent invoice | Same: the invoice keeps `Sent = 0` and is retried on the next `DayHasPassed`. | `Error while resending invoice {InvoiceId}. The invoice stays unsent and is retried on the next DayHasPassed. ...` |
| NotificationService | Sending a maintenance reminder | **No retry.** The next `DayHasPassed` only selects jobs planned for *that* day, so the reminder for today is not sent. That is accepted: a reminder for an appointment that has already passed is useless. The job rows stay until `MaintenanceJobFinished` removes them. | `Error while notifying customer {CustomerId}. The maintenance reminder is not sent and not retried. ...` |

An error *outside* the per-customer loop still dead-letters the message. Examples are invalid JSON, or the query for unsent invoices or for today's jobs failing.

## Rationale
- **No silent message loss.** A failed message stays visible and can be inspected and replayed (for example with *Move messages* in the RabbitMQ management UI).
- **Self-contained package.** Every user of the library gets dead-lettering without extra broker configuration. A broker policy would keep the topology out of the code, but an environment without the policy would silently drop failed messages.
- **Simplicity.** No delay queues, retry counters or extra infrastructure. Transient errors inside a handler are already covered by local retries (SMTP, database).

## Consequences

### Positive
- Failed messages are never lost and never stuck as "unacked".
- A worker only has to return `false` (or throw) to signal failure; the settlement logic lives in one place.
- The prefetch limit keeps memory use of a consumer predictable.

### Negative
- **Queue arguments are fixed once a queue exists:** a queue that was declared without the dead-letter argument must be deleted once (management UI, `rabbitmqadmin delete queue`, or wiping `.containerdata/rabbitmq`) before a consumer can declare it. Messages still in that queue are lost.
- There is no automatic retry after a delay. Someone must watch the `*.dlq` queues and replay messages by hand.
- A replayed message may already have been partly processed, so consumers must be idempotent (see [ADR-0013](0013-idempotent-consumers-and-at-least-once-delivery.md)).
- **Per-customer failures in `DayHasPassed` don't show up in a `*.dlq`.** You see them in the log only, or for invoices with a query on `Sent = 0`. Monitoring has to look there too. A failed maintenance reminder is lost on purpose (see the exception above).

## Alternatives Considered
- **Retry via a delay queue** (TTL + DLX back to the main queue) for N attempts, then the DLQ. More robust against transient errors, but more topology to set up and explain. Rejected for now to keep the sample simple.
- **Keep acking and store failed messages in a local "failed messages" table.** Least change, but replay becomes custom work per service. Rejected.
- **Broker policy for `dead-letter-exchange`** (definitions file / k8s equivalent) instead of a queue argument. Avoids the redeclare conflict and can change without code, but the package would not be self-contained. Rejected.
