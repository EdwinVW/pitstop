# ADR-0016: WebApp HTTP Resilience — Retry Only Safe Requests

## Status
Accepted

## Date
2026-12-22

## Context
The WebApp calls the three APIs with Refit clients. Retrying a failed call hides short outages, but a careless retry policy does harm:

- Retrying a **POST** (`RegisterCustomer`, `PlanMaintenanceJob`, `FinishMaintenanceJob`) after the API stored the data but failed afterwards creates a **duplicate** customer or job.
- If the new id (`Guid.NewGuid()`) is generated *inside* the retried code, every attempt has a different id, so the API can't even recognize the duplicate.
- Retrying a non-transient error (400, 404, a bug in the WebApp) only delays it. Showing the "module is offline" page afterwards hides the real reason from the user.

## Decision
- **Retries live at the HTTP level**, in a `TransientRetryHandler` (`DelegatingHandler`, Polly `ResiliencePipeline`) on every Refit client:
  - only **GET** requests are retried; POST and PUT are sent exactly once;
  - only transient failures are retried: `HttpRequestException`, a per-attempt timeout (10 s), 408 and 5xx;
  - 3 retries with exponential backoff and jitter; an overall `HttpClient` timeout of 30 s.
- **Controllers don't retry.** `OfflineFallback` decides only *what to show*: the offline page when an API is really unavailable (network error, timeout, 5xx), the error page for anything else.
- **Ids are created once, before the call.** The id of a new maintenance job is generated when the form is shown and posted with the form, so submitting the same form twice is rejected by the domain (409, `MaintenanceJobIdMustBeUnique`).
- **4xx responses are shown to the user** in the form, using the ProblemDetails `detail`, validation errors or `title` ([ADR-0015](0015-problemdetails-as-api-error-contract.md)).
- A 404 on a lookup becomes `null` through an explicit `NullIfNotFound()` extension, followed by a `NotFound()` page or a message.

## Rationale
- Retrying a non-idempotent request is only safe when the server deduplicates it. Restricting retries to GET removes the duplicate risk without relying on that.
- Putting retries in one `DelegatingHandler` makes the policy identical for every call and testable in isolation.
- Polly is already a dependency; no new library is needed.

## Consequences

### Positive
- The WebApp never creates duplicates by retrying.
- Users see the real reason for a rejected request instead of a misleading "offline" page.
- Bugs show the error page, so they are not hidden behind the offline page.

### Negative
- A POST that fails on a transient error is not retried; the user has to submit again.
- There is **no circuit breaker**: every GET to a dead API still costs up to 4 attempts before the offline page appears.

## Alternatives Considered
- **`Microsoft.Extensions.Http.Resilience` (`AddStandardResilienceHandler`).** Standard pattern including timeout and circuit breaker, but a new dependency, and its defaults would still need to be restricted to GET. Rejected in favor of the existing Polly dependency.
- **Make all POSTs idempotent with an idempotency key** and keep retrying them. More general, but needs server-side support in every API. Rejected for the sample's scope.
