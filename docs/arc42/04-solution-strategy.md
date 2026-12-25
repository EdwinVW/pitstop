# 4. Solution Strategy

## 4.1 Technology Decisions

| Decision | Rationale |
|----------|-----------|
| **Microservices architecture** | Demonstrates decomposition, independent deployability, per-service data ownership, and eventual consistency. See [ADR-0001](../ADRs/0001-microservices-architecture.md). |
| **.NET / ASP.NET Core** | Author's expertise; single-stack keeps the solution accessible to .NET developers. See [ADR-0003](../ADRs/0003-dotnet-as-implementation-platform.md). |
| **RabbitMQ** | Push-based event notification with queue semantics; simpler than Kafka for the educational scope. See [ADR-0004](../ADRs/0004-rabbitmq-as-message-broker.md). |
| **PostgreSQL** | Single database platform avoids polyglot-persistence complexity; runs natively on arm64 and x64. See [ADR-0007](../ADRs/0007-postgresql-as-single-database-platform.md). |
| **Docker / Kubernetes** | Containerisation is the standard deployment model. Kubernetes manifests enable orchestration demos. See [ADR-0010](../ADRs/0010-kubernetes-with-service-mesh.md). |

## 4.2 Architectural Patterns & Approaches

| Pattern | Where Applied | Purpose |
|---------|---------------|---------|
| **Event-Driven Architecture** | All services | Services communicate asynchronously through domain events published to RabbitMQ. This decouples services and enables eventual consistency. |
| **Domain-Driven Design (DDD)** | WorkshopManagementAPI | The core bounded context uses Aggregates (`WorkshopPlanning`), value objects, and domain events to model complex business rules. |
| **Event Sourcing** | WorkshopManagementAPI | The `WorkshopPlanning` aggregate persists its state as a sequence of domain events in a dedicated event store, rather than as current-state snapshots. See [ADR-0002](../ADRs/0002-polyglot-design-per-microservice.md). |
| **CQRS** | WorkshopManagementAPI | Commands are transformed into events that modify the aggregate; a separate read-model is built by the WorkshopManagementEventHandler for query purposes. |
| **CRUD** | CustomerManagementAPI, VehicleManagementAPI | Supporting bounded contexts with simple lifecycle; Entity Framework Core with code-first migrations. |
| **Messaging Abstraction** | Infrastructure.Messaging library | `IMessagePublisher` and `IMessageHandler` interfaces decouple all services from the concrete broker implementation. See [ADR-0009](../ADRs/0009-infrastructure-messaging-abstraction.md). |
| **Dead-letter queues** | Infrastructure.Messaging library | Every message is acked or nacked; a message that fails goes to `<queue>.dlq` instead of being lost or stuck. See [ADR-0011](../ADRs/0011-dead-letter-failed-messages.md). |
| **Idempotent consumers (at-least-once)** | EventHandler, Invoice, Notification, WorkshopPlanning domain | A redelivered or replayed message has no extra effect. See [ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md). |
| **Transactional outbox** | Customer, Vehicle and Workshop Management APIs | Stores data and outgoing events in one transaction; a background dispatcher publishes them. A broker outage can't lose an event and doesn't block a request. See [ADR-0014](../ADRs/0014-transactional-outbox.md). |
| **ProblemDetails** | All APIs | One error contract with meaningful status codes. See [ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md). |
| **Retry only safe requests** | WebApp | GET requests are retried on transient errors; POSTs are sent once. See [ADR-0016](../ADRs/0016-webapp-http-resilience.md). |

## 4.3 Key Design Decisions

1. **Different design approaches per bounded context** — Workshop Management (core domain) uses DDD + event sourcing; Customer and Vehicle Management (supporting domains) use simple CRUD. This demonstrates that different services warrant different levels of design complexity.

2. **Dedicated Time Service** — Rather than using internal timers or cron jobs, a dedicated service publishes `DayHasPassed` events. This makes time-dependent behaviour fully deterministic and testable. See [ADR-0005](../ADRs/0005-time-service-for-time-progression.md).

3. **No API Gateway** — The WebApp calls backend APIs directly using Refit typed HTTP clients. This keeps the solution focused on core microservices patterns. See [ADR-0006](../ADRs/0006-no-api-gateway.md).

4. **Centralized logging with Seq** — All services use Serilog for structured logging and send log events to a central Seq server. This provides a single pane of glass for observability. See [ADR-0008](../ADRs/0008-seq-for-centralized-logging.md).

5. **Read-model in Workshop Management** — The WorkshopManagementEventHandler builds a read-model with cached Customer and Vehicle data. This ensures Workshop Management can operate autonomously even when other services are offline.

6. **Never lose a message silently** — Events are stored with their data in one transaction and published from a transactional outbox ([ADR-0014](../ADRs/0014-transactional-outbox.md)), failed messages are dead-lettered ([ADR-0011](../ADRs/0011-dead-letter-failed-messages.md)), and consumers are idempotent so redelivered and replayed messages are safe ([ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)). The result is at-least-once delivery from the API to every consumer.

7. **Demo-first configuration** — Credentials stay in plain-text configuration so the system starts with a single `docker compose up`.

---
[← Back to arc42 index](arc42.md)
