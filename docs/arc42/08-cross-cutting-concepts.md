# 8. Cross-cutting Concepts

## 8.1 Messaging and Event-Driven Communication

All inter-service communication is asynchronous and event-driven via RabbitMQ:

- **Publishing**: Events are published with `IMessagePublisher.PublishMessageAsync(messageType, message, routingKey)`. The publisher is a singleton with one connection; concurrent publishes are serialized. The APIs never call it during a request: they store the event in a transactional outbox, and the `OutboxDispatcher` publishes it (see [Transactional outbox](#transactional-outbox)). The TimeService has no database and publishes directly.
- **Consuming**: Background services implement `IMessageHandlerCallback.HandleMessageAsync(messageType, message)` and register with `IMessageHandler.StartAsync(callback)`. The callback returns `true` when the message was processed and `false` when it failed.
- **Exchange type**: Fanout — every subscribed queue receives every message.
- **Settlement**: Manual acknowledgement. `true` → ack. `false`, an exception or a missing `MessageType` header → nack without requeue, so the message moves to the dead-letter queue `<queue>.dlq`. See [ADR-0011](../ADRs/0011-dead-letter-failed-messages.md) and [section 6.5](06-runtime-view.md#65-a-message-cant-be-processed-dead-lettering).
- **Flow control**: `BasicQos` with `PrefetchCount` (default 10). A consumer still processes one message at a time, so the order within a queue is kept.
- **Connection retry**: Connecting to RabbitMQ is retried 9 times with a constant 5 s delay (Polly `ResiliencePipeline`), for both publisher and handler. After a successful connect, RabbitMQ.Client's automatic recovery handles connection loss.
- **Delivery guarantee**: At-least-once, end to end. The outbox publishes every stored event at least once ([ADR-0014](../ADRs/0014-transactional-outbox.md)), and consumers are idempotent ([ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)).
- **Abstraction**: The `Infrastructure.Messaging` library decouples services from the concrete broker ([ADR-0009](../ADRs/0009-infrastructure-messaging-abstraction.md)) and is consumed as a versioned NuGet package ([ADR-0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md)).

### Transactional outbox

An API stores an outgoing event in its own database, in the same transaction as the data, and publishes it afterwards from the background. See [ADR-0014](../ADRs/0014-transactional-outbox.md) and the [library README](../../src/Infrastructure.Messaging/README.md#transactional-outbox).

| API | Outbox | After publishing |
|-----|--------|------------------|
| CustomerManagementAPI, VehicleManagementAPI | `OutboxMessage` table (EF Core): `Sequence` (identity, publish order), `MessageId`, `MessageType`, `Data` (the JSON as published, `text`), `CreatedAt`. Added in the same `SaveChangesAsync` as the entity. | Row is deleted (`EfOutboxStore`), so the table only holds pending messages. |
| WorkshopManagementAPI | The event store: `WorkshopPlanningEvent.Published` (`boolean`), written as `false` with the events. A partial index on `Published = false` keeps the lookup cheap. | `Published = true` (`PostgresWorkshopPlanningOutboxStore`). |

- After the commit, the request calls `IOutboxSignal.Notify()`, which wakes up the `OutboxDispatcher` in-process. Normally an event is published within milliseconds.
- The dispatcher also polls every 5 seconds. That picks up messages whose signal was missed (a restart right after the commit, a broker outage).
- Messages are published in order (`Sequence`, or `Timestamp`/`Id`/`Version` for the event store; the `Timestamp` is UTC, because local time repeats an hour when daylight saving time ends), in batches of 100. A cycle stops at the first failure, so order is kept and an outage gives one log entry per cycle, not one per message.
- There is one publish path: only the dispatcher publishes. A request never waits for the broker.

### Writing a message handler

Every consumer follows the same rules:

1. Deserialize **inside** the try block, so invalid JSON leads to a dead-lettered message instead of an exception outside the handler.
   Deserialize with `MessageSerializer` (`Deserialize(json)` for the `JsonNode`, then `Deserialize<T>(node)`), never with `JsonSerializer` and own options (see [JSON serialization](#json-serialization)).
2. Treat "already exists" as success (idempotency); treat every other error as failure and return `false`.
3. In a batch (such as `DayHasPassed`), catch errors **per item**, log them and continue. Only return `false` when the batch as a whole failed.
4. Never keep state such as a `DbContext` across messages; create it per message.

### JSON serialization

All JSON is (de)serialized with **System.Text.Json** (no Newtonsoft.Json), see [ADR-0019](../ADRs/0019-system-text-json.md). Commands and events are classes with `public readonly` fields that are set through their single constructor, so every options instance sets **`IncludeFields = true`**; without it a message is serialized as `{}`.

| Channel | Where the options live | Conventions |
|---------|------------------------|-------------|
| RabbitMQ messages and outbox `Data` | `MessageSerializer` (Infrastructure.Messaging) | PascalCase, read case-insensitively; enums as camelCase text; dates ISO 8601 (`DateOnly` as `"2026-12-24"`) |
| Event store (WorkshopManagementAPI) | `EventStoreSerializer` | Same as the messages, indented |
| API requests and responses | `AddJsonOptions` and `ConfigureHttpJsonOptions` (ProblemDetails) in each API's `Program.cs` | ASP.NET Core web defaults: camelCase, read case-insensitively; enums numeric, except `MaintenanceJobDTO.Status` (text) |
| WebApp → APIs | `RestClientRegistration.CreateRefitSettings()` | Web defaults, enums as text or number; `DefaultJsonTypeInfoResolver`, because Refit never builds type metadata by reflection itself |

Things to know:

- System.Text.Json serializes by the **declared** type. Code that serializes a base type (`Event`, `object`) passes the runtime type (`value.GetType()`), otherwise only the base-class fields are written.
- The tuples in `MaintenanceJobPlanned` and `PlanMaintenanceJob` (`CustomerInfo`, `VehicleInfo`) are serialized as `Item1`, `Item2`, `Item3` (camelCase over HTTP), because tuple element names don't exist at runtime.
- A constructor parameter must match a field by name (case-insensitive); a parameter without a matching field makes deserialization fail.
- `CustomerDTO.LoyaltyLevel` is left out when it is `null` (`[JsonIgnore(Condition = WhenWritingNull)]`), so the v1 response has no `loyaltyLevel` property ([ADR-0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md)).

### Domain Events

| Event | Published by | Consumed by |
|-------|-------------|-------------|
| `CustomerRegistered` | CustomerManagementAPI | WorkshopMgmtEventHandler, NotificationService, InvoiceService, AuditlogService |
| `VehicleRegistered` | VehicleManagementAPI | WorkshopMgmtEventHandler, AuditlogService |
| `WorkshopPlanningCreated` | WorkshopManagementAPI | AuditlogService |
| `MaintenanceJobPlanned` | WorkshopManagementAPI | WorkshopMgmtEventHandler, NotificationService, InvoiceService, AuditlogService |
| `MaintenanceJobFinished` | WorkshopManagementAPI | WorkshopMgmtEventHandler, NotificationService, InvoiceService, AuditlogService |
| `DayHasPassed` | TimeService | NotificationService, InvoiceService, AuditlogService |

License numbers in `VehicleRegistered` and `MaintenanceJobPlanned` are always upper case. `DayHasPassed` carries the date that just started (`Date`, for example `"2026-12-22"`), so every consumer works on the same day.

## 8.2 Persistence

### Database-per-service

Each service has its own database on the shared PostgreSQL server ([ADR-0007](../ADRs/0007-postgresql-as-single-database-platform.md)):

| Service | Database | ORM / Data Access |
|---------|----------|-------------------|
| CustomerManagementAPI | `CustomerManagement` | Entity Framework Core (code-first migrations), including the `OutboxMessage` table |
| VehicleManagementAPI | `VehicleManagement` | Entity Framework Core (code-first migrations), including the `OutboxMessage` table |
| WorkshopManagementAPI | `WorkshopManagementEventStore` | Dapper (event store, also the outbox) |
| WorkshopManagementAPI | `WorkshopManagement` | Dapper (reads the read-model / reference data) |
| WorkshopManagementEventHandler | `WorkshopManagement` | Entity Framework Core (writes the read-model; `DbContext` per message) |
| NotificationService | `Notification` | Dapper |
| InvoiceService | `Invoicing` | Dapper |
| AuditlogService | — | Plain text files on a volume (no database) |

### Database Initialization at Startup

Every service creates or migrates its database **once, asynchronously, before** it handles requests or messages (in `Program.cs`, with a Polly `ResiliencePipeline`). Never in a constructor or per request. If the database stays unreachable after the retries, the service fails to start, which is visible in the logs.

The EF Core databases are created and updated with migrations (one `Initial` migration per DbContext). The Dapper-based databases (event store, Invoicing, Notification) are created with idempotent DDL: the repository checks `pg_database` on the `postgres` maintenance database and runs `CREATE DATABASE` when needed (a concurrent create by another instance is ignored), then runs `CREATE TABLE IF NOT EXISTS` / `CREATE INDEX IF NOT EXISTS`. There is no upgrade code for older schemas: a schema change in a Dapper database needs its own idempotent DDL.

### Event Store

- Each event is stored with its aggregate id, version, timestamp (UTC, `timestamptz`), message type and JSON data (`text`), plus the `Published` flag of the outbox.
- A unique violation on the primary key (`Id`, `Version`; PostgreSQL error `23505`) means another request stored the same version first and is turned into a `ConcurrencyException` (409).
- When an aggregate is replayed, the message type is resolved to its event class through the explicit `EventTypes` registry, not by type name. An unknown message type gives an exception that names it. Renaming or moving an event class therefore doesn't break stored events, and mapping an old message type to a new class (upcasting) is one entry in the registry.

### Naming

PostgreSQL folds unquoted names to lowercase; EF Core quotes the names in its SQL, Dapper SQL doesn't. All tables, columns, keys and indexes therefore have **lowercase names without separators** (`customer`, `licensenumber`):

- EF Core: `UseLowercaseNames` at the end of `OnModelCreating` in each DbContext. Every service has its own copy, because each service owns its persistence.
- Dapper: the SQL stays unquoted and PascalCase (`select * from Customer where CustomerId = @CustomerId`), which PostgreSQL folds to the same names. Dapper maps the columns to properties case-insensitively.
- Never quote a name in hand-written SQL (`"Customer"` is a different, non-existing table).

### Data Types

- Text uses `varchar(n)` when there is a maximum length and `text` otherwise (EF Core: `text` unless `HasMaxLength` is set). PostgreSQL text is always Unicode, so non-Latin characters and emoji are stored correctly.
- Flags use `boolean` (literals `true`/`false`; PostgreSQL doesn't cast an integer to a boolean).
- Money uses `numeric(18,2)`.
- Identity columns (`OutboxMessage.Sequence`) are `bigint generated by default as identity`.

### Date and Time

Npgsql is strict about `DateTimeKind`: it writes a `DateTime` with `Kind=Utc` as `timestamptz` and any other kind as `timestamp`, and reads a `timestamp` back with `Kind=Unspecified`. Every date/time column states which of the two it holds:

| Kind of value | Column type | Columns |
|---------------|-------------|---------|
| Workshop wall-clock time | `timestamp` (without time zone) | Job start/end times (WorkshopManagement, Invoicing, Notification), invoice date |
| UTC instant | `timestamptz` (with time zone) | Event store `Timestamp`, `OutboxMessage.CreatedAt` |

- EF Core: a convention in `ConfigureConventions` maps every `DateTime` to `timestamp`; UTC columns get `HasColumnType("timestamp with time zone")`. Writing a `Kind=Utc` value to a `timestamp` column throws.
- Dapper: wall-clock values go through `AsWallClockTime` (`DateTime.SpecifyKind(value, Unspecified)`) before they are written. Without it, a `Kind=Utc` value would be sent as `timestamptz` and silently shifted by the session time zone.
- WorkshopManagementAPI rejects (400) a job time with a UTC or local kind, for example `08:00Z` from Swagger, so events always carry wall-clock times. The WebApp sends times without an offset.
- No `Npgsql.EnableLegacyTimestampBehavior` switch.

### SQL Conventions (Dapper)

- Idempotent inserts (redelivered events) use `insert ... on conflict (<key>) do nothing`; this is also race-free.
- `limit @n` instead of `top (@n)`; `insert into`, never `insert` without `into`.
- PostgreSQL aborts a transaction after an error: never catch a database error and continue in the same transaction.
- String comparison is case-sensitive. All lookups are on generated ids or values that flow unchanged through events; license numbers are upper-cased by the VehicleManagementAPI.
- There are no cross-database queries; tooling such as the UITest `DatabaseCleaner` opens one connection per database.

### Connection strings

Format: `Host=postgres;Port=5432;Database=<database>;Username=postgres;Password=<demo password>` (Development settings: `Host=localhost;Port=5433`). Connection strings are changed with `NpgsqlConnectionStringBuilder` (for example to connect to the `postgres` maintenance database when creating a database), never with string replacement.

### Inspecting the databases

The PostgreSQL server is reachable from the host on `localhost:5433` (Docker Compose; 5433, so a locally installed PostgreSQL on 5432 doesn't get in the way) or `localhost:30000` (Kubernetes NodePort). To look at the data:

- `docker exec -it postgres psql -U postgres -d <database>` (`\l` lists the databases, `\dt` the tables), or
- a PostgreSQL client such as the PostgreSQL extension for VS Code, with user `postgres` and the password from `src/docker-compose.yml`.

Because names are lowercase (see [Naming](#naming)), unquoted SQL such as `select * from Customer` works.

## 8.3 Logging and Observability

- **Framework**: [Serilog](https://serilog.net/) with structured/semantic logging. Log calls use message templates (`"… {CustomerId}"`), not string interpolation. No `Console.WriteLine`.
- **Sinks**: Console and Seq server.
- **Enrichment**: Machine name is added to all log events for correlation in multi-container environments.
- **Central server**: [Seq](https://getseq.net/) at `http://localhost:5341` — provides searching, filtering, and dashboard capabilities over structured log data.
- **Personal data**: Message bodies with personal data (names, addresses, email, phone) are not logged to Seq. The AuditlogService logs only message type and id; the full message goes to the audit file.
- **Dead-letter queues**: failed messages are not visible in Seq alone; check the `*.dlq` queues in the RabbitMQ management UI as well.
- See [ADR-0008](../ADRs/0008-seq-for-centralized-logging.md).

## 8.4 Health Monitoring

- The APIs and the WebApp expose a health-check endpoint at `/hc`, using the health checks built into ASP.NET Core (`AddHealthChecks()` + `UseHealthChecks("/hc")`).
- Database checks: CustomerManagementAPI and VehicleManagementAPI use `AddDbContextCheck<T>()`; WorkshopManagementAPI checks both its databases with `AddNpgSql(...)` (`AspNetCore.HealthChecks.NpgSql`).
- The background services (workers) have no health endpoint.
- Docker `HEALTHCHECK` statements call the `/hc` endpoint every 30 seconds:
  ```
  HEALTHCHECK --interval=30s --timeout=3s --retries=1 CMD curl --silent --fail http://localhost:5100/hc || exit 1
  ```
  `curl` is installed in the ASP.NET base image (`dotnet-aspnet-base-dockerfile`); see [section 7.3](07-deployment-view.md#73-docker-image-build).
- In Docker Compose, RabbitMQ and PostgreSQL have a `healthcheck`; the services start once both are healthy ([section 7.1](07-deployment-view.md#startup-order)).

## 8.5 Resilience

- **Library**: [Polly](https://github.com/App-vNext/Polly) (`ResiliencePipeline` + `ExecuteAsync`) everywhere. Async work is always wrapped in an async pipeline; a synchronous policy around an async call would not see its exceptions.
- **Where applied**:

  | Where | Policy |
  |-------|--------|
  | RabbitMQ connection (publisher and handler) | 9 retries, constant 5 s |
  | Database initialization / migration at startup | 5–10 retries, constant 5–10 s |
  | SMTP send (Invoice, Notification) | 3 retries, constant 2 s, only on `SmtpException`; new `SmtpClient` per attempt; last exception is rethrown |
  | Outbox dispatcher | A failed cycle is retried after the next signal or after 5 s, indefinitely; the cycle stops at the first failing message |
  | WebApp → API calls | GET only: 3 retries, exponential backoff with jitter (base 200 ms), 10 s timeout per attempt, on `HttpRequestException`, timeout, 408 and 5xx; 30 s overall `HttpClient` timeout. POST/PUT are never retried. See [ADR-0016](../ADRs/0016-webapp-http-resilience.md). |

- **Message processing**: there is no automatic retry of a failed message; it is dead-lettered and can be replayed manually ([ADR-0011](../ADRs/0011-dead-letter-failed-messages.md)).
- **No circuit breaker** is used.
- **Logging**: Services log `Error connecting to RabbitMQ (attempt n of 9). Retrying in 5 sec.` and `Error connecting to DB. Retrying in …` during startup until dependencies are available.

## 8.6 Mapping

- **Approach**: Static `CreateFrom(<source>)` factory methods on the target type, everywhere (commands → entities, entities → events and DTOs, view models → commands, events → read models). There are no `Mappers` classes or `MapToX` extension methods.
- Each target type owns its own construction logic from a given source type, for example:

  | Where | Mapping |
  |-------|---------|
  | CustomerManagementAPI | `Customer.CreateFrom(RegisterCustomer)`, `CustomerRegistered.CreateFrom(Customer)`, `CustomerDTO.CreateFrom(Customer, includeLoyaltyLevel)` |
  | VehicleManagementAPI | `Vehicle.CreateFrom(RegisterVehicle)`, `VehicleRegistered.CreateFrom(Vehicle)` |
  | WorkshopManagementAPI | `MaintenanceJobPlanned.CreateFrom(PlanMaintenanceJob)`, `MaintenanceJobFinished.CreateFrom(FinishMaintenanceJob)`, `WorkshopPlanningDTO`/`MaintenanceJobDTO`/`VehicleDTO`/`CustomerDTO.CreateFrom(...)` |
  | WebApp | `RegisterCustomer.CreateFrom(CustomerManagementNewViewModel)`, `RegisterVehicle.CreateFrom(VehicleManagementNewViewModel)`: they also generate the message id (and the customer id), once per POST |

- No external mapping library is used; mapping code lives in the codebase and is covered by the regular test suite.

## 8.7 API Documentation

- **Library**: [Swashbuckle](https://github.com/domaindrivendev/Swashbuckle) — auto-generates Swagger/OpenAPI documentation and interactive test UI for all ASP.NET Core Web APIs.

## 8.8 HTTP Client Abstraction

- **Library**: [Refit](https://github.com/reactiveui/refit) — generates typed HTTP clients from interface definitions. Used by the WebApp to call backend APIs.
- Clients are registered in `RestClientRegistration` with `AddRefitGeneratedClient<T>()` (System.Text.Json serializer from `CreateRefitSettings()`, see [JSON serialization](#json-serialization)), a 30 s timeout and the `TransientRetryHandler`.
- A 404 becomes `null` through the explicit `NullIfNotFound()` extension; a ProblemDetails message is read with `GetProblemMessageAsync()` (`detail`, otherwise the validation errors, otherwise `title`).

## 8.9 Error Handling

- **APIs**: errors are returned as ProblemDetails ([ADR-0015](../ADRs/0015-problemdetails-as-api-error-contract.md)):

  | Situation | Status |
  |-----------|--------|
  | Invalid input (validation, `InvalidValueException`, route/body id mismatch) | 400 (`ValidationProblemDetails` where applicable) |
  | Unknown resource (`MaintenanceJobNotFoundException`) | 404 |
  | Business-rule violation, duplicate key, `ConcurrencyException` | 409 |
  | Anything else | 500 |

- **WebApp**: a 4xx response is shown to the user in the form; a 404 on a lookup gives a 404 page (`UseStatusCodePages()`) or a message; an unavailable API (network error, timeout, 5xx) gives the module's offline page; an unexpected exception gives the error page. See [section 6.6](06-runtime-view.md#66-the-webapp-calls-an-api-that-is-unavailable).
- **Workers**: see [Writing a message handler](#writing-a-message-handler).

## 8.10 Front-End

- Bootstrap, jQuery, jquery-validation and jquery-validation-unobtrusive as pnpm packages, with `pnpm-lock.yaml` committed.
- Vite builds two bundles into `wwwroot/dist`: `main` (Bootstrap + site code, every page) and `validation` (only on pages with a form). The scripts are ES modules.
- No CDN; the WebApp serves all assets itself.
- `pnpm audit` runs in the Docker build.
- See [ADR-0017](../ADRs/0017-front-end-libraries-via-pnpm-and-vite.md) and the [WebApp README](../../src/WebApp/README.md).

## 8.11 Time

- The TimeService publishes `DayHasPassed` at the first check (every minute) after local midnight, using an injected `TimeProvider` so the date logic is testable.
- `DayHasPassed` carries the date that just started (`Date`). The NotificationService uses it as "today"; for an event without a date it falls back to its own clock. The InvoiceService doesn't need it: it invoices all finished, uninvoiced jobs.
- A day missed while the TimeService is down is not caught up (see risk R3 in [chapter 11](11-risks-and-technical-debt.md)).
- **Clock**: every service that reads the clock gets a `TimeProvider` injected (registered as `TimeProvider.System` in `Program.cs`):

  | Where | Used for | Kind |
  |-------|----------|------|
  | TimeService | Date-boundary check | Local |
  | InvoiceService | Invoice date and invoice id | Local |
  | NotificationService | "Today" for a `DayHasPassed` without a date | Local |
  | AuditlogService | Audit file per day, timestamp per entry | Local |
  | WorkshopManagementAPI | Event store `Timestamp` (outbox order) | UTC |
  | WebApp | "Today" in the workshop planning, the year in the layout | Local |

- One deliberate exception: `OutboxMessage.CreateFrom` sets `CreatedAt` with `DateTime.UtcNow`. The column is diagnostic only; the publish order uses `Sequence`.
- **Culture**: date/time format strings (in code and Razor views) use `CultureInfo.InvariantCulture`, so output doesn't depend on the server's culture settings.

## 8.12 Testing

- Every service has a unit-test project (see [section 5.4](05-building-block-view.md#54-test-projects)). Framework: MSTest, with Moq for mocks.
- **Database unit tests** use EF Core with in-memory **SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`, test projects only), plus model tests per DbContext (lowercase names, `DateTime` column types).
- **No database integration tests**: nothing runs against a real PostgreSQL. The hand-written Dapper SQL (event store incl. the concurrency paths and the outbox, ref data, invoicing, notification) and the EF Core migrations are only exercised by the UI tests and manual verification against Docker Compose (see TD4 in [chapter 11](11-risks-and-technical-debt.md#112-technical-debt)).
- **Time** is tested with one hand-written `FakeTimeProvider`, shared through the `TestUtils` project.
- **HTTP** in the WebApp is tested with the real Refit clients over a fake `HttpMessageHandler` (`FakeApi`), which also checks route definitions and ProblemDetails parsing.
- **Messaging** is tested against a mocked `IChannel`; the `OutboxDispatcher` against a fake store and a mocked publisher. The behavior against a real broker (dead-lettering, topology recovery, publishing after an outage) needs Docker Compose.
- **UI tests** (`src/UITest`, Playwright) run against the complete system. They don't use fixed delays: `RegisterMaintenanceJobPage` reloads until the newly registered vehicle shows up in the dropdown, which is fed by the eventually consistent read model (every 500 ms, at most 30 s: `TestConstants.PollInterval` / `EventProcessingTimeout`). `DatabaseCleaner` also clears the `OutboxMessage` tables.
- **Test runs**: the UI tests are in test category `UI`. The default command `dotnet test pitstop.sln --filter "TestCategory!=UI"` runs only the unit tests (wrapped in `src/scripts/RunUnitTests.sh`/`.ps1`); the UI tests are an explicit opt-in: `dotnet test` in the `src/UITest` folder (only that project, no filter needed) or `--filter "TestCategory=UI"` on the solution. They are never part of a plain unit-test run, because `DatabaseCleaner` truncates all tables in all Pitstop databases, which wipes the demo data (see the [README](../../README.md#running-the-tests)).
- The NuGet vulnerability scan (`dotnet list package --vulnerable --include-transitive`), the deprecation check (`dotnet list package --deprecated`) and `pnpm audit` are part of verifying a change. The build has no warnings.

## 8.13 Security

This is a demo application and does **not** implement:
- Authentication or authorization
- HTTPS/TLS between services
- Secret management: credentials are demo values in plain-text configuration files and all services connect to PostgreSQL as the superuser `postgres` (see [Demo credentials](#demo-credentials)).

What **is** in place:
- CSRF protection: the WebApp validates the antiforgery token on every POST.
- Output encoding: customer and job data in the invoice HTML is HTML-encoded.
- No personal data in the central log server (Seq).
- Front-end and NuGet dependencies are scanned for known vulnerabilities.

In a production environment, authentication, TLS and secret management would be essential additions.

### Demo credentials

To keep the sample easy to run, all credentials are committed in plain text. **Do not reuse them outside a local demo environment.** Every file with a credential carries a warning comment. They live in:

- `src/*/appsettings.Development.json` and `src/*/appsettings.Production.json` — the RabbitMQ user, the PostgreSQL connection strings and the SMTP user
- `src/docker-compose.yml` — the PostgreSQL `postgres` password
- `src/rabbitmq/rabbitmq.conf` — the RabbitMQ default user
- `src/k8s/postgres*.yaml` and `src/k8s/rabbitmq.yaml` — the same PostgreSQL and RabbitMQ credentials for Kubernetes
- `src/UITest/TestConstants.cs` — the PostgreSQL credentials the UI tests use to clean the databases

A real deployment would instead:

- keep secrets out of source control: pass them as environment variables (for example from a `.env` file that is not committed) and use Kubernetes Secrets (or a vault) instead of plain values in the manifests
- give every service its own PostgreSQL role with access to its own database only, instead of sharing the superuser `postgres`
- use `dotnet user-secrets` for local development

## 8.14 Code Conventions

- **Namespaces** follow the project folder: `Pitstop.<ProjectFolder>.*`, test projects included (for example `Pitstop.WorkshopManagementAPI.Domain`, `Pitstop.WebApp.UnitTests`). EF Core migrations and model snapshots live in each API's `Migrations` folder, in namespace `Pitstop.<API>.Migrations`.
- File names match the type they contain.
- Private fields are `private readonly _name` wherever they are not reassigned.
- **Required settings** are bound to an options class per config-section (`<Name>Options` in the `Configuration` folder of the service, for example `EmailOptions`, `AuditlogOptions`, `ApiServiceLocationsOptions`). They are registered with `AddOptions<T>().BindConfiguration(...).ValidateDataAnnotations().ValidateOnStart()` and validated with data annotations (`[Required]`, `[Range]`, `[RegularExpression]`), so a missing or invalid setting stops the service at startup with the name of the setting in the error. The worker services reference `Microsoft.Extensions.Options.DataAnnotations` for this; ASP.NET Core includes it. Unit tests check the validation with an empty configuration and with the shipped `appsettings.<Environment>.json` files.
- **Feature flags** are plain configuration: a settings class bound to the `Features` section (for example `Features:LoyaltyLevel` in the CustomerManagementAPI, see [ADR-0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md)). No feature-flag library is used.

---
[← Back to arc42 index](arc42.md)
