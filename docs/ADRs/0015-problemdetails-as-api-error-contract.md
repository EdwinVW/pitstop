# ADR-0015: ProblemDetails as the API Error Contract

## Status
Accepted

## Date
2026-12-22

## Context
The three APIs need one way to tell their client what went wrong, and whether it was the client's fault:

- The WorkshopManagementAPI has domain exceptions (`InvalidValueException`, `MaintenanceJobNotFoundException`, `BusinessRuleViolationException`, `ConcurrencyException`). Unhandled, they all become a **500 Internal Server Error**.
- Handling them in every action leads to duplicated try/catch blocks that are easy to get wrong.
- The Customer/Vehicle APIs must report invalid input and duplicate keys as client errors, not as a 500.
- A custom error body per API (for example `{ "ErrorMessage": … }`) forces the client to know each format.

The WebApp is the only client of the APIs.

## Decision
All APIs return errors as **RFC 9457 ProblemDetails** (`application/problem+json`):

- `AddProblemDetails()` + `UseExceptionHandler()` in every API, also in Development (no developer exception page).
- **WorkshopManagementAPI** has a `DomainExceptionHandler` (`IExceptionHandler`) with one mapping:

  | Exception | Status |
  |---|---|
  | `InvalidValueException` | 400 Bad Request |
  | `MaintenanceJobNotFoundException` | 404 Not Found |
  | `BusinessRuleViolationException` | 409 Conflict |
  | `ConcurrencyException` | 409 Conflict |

- **Customer/Vehicle APIs** validate input explicitly and return a `ValidationProblemDetails` (400) with all errors. A duplicate key returns 409; any other error falls through to the default 500 ProblemDetails.
- The WebApp reads the message from `detail` (or the validation errors, or `title`).
- `[ApiController]` is **not** used, because it would change model-binding behavior of the existing controllers. Controllers build `ValidationProblemDetails` themselves, which keeps them unit-testable without the MVC pipeline.

## Rationale
- One standard, documented error format for every API and every client.
- Central mapping removes duplicated try/catch code and makes the status codes testable in one place.
- The APIs share no code project and only the WorkshopManagementAPI has domain exceptions, so one handler per API is enough.

## Consequences

### Positive
- Clients can rely on the HTTP status code: 4xx means "your request", 5xx means "our problem". The WebApp uses this to decide between showing the message and showing the offline page ([ADR-0016](0016-webapp-http-resilience.md)).
- Error responses are machine-readable and contain a human-readable `detail`.

### Negative
- Duplicate detection in the Customer/Vehicle APIs checks for an existing key after a failed insert, which costs an extra query in the error path.

## Alternatives Considered
- **Keep per-action try/catch blocks** and fix the status codes there. Rejected: duplicated and easy to get wrong again.
- **Map the database's unique-violation error code to 409** (PostgreSQL `23505`). Rejected for the APIs because it ties the controllers to one database provider and doesn't work with SQLite in the unit tests.
