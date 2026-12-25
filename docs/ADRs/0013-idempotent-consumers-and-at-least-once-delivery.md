# ADR-0013: Idempotent Consumers and At-Least-Once Delivery

## Status
Accepted

## Date
2026-12-22

## Context
Every consumer can see the **same message more than once**:

- failed messages are dead-lettered and can be replayed ([ADR-0011](0011-dead-letter-failed-messages.md));
- RabbitMQ redelivers a message that was not acknowledged before a crash;
- the transactional outbox publishes at-least-once ([ADR-0014](0014-transactional-outbox.md)).

A naive consumer turns a duplicate into a duplicate-key error. With a long-lived EF Core `DbContext`, the failed insert even stays in the change tracker, so every later `SaveChangesAsync` fails too and the consumer stops processing altogether.

Some side effects (sending an email) can't be part of a database transaction.

## Decision
Pitstop uses **at-least-once delivery** and makes every consumer **idempotent**:

- **Read models (EventHandler, Invoice, Notification):** inserting something that already exists is not an error.
  - The EventHandler uses a `DbContext` **per message** (`IDbContextFactory`). After a failed insert it checks, in a fresh context, whether the entity exists. Only then is the event skipped; any other database error dead-letters the message.
  - The Invoice and Notification repositories use `if not exists … insert`.
- **The domain rejects duplicates:** `MaintenanceJobIdMustBeUnique` makes a second `PlanMaintenanceJob` with the same job id a 409 instead of a second job.
- **Batches isolate failures per item:** in the daily `DayHasPassed` run, one customer that fails (for example a missing customer record) is logged and skipped; the others are still processed.
- **Side effects get a state flag:** an invoice is stored with `Sent = 0` *before* the mail is sent, and marked `Sent = 1` afterwards. Every `DayHasPassed` first resends unsent invoices.

## Rationale
- At-least-once with idempotent consumers is the standard, broker-independent answer to redelivery. Exactly-once would need distributed transactions, which RabbitMQ and SMTP don't offer.
- Detecting duplicates by "does it exist after a failed insert?" works the same on PostgreSQL and SQLite (used in the unit tests), without depending on provider-specific error codes.

## Consequences

### Positive
- Replaying a dead-lettered message is safe.
- A failed invoice mail is retried automatically the next day instead of being lost or sent twice.
- One bad record doesn't stop the whole daily batch.

### Negative
- **Edge case:** a crash between sending an invoice and `MarkInvoiceAsSentAsync` sends that invoice twice. This is accepted for at-least-once semantics.
- A reminder (NotificationService) that fails is not retried: the next run only looks at the jobs of that day.
- Every new consumer must be written with redelivery in mind; this is a convention, not something the library enforces.

## Alternatives Considered
- **Inbox table (store processed message ids).** Generic deduplication for all consumers, but an extra table and transaction per service. Rejected because the natural keys already make the operations idempotent.
- **Send first, then persist.** A failed insert after sending leaves the jobs uninvoiced, so the same invoice is sent again every day. Rejected.
