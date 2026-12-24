# 12. Glossary

| Term | Definition |
|------|-----------|
| **Ack / Nack** | Acknowledgement (ack) tells RabbitMQ that a message was processed and can be removed; a negative acknowledgement (nack) rejects it. Pitstop nacks without requeue, which moves the message to the dead-letter queue. |
| **Aggregate** | A DDD pattern. A cluster of domain objects (entities and value objects) treated as a single unit for data changes. In Pitstop, `WorkshopPlanning` is the aggregate root in the Workshop Management bounded context. |
| **At-Least-Once Delivery** | A delivery guarantee where every message arrives one or more times, never zero. Consumers must therefore be idempotent. Pitstop's consumers work this way (see [ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)). |
| **Bounded Context** | A DDD concept. A logical boundary within which a particular domain model applies. Pitstop has bounded contexts for Customer Management, Vehicle Management, Workshop Management, Notification, Invoice, and Auditlog. |
| **Command** | A message that requests a state change (e.g., `RegisterCustomer`, `PlanMaintenanceJob`). Commands are sent synchronously via HTTP to the responsible API service. |
| **CQRS** | Command Query Responsibility Segregation. A pattern that separates read and write models. In Pitstop, write operations go through the event-sourced aggregate; read operations use a separate read-model built by the event handler. |
| **Dead-Letter Queue (DLQ)** | A queue that receives messages a consumer rejected. In Pitstop each consumer queue `<queue>` has a dead-letter exchange `<queue>.dlx` and a dead-letter queue `<queue>.dlq` (see [ADR-0011](../ADRs/0011-dead-letter-failed-messages.md)). |
| **Domain Event** | A message representing something that happened in the domain (e.g., `CustomerRegistered`, `MaintenanceJobPlanned`). Events are published to RabbitMQ and consumed by interested services. |
| **Dual Write** | Writing to two systems (here: database and message broker) without a shared transaction. If the second write fails, the systems disagree. Pitstop avoids it with a transactional outbox. |
| **Event Sourcing** | A persistence pattern where state is stored as a sequence of immutable events rather than current-state snapshots. The `WorkshopPlanning` aggregate is rebuilt by replaying all its events. |
| **Event Store** | The database that persists domain events. In Pitstop, this is the `WorkshopManagementEventStore` SQL Server database, used exclusively by the Workshop Management API. |
| **Event Type Registry** | The `EventTypes` class in the Workshop Management API that maps each stored message type to its event class, used when replaying the event store. |
| **Eventual Consistency** | A consistency model where, after a change, the system will become consistent over time (rather than immediately). Services in Pitstop react to events asynchronously, so there is a brief period where read-models may not reflect the latest state. |
| **Fanout Exchange** | A RabbitMQ exchange type that broadcasts every message to all bound queues. Pitstop uses fanout exchanges so every subscribing service receives every event. |
| **Feature Flag** | A configuration setting that switches a feature on or off without a new build. Pitstop's CustomerManagementAPI has `Features:LoyaltyLevel`, used to run the Kubernetes "v2" canary from the same image (see [ADR-0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md)). |
| **Idempotent Consumer** | A message handler for which processing the same message twice has the same effect as processing it once. |
| **Infrastructure.Messaging** | A shared .NET library (NuGet package) that provides the `IMessagePublisher` and `IMessageHandler` abstractions, decoupling services from the concrete message broker implementation. |
| **Local Package Mode** | Workspace state created by `SwitchPackageSource local`, in which the solution and the Docker images use a locally packed `Pitstop.Infrastructure.Messaging` instead of the published package (see [ADR-0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md)). |
| **Maintenance Job** | A unit of work to be performed on a single vehicle. Part of a `WorkshopPlanning` (the day's schedule). |
| **Outbox Dispatcher** | The `OutboxDispatcher` hosted service from `Infrastructure.Messaging`. It publishes pending outbox messages in order, right after an `IOutboxSignal` or otherwise every 5 seconds. |
| **pnpm** | Node.js package manager used for the WebApp's front-end libraries, with a committed `pnpm-lock.yaml`. |
| **Prefetch Count** | The maximum number of unacknowledged messages RabbitMQ delivers to one consumer at a time (`BasicQos`). Pitstop's default is 10. |
| **ProblemDetails** | Standard JSON format for HTTP API errors (RFC 9457) with `type`, `title`, `status` and `detail`. All Pitstop APIs return errors in this format (see [ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md)). |
| **Read-Model** | A denormalized data store optimized for queries. In Pitstop, the WorkshopManagementEventHandler builds a read-model with cached Customer and Vehicle data so the Workshop Management bounded context can operate autonomously. |
| **Refit** | A .NET library that generates typed REST API clients from interface definitions. Used by the WebApp to call backend services. |
| **Service Mesh** | An infrastructure layer (Istio or Linkerd) that handles service-to-service communication, providing traffic management, observability, and security features without changing application code. |
| **Transactional Outbox** | A pattern where outgoing messages are stored in the same database transaction as the data change, and published afterwards by a background dispatcher. Used by all three Pitstop APIs (see [ADR-0014](../ADRs/0014-transactional-outbox.md)). |
| **Vite** | Front-end build tool that bundles the WebApp's JavaScript and CSS into `wwwroot/dist`. |
| **Workshop Planning** | The aggregate root in the Workshop Management bounded context. Represents the maintenance job schedule for a single day. |

---
[← Back to arc42 index](arc42.md)
