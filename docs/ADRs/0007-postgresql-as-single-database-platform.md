# ADR-0007: PostgreSQL as the Single Database Platform

## Status
Accepted

## Date
2026-12-25

## Context
Each microservice that requires persistence owns its own database schema, in line with the database-per-service principle. The services have varying persistence needs:

- **CustomerManagementAPI / VehicleManagementAPI**: Simple relational CRUD data.
- **WorkshopManagementAPI**: An event store — a sequence of domain events used to reconstruct aggregate state.
- **WorkshopManagementEventHandler**: A relational read model built from incoming events.
- **InvoiceService / NotificationService**: Relational reference data (customers, vehicles, maintenance jobs) consumed from events.
- **AuditlogService**: An append-only log of all system events.

Polyglot persistence — choosing the storage technology best suited to each service — could be justified: a document store for the audit log, a dedicated event database (e.g., EventStoreDB) for the event store, or a lightweight embedded database for simple read models.

Pitstop is used for talks and workshops, where many attendees bring an Apple Silicon Mac. The database platform must therefore:

- run natively in Docker on arm64 **and** x64 (Windows, Linux, Intel Macs), and on arm64 Kubernetes clusters;
- be familiar to the target audience (.NET developers, who mostly know SQL Server) in query language and features;
- support EF Core (CustomerManagementAPI, VehicleManagementAPI, WorkshopManagementEventHandler) and Dapper (WorkshopManagementAPI, InvoiceService, NotificationService) as the data access technologies.

## Decision
**PostgreSQL** (official `postgres` image, Debian-based) is the database platform for all services that require persistence. One server hosts the six databases, one per service.

- **Data access**: EF Core with `Npgsql.EntityFrameworkCore.PostgreSQL`, Dapper with `Npgsql`. One `Initial` migration per DbContext.
- **Naming**: lowercase table and column names without separators (`customer`, `licensenumber`). EF Core gets them from a small convention per DbContext (`UseLowercaseNames`); the Dapper SQL stays unquoted (`select * from Customer`), which PostgreSQL folds to the same lowercase names.
- **Date and time**: `DateTime` maps to `timestamp` (without time zone) for workshop wall-clock times (job start/end, invoice date) and to `timestamptz` for UTC instants (event store `Timestamp`, `OutboxMessage.CreatedAt`). No `Npgsql.EnableLegacyTimestampBehavior` switch. The WorkshopManagementAPI rejects (400) job times with a UTC or local `DateTimeKind`, so events always carry wall-clock times.
- **String comparison** is case-sensitive (PostgreSQL default). All lookups are on generated ids or values that flow unchanged through events; license numbers are upper-cased before they are stored and looked up.
- **Health check**: `AspNetCore.HealthChecks.NpgSql` (`AddNpgSql`) in WorkshopManagementAPI.
- **Tests**: no automated tests against a real PostgreSQL; the unit tests use in-memory SQLite (see TD4 in [chapter 11](../arc42/11-risks-and-technical-debt.md#112-technical-debt)).

## Rationale
The primary motivation for a *single* platform is pragmatism: using one database technology across all services avoids introducing multiple database engines into the infrastructure, which would increase the operational footprint and the number of technologies a developer must understand to work with the solution.

From a learning perspective, the focus of this solution is on microservices architecture patterns — not on demonstrating polyglot persistence. Introducing multiple database technologies would broaden the scope without contributing to the core educational goals. A relational database can adequately serve all the persistence needs present in this solution, even where a specialised store might be a more natural fit in a production context.

SQL Server would be the most familiar choice for .NET developers, but Microsoft publishes no SQL Server image for arm64 (see the alternatives). Of the engines that do run natively on arm64, PostgreSQL has the feature set closest to SQL Server and the best .NET support:

- Official multi-architecture images, maintained by the Docker community and the PostgreSQL project.
- Comparable features: CTEs, window functions, partial (filtered) indexes, `MERGE`, identity columns, transactional DDL. Common T-SQL constructs have a direct counterpart (for example `IF OBJECT_ID(...) IS NULL CREATE TABLE` → `CREATE TABLE IF NOT EXISTS`, `top (@n)` → `limit @n`, `if not exists ... insert` → `insert ... on conflict do nothing`).
- First-class .NET support: the EF Core provider is released in lockstep with EF Core, and the ADO.NET driver (`Npgsql`) is maintained by the same team.

Lowercase names keep the Dapper SQL readable, without quoting noise and without an extra package. Explicit `timestamp`/`timestamptz` mapping makes the intent of every date/time column visible instead of hiding it behind a compatibility switch.

## Consequences

### Positive
- Single database technology to install, configure, and operate locally (one Docker container).
- Developers only need familiarity with one database platform to work across all services.
- Keeps the infrastructure footprint and cognitive overhead of the solution to a minimum.
- Pitstop runs natively on Apple Silicon Macs, on x64 and on arm64 Kubernetes clusters.
- `insert ... on conflict do nothing` makes the idempotent inserts of the consumers race-free.

### Negative
- Not representative of polyglot persistence, which is a common and legitimate approach in real-world microservices systems.
- Some persistence patterns are a less natural fit for a relational database — notably the append-only audit log and the event store, which would map more naturally to a document store or a dedicated event database such as EventStoreDB.
- All services share a dependency on a single running PostgreSQL server, which in production would be a scalability and isolation concern.
- Developers who know SQL Server have to learn a different dialect and tooling (`psql` instead of `sqlcmd`, the PostgreSQL extension for VS Code instead of SSMS).
- Npgsql is strict about `DateTimeKind`: a `DateTime` with the wrong kind fails at runtime or is shifted by the session time zone. Wall-clock values written with Dapper therefore go through an `AsWallClockTime` helper. No automated test checks the round trips against a real server.
- String comparison is case-sensitive: `ab-12-cd` doesn't match `AB-12-CD` in SQL. Values used in lookups must be normalized before they are stored (as is done for license numbers).
- PostgreSQL aborts a whole transaction after an error. Code must never catch an error and continue within the same transaction.
- Cross-database queries aren't possible; tools such as the UITest `DatabaseCleaner` open one connection per database.

## Alternatives Considered
- **SQL Server**: the most familiar database for .NET developers, with first-class EF Core support. But Microsoft publishes no SQL Server image for arm64. On an Apple Silicon Mac it only runs emulated (Rosetta in Docker Desktop, `platform: linux/amd64`), which is slow, fragile and not supported by Microsoft, and it doesn't run on an arm64 Kubernetes cluster at all. Azure SQL Edge, which had an arm64 image and a T-SQL subset, was retired by Microsoft in September 2025. Rejected, because Pitstop must run natively on the Apple Silicon Macs of workshop attendees.
- **Babelfish for PostgreSQL**: T-SQL and the TDS wire protocol on PostgreSQL, so `Microsoft.Data.SqlClient` can be used. Closest to SQL Server in language, but there are only community images, the EF Core SQL Server provider is not supported against it (migrations use `sys.*` features Babelfish lacks) and it is mainly an AWS Aurora feature. Rejected.
- **MySQL / MariaDB**: native arm64 images, but further from T-SQL than PostgreSQL (no filtered indexes, no transactional DDL) and a weaker EF Core story (the Pomelo provider historically lags behind EF Core releases). Rejected.
- **Polyglot persistence**: Selecting the optimal storage technology per service (e.g., EventStoreDB for the event store, a document store for the audit log). More representative of real-world microservices, but out of scope for a solution focused on other architectural patterns. Rejected to keep the infrastructure footprint small and the solution focused.
