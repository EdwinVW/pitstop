# Release Notes

## 2026-12-25 — PostgreSQL as the database platform

### What changed
- All services that store data now use **PostgreSQL** instead of SQL Server: one PostgreSQL server, one database per service.
- Pitstop now runs natively on Apple Silicon Macs (arm64) and on x64, with Docker Compose and Kubernetes. SQL Server has no arm64 image.
- In Docker Compose, PostgreSQL listens on host port **5433**. In Kubernetes it is deployed with `src/k8s/postgres*.yaml`.

For details, see:
- [ADR-0007: PostgreSQL as the Single Database Platform](docs/ADRs/0007-postgresql-as-single-database-platform.md)
- [arc42 — Persistence](docs/arc42/08-cross-cutting-concepts.md#82-persistence) (incl. inspecting the databases) and [Deployment view](docs/arc42/07-deployment-view.md)

### Upgrading
1. Stop the running environment (`docker compose down`, or delete the Kubernetes deployments).
2. Delete the `src/.containerdata/sqlserver` folder. It is no longer used.
3. Start the environment again. The services create empty databases at startup.

Existing SQL Server data is **not** migrated.
