# Release Notes

## 2026-12-25

### What changed
- All services that store data now use **PostgreSQL** instead of SQL Server: one PostgreSQL server, one database per service.
- Pitstop now runs natively on Apple Silicon Macs (arm64) and on x64, with Docker Compose and Kubernetes. SQL Server has no arm64 image.
- In Docker Compose, PostgreSQL listens on host port **5433**. In Kubernetes it is deployed with `src/k8s/postgres*.yaml`.

For details, see:
- [ADR-0007: PostgreSQL as the Single Database Platform](docs/ADRs/0007-postgresql-as-single-database-platform.md)
- [arc42 — Persistence](docs/arc42/08-cross-cutting-concepts.md#82-persistence) (incl. inspecting the databases) and [Deployment view](docs/arc42/07-deployment-view.md)

### Upgrading
> Existing SQL Server data is **not** migrated to PostgreSQL, and there is no automatic migration. Start from scratch with empty databases.

1. Stop the running environment (`docker compose down`, or delete the Kubernetes deployments).
2. Delete the `src/.containerdata/sqlserver` folder. It is no longer used.
3. Start the environment again. The services create empty databases at startup.

## 2026-12-24

### What changed
- **Reliable messaging** (`Pitstop.Infrastructure.Messaging` 7.0.0):
  - Failed messages go to a dead-letter queue (`<queue>.dlq`) instead of being lost.
  - All consumers are idempotent, so a message that is delivered more than once is processed only once.
  - The APIs publish events through a transactional outbox, so a RabbitMQ outage no longer loses events.
- **Bug fixes** in message processing, invoicing and SMTP: amount overflow, duplicate invoices, batch resilience, authentication and retry. The EventHandler now recovers from database errors.
- **APIs:** errors are returned as ProblemDetails with correct status codes, and input validation and domain rules are stricter.
- **TimeService:** `DayHasPassed` now carries the date.
- **WebApp 2.0.0:**
  - Refit clients that retry only GET requests.
  - CSRF validation.
  - Bootstrap 5, with front-end libraries managed by pnpm and bundled with Vite (`wwwroot/lib` is removed).
- **CustomerManagementAPI v2** is no longer a separate `2.0` image. It is the `1.0` image with the feature flag `Features:LoyaltyLevel` switched on.
- **JSON:** System.Text.Json replaces Newtonsoft.Json everywhere (`Pitstop.Infrastructure.Messaging` 8.0.0). The JSON format of messages and the event store is unchanged.
- **Docker and Kubernetes:**
  - Pinned image versions: RabbitMQ 4.2, MailDev 2.2.1 and Seq 2025.2.
  - Health checks.
  - The audit log is persisted (`src/.containerdata/auditlog`, a PVC in Kubernetes).
- **Tests:** unit test projects were added for all services, and the UITest is more stable.
- Packages were updated and vulnerabilities resolved. Demo credentials are marked as demo-only (see the README).

For details, see:
- ADR-0011 to ADR-0019 in [docs/ADRs](docs/ADRs/) (dead-lettering, outbox, idempotency, ProblemDetails, WebApp resilience, pnpm/Vite, feature flag, System.Text.Json)
- [arc42 — Architecture decisions](docs/arc42/09-architecture-decisions.md) and [Cross-cutting concepts](docs/arc42/08-cross-cutting-concepts.md)

### Upgrading
> Existing data is **not** migrated, and there is no automatic migration. Start from scratch with empty databases and queues.

1. Stop the running environment (`docker compose down`, or delete the Kubernetes deployments).
2. Delete the `src/.containerdata/rabbitmq` folder. RabbitMQ 4.x can't start on 3.x data, and the queues are now declared with dead-letter arguments.
3. Rebuild the images (`docker compose build`). The `pitstop/customermanagementapi:2.0` image is no longer needed.
4. To build the WebApp outside Docker, install Node.js and pnpm.

## 2026-12-17

### What changed
- `Pitstop.Infrastructure.Messaging` 6.0.0: the `Start` and `Stop` methods of the RabbitMQ message handler and publisher are asynchronous and handle connection errors properly.

### Upgrading
- Code that uses the library directly must `await` `StartAsync` / `StopAsync` (breaking change).

## 2026-06-23

### What changed
- The WebApp uses **pnpm** instead of npm for its front-end build.

## 2026-04-11

### What changed
- Unit tests for the InvoiceService and NotificationService.
- Test-data builders moved to the shared `TestUtils` project.

## 2026-04-08

### What changed
- Architecture documentation: **ADRs** in `docs/ADRs` and an **arc42** description in `docs/arc42`.

## 2025-10-31

### What changed
- The WebApp front-end build uses **Vite** instead of Gulp, Bower and `bundleconfig.json`. The bundles are written to `wwwroot/dist`.

## 2025-07-04

### What changed
- The UI tests use **Playwright** instead of Selenium; ChromeDriver is no longer needed.
- All test projects use **MSTest** instead of xUnit.

## 2024-06-04

### What changed
- `Pitstop.Infrastructure.Messaging` 5.1.0: a RabbitMQ virtual host can be configured.

## 2024-02-01

### What changed
- The `src/k8s` folder is restructured: the Istio and Linkerd scripts each have their own subfolder.

### Upgrading
- Update any scripts or shortcuts that call the service-mesh scripts with their old path.

## 2022-10-05

### What changed
- Pitstop runs on ARM devices (such as Apple Silicon Macs) by using the Azure SQL Edge image instead of SQL Server.
- The WebApp listens on port **7005** instead of 7000.

## 2022-05-25

### What changed
- **Central package management:** all NuGet versions are defined in `src/Directory.Packages.props`.
- Custom .NET base images for the Docker builds (`src/dotnet-*-base-dockerfile`).

## 2020-03-01

### What changed
- WorkshopManagement domain: a `ValueObject` base class with the `LicenseNumber` and `Timeslot` value objects.

## 2019-11-11

### What changed
- `Pitstop.Infrastructure.Messaging` is consumed as a NuGet package from nuget.org.
- The workshop description is removed from the repository.

## 2019-10-21

### What changed
- WorkshopManagement domain: the DDD building blocks (`AggregateRoot`, `Entity`) are extracted into a core folder, and the aggregate raises its events through the base class.

## 2019-06-25

### What changed
- The WebApp calls the APIs with `HttpClientFactory`.

## 2019-03-21

### What changed
- All console services (Auditlog, Invoice, Notification, Time and the EventHandler) run on the .NET **generic host**.

## 2019-02-28

### What changed
- Application Insights is removed. Logging and monitoring use Serilog and Seq.

## 2019-02-09

### What changed
- **Service mesh:** Istio and Linkerd manifests and scripts.
- Demo scenarios: a CustomerManagementAPI **v2** (loyalty level) for canary releases, traffic mirroring and fault injection.
- Load-test scripts and Kiali and Jaeger dashboards (with Istio tracing).

## 2019-01-30

### What changed
- Pitstop can be deployed to **Kubernetes** with the manifests and scripts in `src/k8s`.

## 2019-01-25

### What changed
- The API Gateway (Ocelot) and the Consul service discovery are removed. The WebApp calls the APIs directly.

## 2019-01-03

### What changed
- Unit tests for the WorkshopManagement domain and an automated UI test.

## 2018-12-18

### What changed
- [**Breaking**] The message classes are refactored, and the WorkshopManagementAPI uses command handlers.
- [**Breaking**] The event-store mechanism of the WorkshopManagementAPI is refactored.

### Upgrading
- Clear the existing event store (`ClearDatabases.sql`). Existing events are not migrated.

## 2018-11-20

### What changed
- The `Infrastructure` library is split into `Infrastructure.Messaging` and `Infrastructure.ServiceDiscovery`.

## 2018-10-15

### What changed
- Dynamic service discovery with **Consul** for the APIs, used by the API Gateway.

## 2018-09-16

### What changed
- Health checks for the APIs, the WebApp and the API Gateway.

## 2018-08-24

### What changed
- Structured logging with **Serilog** and **Seq**.

## 2018-07-19

### What changed
- An **API Gateway** (Ocelot) with load balancing, and extra resilience for calls to the APIs.

## 2018-03-19

### What changed
- Monitoring with **Application Insights**.

## 2017-09-26

### What changed
- First version of Pitstop on GitHub.
