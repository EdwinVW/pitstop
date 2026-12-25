# 2. Architecture Constraints

## 2.1 Technical Constraints

| Constraint | Description |
|------------|-------------|
| **.NET / C#** | All services are implemented in .NET and C#. This keeps the solution accessible to the target audience (.NET developers) and enables shared libraries via NuGet. See [ADR-0003](../ADRs/0003-dotnet-as-implementation-platform.md). |
| **Docker** | Every service and all infrastructure components run as Linux Docker containers. Docker Compose is the primary local orchestration tool. |
| **PostgreSQL** | A single PostgreSQL server is used as the database platform for all services. This is a deliberate simplification; production deployments would use separate instances. It must run natively on arm64 (Apple Silicon) and x64. See [ADR-0007](../ADRs/0007-postgresql-as-single-database-platform.md). |
| **RabbitMQ** | RabbitMQ is the sole message broker for all asynchronous inter-service communication. See [ADR-0004](../ADRs/0004-rabbitmq-as-message-broker.md). |
| **Node.js + pnpm** | The WebApp front-end libraries are pnpm packages bundled by Vite, so building the WebApp needs Node.js and pnpm (locally and in the Docker build stage). See [ADR-0017](../ADRs/0017-front-end-libraries-via-pnpm-and-vite.md). |

## 2.2 Organisational Constraints

| Constraint | Description |
|------------|-------------|
| **Educational purpose** | The solution is a reference implementation for conference talks and workshops. Architectural decisions prioritise demonstrability and clarity over production readiness. |
| **Single developer** | The project is maintained by a single developer, which limits the breadth of technology choices and favours simplicity. |
| **Open source** | The code is publicly available on GitHub. No proprietary dependencies or licences are used (except Seq, which has a free tier for development). |

## 2.3 Conventions

| Convention | Description |
|------------|-------------|
| **Per-service database** | Each service owns its data and accesses it through its own database schema. No shared databases between services (logical separation on a single PostgreSQL server). |
| **Asynchronous communication** | Services communicate exclusively through events via RabbitMQ. There are no synchronous service-to-service calls (only the WebApp calls APIs synchronously). |
| **Infrastructure.Messaging abstraction** | All message-broker interaction goes through the `IMessagePublisher` / `IMessageHandler` interfaces. No service directly depends on `RabbitMQ.Client`. See [ADR-0009](../ADRs/0009-infrastructure-messaging-abstraction.md). |
| **Messaging library as a NuGet package** | Services reference `Pitstop.Infrastructure.Messaging` as a versioned package, not as a project. Every library change gets a new version; `SwitchPackageSource` tests it through a local feed first. See [ADR-0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md). |
| **Publish events through the outbox** | An API never publishes an event during a request. It stores the event in the same transaction as the data, and the `OutboxDispatcher` publishes it. See [ADR-0014](../ADRs/0014-transactional-outbox.md). |
| **Idempotent consumers** | Every message handler must tolerate receiving the same message twice (at-least-once delivery). See [ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md). |
| **ProblemDetails for API errors** | API errors are returned as ProblemDetails with a meaningful status code (400/404/409/500). See [ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md). |
| **Mapping with `CreateFrom`** | Mapping code is a static `CreateFrom(<source>)` method on the target type; no mapping libraries. See [section 8.6](08-cross-cutting-concepts.md#86-mapping). |
| **Polly v8 for resilience** | Retries use the Polly v8 `ResiliencePipeline` API with `ExecuteAsync`. The legacy v7 `Policy` API is not used. |
| **Initialize databases at startup** | Every service creates or migrates its database once, asynchronously, before it starts handling requests or messages. Never in a constructor or per request. |

---
[← Back to arc42 index](arc42.md)
