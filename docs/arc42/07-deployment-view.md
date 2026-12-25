# 7. Deployment View

## 7.1 Docker Compose (Local Development)

The primary deployment model is Docker Compose. All services and infrastructure are defined in `docker-compose.yml`.

![Deployment View](img/07-deployment.png)

*Diagram source: [diagrams/07-deployment.puml](diagrams/07-deployment.puml)*

### Container Images

The images and their tags are defined in `src/docker-compose.yml`.

| Container | Ports (host:container) |
|-----------|----------------------|
| rabbitmq | 15672:15672 (management UI), 5672:5672 (AMQP) |
| postgres | 5433:5432 |
| mailserver | 25:1025 (SMTP), 4000:1080 (web UI) |
| logserver | 5341:80 |
| vehiclemanagementapi | 5000 (dynamic) |
| customermanagementapi | 5100 (dynamic) |
| workshopmanagementapi | 5200 (dynamic) |
| auditlogservice | — |
| invoiceservice | — |
| notificationservice | — |
| timeservice | — |
| workshopmanagementeventhandler | — |
| webapp | 7005:7005 |

- All third-party images are pinned to a specific version. RabbitMQ 4.x can't start on data written by 3.x, so wipe `.containerdata/rabbitmq` once after switching versions (Pitstop doesn't migrate broker data; the queues and exchanges are declared again at startup).
- PostgreSQL listens on host port 5433, so a locally installed PostgreSQL (5432) doesn't get in the way. All images are multi-architecture, so the setup runs natively on arm64 (Apple Silicon) and x64 ([ADR-0007](../ADRs/0007-postgresql-as-single-database-platform.md)).
- MailDev 2.x runs as non-root and listens on 1025 (SMTP) and 1080 (web UI). Inside the Compose network the services therefore use `mailserver:1025` (Production settings); from the host it is still `localhost:25` (Development settings) and `http://localhost:4000`.

### Data Volumes

Stateful containers mount folders under `.containerdata/` so their data survives a restart or recreation of the container:

| Container | Host folder | Content |
|-----------|-------------|---------|
| rabbitmq | Exchanges, queues (including the dead-letter queues) and their messages |
| postgres | All databases. The image keeps its data in a sub folder per major version (`<major>/docker`), so a later major-version upgrade can run next to the old data. |
| auditlogservice | Daily audit log files |


### RabbitMQ Topology

Each consuming service has a durable queue bound to the fanout exchange, plus a dead-letter exchange `<queue>.dlx` and dead-letter queue `<queue>.dlq` ([ADR-0011](../ADRs/0011-dead-letter-failed-messages.md)). The dead-letter queues are visible in the management UI at `http://localhost:15672`; check them after a failure.

> **Queue arguments are fixed:** RabbitMQ refuses to redeclare an existing queue with different arguments (`PRECONDITION_FAILED`). A `.containerdata/rabbitmq` folder with queues that lack the dead-letter argument must be wiped (or those queues deleted in the management UI) before the services start. Messages still in those queues are lost. See the release notes in the [library README](../../src/Infrastructure.Messaging/README.md).

### Startup Order

RabbitMQ and PostgreSQL have a Compose `healthcheck` (`rabbitmq-diagnostics -q ping`, and `pg_isready -h localhost`; over TCP, because during the first-time initialization the image runs a temporary server on the Unix socket only). The services wait for them with `depends_on: condition: service_healthy`. The mailserver (InvoiceService, NotificationService) and the APIs (WebApp) are only awaited with `condition: service_started`: the mailserver has no health check, and the API `HEALTHCHECK` runs every 30 s, so waiting for `healthy` would slow down startup considerably. The WebApp shows its offline page while an API is not ready yet.

The services still wait for their dependencies themselves, for a restart of a dependency later on and for Kubernetes (which has no `depends_on`):

- RabbitMQ connection: 9 retries, 5 s apart.
- Database creation / migration: 5–10 retries, 5–10 s apart, run once before the service starts handling requests or messages. A service whose database stays unreachable fails to start (visible in the logs) instead of failing on the first message.

## 7.2 Kubernetes

Kubernetes manifests are provided in the `src/k8s/` folder. The deployment includes:

- **Deployments** for each service
- **Services** (ClusterIP) for internal networking
- **NodePort** services for external access (WebApp, RabbitMQ management, Seq, MailDev)
- PostgreSQL (`postgres.yaml`, `postgres-istio.yaml`, `postgres-linkerd.yaml`): reachable from the host on NodePort `30000`, readiness probe `pg_isready`. The Istio variant names the Service port `tcp-postgres`, so Istio treats the traffic as plain TCP.
- MailDev: Service port 1025 → 1025 (SMTP) and 4000 → 1080 (web UI, nodePort `30002`). Images are pinned to the same versions as in Docker Compose.
- Persistent volumes: only the AuditlogService has one, the 1Gi `ReadWriteOnce` PersistentVolumeClaim `auditlog-pvc`, mounted at `/var/log/pitstop/auditlog`. Its Deployment uses `strategy: Recreate`, because the volume can be attached to one pod at a time. The databases and the RabbitMQ queues have no volume and are lost when their pods are recreated (TD14 in [chapter 11](11-risks-and-technical-debt.md#112-technical-debt)).
- CustomerManagementAPI "v2" (`customermanagementapi-v2*.yaml`) runs the same `pitstop/customermanagementapi:1.0` image as v1, with `Features__LoyaltyLevel=true`. The `version: "2.0"` labels are what the mesh routing (canary, mirroring) selects on ([ADR-0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md)).
- When CustomerManagementAPI v1 and v2 run side by side (canary, `customermanagementapi-v2*.yaml`), both instances run an outbox dispatcher on the same database, so an event is occasionally published twice. This is accepted: delivery is at-least-once and consumers are idempotent ([ADR-0014](../ADRs/0014-transactional-outbox.md)).

### Optional: Service Mesh

Two service mesh implementations are supported:

- **Istio** — VirtualService and DestinationRule resources for traffic management, canary releases, fault injection, and traffic mirroring.
- **Linkerd** — Alternative lightweight service mesh with automatic proxy injection.

See [ADR-0010](../ADRs/0010-kubernetes-with-service-mesh.md) for details.

## 7.3 Docker Image Build

All services use multi-stage Docker builds:

1. **SDK image** (`dotnet-sdk-base-dockerfile`) — Used for building the application.
2. **Runtime image** (`dotnet-aspnet-base-dockerfile` or `dotnet-runtime-base-dockerfile`) — Minimal image for running the compiled application.
   - API services use the ASP.NET base image (includes web server).
   - Background services use the runtime-only base image.

The APIs and the WebApp include a `HEALTHCHECK` statement that periodically calls the service's `/hc` endpoint with `curl`. The `mcr.microsoft.com/dotnet/aspnet` image doesn't contain `curl`, so `dotnet-aspnet-base-dockerfile` installs it. Check the result with `docker inspect --format '{{.State.Health}}' <container>` (not yet verified against a running system, see R9 in [chapter 11](11-risks-and-technical-debt.md)).

### WebApp Build

The WebApp build stage installs Node.js and pnpm and builds the front-end before `dotnet publish`:

1. `pnpm install --frozen-lockfile` — exactly the versions in `pnpm-lock.yaml`.
2. `pnpm audit --audit-level high` — the build fails on high or critical vulnerabilities.
3. `pnpm run build` — Vite bundles the assets into `wwwroot/dist`.

See [ADR-0017](../ADRs/0017-front-end-libraries-via-pnpm-and-vite.md).

### Messaging Library Package Source

All service images are built `FROM` the .NET SDK base image. When the solution runs in *local package mode* (`SwitchPackageSource local`, see [ADR-0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md)), that base image also contains the generated `nuget.config` and the local feed, so the services restore the locally packed `Pitstop.Infrastructure.Messaging`. Rebuild all images (`src/scripts/RebuildAllDockerImages`) after every switch and every local pack.

---
[← Back to arc42 index](arc42.md)
