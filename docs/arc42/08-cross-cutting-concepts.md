# 8. Cross-cutting Concepts

## 8.1 Messaging and Event-Driven Communication

All inter-service communication is asynchronous and event-driven via RabbitMQ:

- **Publishing**: Events are published with `IMessagePublisher.PublishMessageAsync(messageType, message, routingKey)`. The publisher is a singleton with one connection; concurrent publishes are serialized. The APIs never call it during a request: they store the event in a transactional outbox, and the `OutboxDispatcher` publishes it (see [Transactional outbox](#transactional-outbox)). The TimeService has no database and publishes directly.
- **Consuming**: Background services implement `IMessageHandlerCallback.HandleMessageAsync(messageType, message)` and register with `IMessageHandler.StartAsync(callback)`. The callback returns `true` when the message was processed and `false` when it failed.
- **Exchange type**: Fanout — every subscribed queue receives every message.
- **Settlement**: Manual acknowledgement. `true` → ack. `false`, an exception or a missing `MessageType` header → nack without requeue, so the message moves to the dead-letter queue `<queue>.dlq`. See [ADR-0011](../ADRs/0011-dead-letter-failed-messages.md) and [section 6.5](06-runtime-view.md#65-a-message-cant-be-processed-dead-lettering).
- **Flow control**: `BasicQos` with `PrefetchCount` (default 10). A consumer still processes one message at a time, so the order within a queue is kept.
- **Connection retry**: Connecting to RabbitMQ is retried 9 times with a constant 5 s delay (Polly v8), for both publisher and handler. After a successful connect, RabbitMQ.Client's automatic recovery handles connection loss.
- **Delivery guarantee**: At-least-once, end to end. The outbox publishes every stored event at least once ([ADR-0014](../ADRs/0014-transactional-outbox.md)), and consumers are idempotent ([ADR-0013](../ADRs/0013-idempotent-consumers-and-at-least-once-delivery.md)).
- **Abstraction**: The `Infrastructure.Messaging` library decouples services from the concrete broker ([ADR-0009](../ADRs/0009-infrastructure-messaging-abstraction.md)) and is consumed as a versioned NuGet package ([ADR-0012](../ADRs/0012-messaging-library-as-versioned-nuget-package.md)).

### Transactional outbox

An API stores an outgoing event in its own database, in the same transaction as the data, and publishes it afterwards from the background. See [ADR-0014](../ADRs/0014-transactional-outbox.md) and the [library README](../../src/Infrastructure.Messaging/README.md#transactional-outbox).

| API | Outbox | After publishing |
|-----|--------|------------------|
| CustomerManagementAPI, VehicleManagementAPI | `OutboxMessage` table (EF Core): `Sequence` (identity, publish order), `MessageId`, `MessageType`, `Data` (the JSON as published, `nvarchar(max)`), `CreatedAt`. Added in the same `SaveChangesAsync` as the entity. | Row is deleted (`EfOutboxStore`), so the table only holds pending messages. |
| WorkshopManagementAPI | The event store: `WorkshopPlanningEvent.Published` (`bit`), written as `0` with the events. A filtered index on `Published = 0` keeps the lookup cheap. | `Published = 1` (`SqlServerWorkshopPlanningOutboxStore`). |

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

Each service has its own logical database on the shared SQL Server instance:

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

Every service creates or migrates its database **once, asynchronously, before** it handles requests or messages (in `Program.cs`, with a Polly v8 retry pipeline). Never in a constructor or per request. If the database stays unreachable after the retries, the service fails to start, which is visible in the logs.

The Dapper-based databases (event store, Invoicing, Notification) are created with idempotent DDL. An existing database is brought up to the current schema with idempotent `ALTER` statements that check the current column type first (for example `nvarchar(max)` for free text, the invoice `Sent` column, the event store `Published` column).

### Event Store

- Each event is stored with its aggregate id, version, timestamp (UTC), message type and JSON data (`nvarchar(max)`), plus the `Published` flag of the outbox.
- When an aggregate is replayed, the message type is resolved to its event class through the explicit `EventTypes` registry, not by type name. An unknown message type gives an exception that names it. Renaming or moving an event class therefore doesn't break stored events, and mapping an old message type to a new class (upcasting) is one entry in the registry.

### Data Types

- Free text (names, addresses, descriptions, email addresses, event data, invoice specification) uses `nvarchar`, so non-Latin characters and emoji are stored correctly.
- Ids and license numbers use `varchar`.
- Money uses `decimal(18,2)`.

### Connection strings

Connection strings are changed with `SqlConnectionStringBuilder` (for example to connect to `master` when creating a database), never with string replacement.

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
- Database checks: CustomerManagementAPI and VehicleManagementAPI use `AddDbContextCheck<T>()`; WorkshopManagementAPI checks both its databases with `AddSqlServer(...)`.
- The background services (workers) have no health endpoint.
- Docker `HEALTHCHECK` statements call the `/hc` endpoint every 30 seconds:
  ```
  HEALTHCHECK --interval=30s --timeout=3s --retries=1 CMD curl --silent --fail http://localhost:5100/hc || exit 1
  ```
  `curl` is installed in the ASP.NET base image (`dotnet-aspnet-base-dockerfile`); see [section 7.3](07-deployment-view.md#73-docker-image-build).
- In Docker Compose, RabbitMQ and SQL Server have a `healthcheck`; the services start once both are healthy ([section 7.1](07-deployment-view.md#startup-order)).

## 8.5 Resilience

- **Library**: [Polly](https://github.com/App-vNext/Polly) v8 (`ResiliencePipeline` + `ExecuteAsync`) everywhere. Async work is always wrapped in an async pipeline; a synchronous policy around an async call would not see its exceptions.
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

- Bootstrap 5, jQuery 3.7, jquery-validation and jquery-validation-unobtrusive as pnpm packages, with `pnpm-lock.yaml` committed.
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
- **Database tests** use EF Core with in-memory **SQLite** (`Microsoft.EntityFrameworkCore.Sqlite`, test projects only). Logic that depends on SQL Server specifics (DDL, upgrade statements, transactions, SQL error codes) is not covered and must be verified against a real database with Docker Compose.
- **Time** is tested with one hand-written `FakeTimeProvider`, shared through the `TestUtils` project.
- **HTTP** in the WebApp is tested with the real Refit clients over a fake `HttpMessageHandler` (`FakeApi`), which also checks route definitions and ProblemDetails parsing.
- **Messaging** is tested against a mocked `IChannel`; the `OutboxDispatcher` against a fake store and a mocked publisher. The behavior against a real broker (dead-lettering, topology recovery, publishing after an outage) needs Docker Compose.
- **UI tests** (`src/UITest`, Playwright) run against the complete system. They don't use fixed delays: `RegisterMaintenanceJobPage` reloads until the newly registered vehicle shows up in the dropdown, which is fed by the eventually consistent read model (every 500 ms, at most 30 s: `TestConstants.PollInterval` / `EventProcessingTimeout`). `DatabaseCleaner` (and `src/scripts/ClearDatabases.sql`) also clear the `OutboxMessage` tables.
- The NuGet vulnerability scan (`dotnet list package --vulnerable --include-transitive`), the deprecation check (`dotnet list package --deprecated`) and `pnpm audit` are part of verifying a change. The build has no warnings.

## 8.13 Security

This is a demo application and does **not** implement:
- Authentication or authorization
- HTTPS/TLS between services
- Secret management: credentials are demo values in plain-text configuration files and all services connect to SQL Server as `sa`. Every file with a credential (the `appsettings` files with a password, `docker-compose.yml`, `rabbitmq.conf`, the SQL Server and RabbitMQ k8s manifests, `UITest/TestConstants.cs`) carries a warning comment, and the root README has a "Credentials (demo only)" section.

What **is** in place:
- CSRF protection: the WebApp validates the antiforgery token on every POST.
- Output encoding: customer and job data in the invoice HTML is HTML-encoded.
- No personal data in the central log server (Seq).
- Front-end and NuGet dependencies are scanned for known vulnerabilities.

In a production environment, authentication, TLS and secret management would be essential additions.

## 8.14 Code Conventions

- **Namespaces** follow the project folder: `Pitstop.<ProjectFolder>.*`, test projects included (for example `Pitstop.WorkshopManagementAPI.Domain`, `Pitstop.WebApp.UnitTests`). EF Core migrations and model snapshots live in each API's `Migrations` folder, in namespace `Pitstop.<API>.Migrations`.
- File names match the type they contain.
- Private fields are `private readonly _name` wherever they are not reassigned.
- **Feature flags** are plain configuration: a settings class bound to the `Features` section (for example `Features:LoyaltyLevel` in the CustomerManagementAPI, see [ADR-0018](../ADRs/0018-customermanagementapi-v2-as-feature-flag.md)). No feature-flag library is used.

---
[← Back to arc42 index](arc42.md)
