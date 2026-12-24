# 9. Architecture Decisions

Architecture decisions are recorded as Architecture Decision Records (ADRs) in the [ADRs](../ADRs/) folder.

| ADR | Title | Status | Summary |
|-----|-------|--------|---------|
| [0001](../ADRs/0001-microservices-architecture.md) | Microservices Architecture | Accepted | System is structured as microservices with independent services, per-service databases, and event-driven communication. Intentionally designed as a reference implementation despite the operational overhead being disproportionate to the functional scope. |
| [0002](../ADRs/0002-polyglot-design-per-microservice.md) | Polyglot Design per Microservice | Accepted | Each microservice is designed fit-for-purpose. Event Sourcing and DDD applied exclusively to WorkshopManagementAPI (core domain); Customer and Vehicle Management use simple CRUD. Different services warrant different design approaches. |
| [0003](../ADRs/0003-dotnet-as-implementation-platform.md) | .NET as Implementation Platform | Accepted | All services implemented in .NET/C#. Single technology stack keeps the solution accessible to target audience. |
| [0004](../ADRs/0004-rabbitmq-as-message-broker.md) | RabbitMQ as Message Broker | Accepted | RabbitMQ is the asynchronous message broker. Push-based event notification with queue semantics; Kafka's strengths (long-term replay, persistent log) aren't needed since replay is handled at application level via the event store. |
| [0005](../ADRs/0005-time-service-for-time-progression.md) | Dedicated Time Service for Time Progression | Accepted | A dedicated TimeService publishes `DayHasPassed` events. All services subscribe to this rather than managing internal timers. Enables deterministic and testable time-dependent behaviour. |
| [0006](../ADRs/0006-no-api-gateway.md) | No API Gateway | Accepted | No API gateway or BFF layer. WebApp calls backend APIs directly via Refit. Keeps solution focused on core microservices patterns. |
| [0007](../ADRs/0007-sql-server-as-single-database-platform.md) | SQL Server as Single Database Platform | Accepted | All services use SQL Server. Avoids polyglot persistence complexity; keeps operational footprint and cognitive overhead minimal. |
| [0008](../ADRs/0008-seq-for-centralized-logging.md) | Seq for Centralized Logging | Accepted | Seq as centralized log aggregation server with Serilog structured logging. Single-container deployment; first-class .NET/Serilog support; demo-friendly web UI. |
| [0009](../ADRs/0009-infrastructure-messaging-abstraction.md) | Infrastructure Messaging Abstraction | Accepted | All messaging through `IMessagePublisher`/`IMessageHandler` interfaces. No direct RabbitMQ.Client dependency in services. Enables broker portability and testability. |
| [0010](../ADRs/0010-kubernetes-with-service-mesh.md) | Kubernetes with Service Mesh Support | Accepted | Kubernetes manifests for plain deployment and optional Istio/Linkerd service mesh. Supports conference talks about service meshes. |
| [0011](../ADRs/0011-dead-letter-failed-messages.md) | Dead-Letter Failed Messages | Accepted | The message handler acks or nacks every message. Failed messages go to a per-queue dead-letter queue that the library declares itself. Prefetch limit via `BasicQos`. Messaging library 7.0.0. |
| [0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md) | Consume Infrastructure.Messaging as a Versioned NuGet Package | Accepted | Services keep a `PackageReference`; every library change gets a new version and is tested through a local feed (`SwitchPackageSource`) before publishing. |
| [0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md) | Idempotent Consumers and At-Least-Once Delivery | Accepted | Consumers tolerate duplicates, batches isolate failures per item, and invoices get a `Sent` flag so a failed mail is resent instead of lost or duplicated. |
| [0014](../ADRs/0014-transactional-outbox.md) | Transactional Outbox for Reliable Event Publication | Accepted | Data and outgoing events are stored in one transaction (outbox table, or the event store itself); one `OutboxDispatcher` in the messaging library publishes them in order, woken by a signal with 5 s polling as a safety net. At-least-once. |
| [0015](../ADRs/0015-problemdetails-as-api-error-contract.md) | ProblemDetails as the API Error Contract | Accepted | All API errors are ProblemDetails; domain exceptions map centrally to 400/404/409. |
| [0016](../ADRs/0016-webapp-http-resilience.md) | WebApp HTTP Resilience — Retry Only Safe Requests | Accepted | Retries in a `DelegatingHandler`, GET only, transient errors only, exponential backoff. Ids created before the call. API messages shown to the user. |
| [0017](../ADRs/0017-front-end-libraries-via-pnpm-and-vite.md) | Front-End Libraries via pnpm and Vite | Accepted | Bootstrap 5 / jQuery 3.7 as pnpm packages bundled by Vite; no CDN; `pnpm audit` in the Docker build. |
| [0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md) | CustomerManagementAPI v2 as a Feature Flag | Accepted | The loyalty level ("v2") is behind the config flag `Features:LoyaltyLevel`; the k8s v2 deployment runs the v1 image with the flag on. No separate 2.0 image, no commented-out code. |
| [0019](../ADRs/0019-system-text-json.md) | System.Text.Json as the Only JSON Serializer | Accepted | All JSON (messages, event store, APIs, WebApp clients) with System.Text.Json; Newtonsoft.Json removed. Messages keep readonly fields (`IncludeFields`), PascalCase and the tuples (`Item1..3`). |

---
[← Back to arc42 index](arc42.md)
