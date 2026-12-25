# ADR-0014: Transactional Outbox for Reliable Event Publication

## Status
Accepted

## Date
2026-12-22

## Context
The three APIs store data and publish an event about it:

- CustomerManagementAPI and VehicleManagementAPI save an EF Core entity and publish `CustomerRegistered` / `VehicleRegistered`.
- WorkshopManagementAPI appends events to its event store and publishes them.

Committing to the database and then publishing to RabbitMQ is a **dual write**. If the broker is unreachable, the data is stored but the event is never published. Downstream services (Invoice, Notification, WorkshopManagementEventHandler, Auditlog) never see it, and their read models silently diverge. The request also waits for the publisher's connection retries (9 × 5 s) before it fails, which ends in a 500 for data that *was* stored.

Publishing first and then saving is worse: it produces "phantom" events for data that was never stored.

## Decision
Use a **transactional outbox**. An API stores the outgoing event in its own database, in the **same transaction** as the data, and never publishes during the request.

- **Customer/Vehicle Management (CRUD):** an `OutboxMessage` table (`Sequence` identity key, `MessageId`, `MessageType`, `Data` as `text`, `CreatedAt`), added in the same `SaveChangesAsync` as the entity. The JSON is serialized with `MessageSerializer` when it is stored, so exactly what was stored is published. A published row is **deleted**, so the table only holds pending messages.
- **Workshop Management (event sourced):** the **event store is the outbox**. Each event has a `Published` column (`boolean`), written as `false` together with the events; a partial index on `Published = false` keeps the lookup cheap. The command handlers don't publish.
- **One dispatcher, in the messaging library.** `Pitstop.Infrastructure.Messaging` provides the `OutboxDispatcher` (hosted service), the `IOutboxStore` interface (`GetPendingAsync`, `MarkPublishedAsync`), an in-process `IOutboxSignal`, and `AddOutbox(storeFactory)` for registration. Each API only implements the store: `EfOutboxStore` (Customer, Vehicle) and `PostgresWorkshopPlanningOutboxStore` (Dapper, on the event store).
- **Only the dispatcher publishes.** After the commit, the request calls `IOutboxSignal.Notify()` to wake up the dispatcher. A polling interval of 5 seconds is the safety net for anything missed, such as a restart right after the commit or a broker outage.
- **Order is kept.** The dispatcher publishes pending messages oldest first, in batches of 100, and **stops a cycle at the first failure**; that message and the ones after it are retried in the next cycle.
- **Several instances on one database are allowed.** When two instances of an API run side by side (for example the CustomerManagementAPI v1/v2 canary in Kubernetes), both dispatchers read the same outbox and a message is occasionally published twice. There is no row locking.

## Rationale
- The database transaction becomes the single source of truth: if the data is stored, the event will eventually be published.
- A request returns as soon as the commit succeeds. A broker outage doesn't block requests, and doesn't cause a 500 after the data was stored.
- The signal keeps the latency at milliseconds in the normal case. Polling alone would add up to the polling interval to every event.
- One publish path is easier to reason about than "publish in the request, and let the dispatcher pick up the leftovers", where a message can be published by both.
- One dispatcher, tested once, instead of a copy per API. The library needs no extra package for it.
- Stopping at the first failure keeps the order per aggregate, and an outage gives one log entry per cycle instead of one per message.
- Accepting the occasional duplicate fits the idempotent consumers ([ADR-0013](0013-idempotent-consumers-and-at-least-once-delivery.md)), and works the same on PostgreSQL and SQLite (used in the unit tests).

## Consequences

### Positive
- No event is lost because of a broker outage.
- The APIs keep accepting commands while RabbitMQ is down; the backlog is published, in order, once it is back.
- Delivery is at-least-once from the API to every consumer.

### Negative
- More moving parts: an outbox table or column per API, a dispatcher, and a backlog that nobody monitors (see risk R6 in [chapter 11](../arc42/11-risks-and-technical-debt.md)).
- An event can be published more than once: after a crash between publish and `MarkPublishedAsync`, or when several instances share one database.
- The signal is in-process. An event stored by an instance that stops right after the commit is published by the next polling cycle of any instance on that database.
- The database-specific parts (event store DDL, partial index, EF migration) are not covered by the unit tests, which use SQLite. They are verified manually against PostgreSQL ([ADR-0007](0007-postgresql-as-single-database-platform.md)).
- WorkshopManagementAPI orders the outbox by the event `Timestamp`, which comes from the clock of the instance that stored the event. Within an aggregate the order is always correct (`Version` breaks ties). Across aggregates, instances with clock skew can publish events in a slightly different order than they were committed. Customer/Vehicle order by an identity column and don't have this limitation.

## Alternatives Considered
- **Accept the risk** and document it as a known limitation, only shortening the publish timeout. Rejected: a sample that teaches event-driven design should show the standard solution.
- **Publish first, then save.** Leads to "phantom" events for data that was never stored. Rejected.
- **A dispatcher per API.** No library change, but the code and its tests would exist three times. Rejected.
- **Publish in the request (short timeout) and let the dispatcher pick up the leftovers.** Two publish paths, and a message can be published by both. Rejected.
- **Polling only** (for example every second). Simplest, but adds up to a second of latency to every event, which every user action that waits for an event (and every UI test) notices. Rejected.
- **The same `OutboxMessage` table in all three APIs**, also for WorkshopManagementAPI. One model to explain and monitor, an append-only event store, and room to publish integration events that differ from the stored domain events. Rejected: the event store already is a durable, ordered log of exactly the events to publish, so a separate table would store every event twice. The code wouldn't be shared anyway (WorkshopManagementAPI uses Dapper, not EF Core). The variation stays behind `IOutboxStore`, and the dispatcher, which holds the logic, is the same for all APIs. Reconsider when WorkshopManagementAPI's published contract has to diverge from its stored events.
- **Claim rows with `FOR UPDATE SKIP LOCKED`** so each message goes through exactly one dispatcher. Database specific (raw SQL in EF Core) and not testable on SQLite, while the consumers are idempotent anyway. Rejected.
