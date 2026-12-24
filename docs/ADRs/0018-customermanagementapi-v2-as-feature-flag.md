# ADR-0018: CustomerManagementAPI v2 as a Feature Flag

## Status
Accepted

## Date
2026-12-24

## Context
The Kubernetes service-mesh demos ([ADR-0010](0010-kubernetes-with-service-mesh.md)) need two visibly different versions of one service, for canary releases and traffic mirroring. CustomerManagementAPI "v2" adds a loyalty level (1–3, based on the customer's city) to the customer responses; the WebApp shows it on the customer details page when the property is present.

That v2 functionality was kept as commented-out code in the CustomerManagementAPI. Producing v2 meant uncommenting it, building and pushing a separate `pitstop/customermanagementapi:2.0` image, and commenting it out again. The code was therefore never compiled or tested, and the two images could drift apart unnoticed.

## Decision
- The loyalty level is regular, tested code behind the configuration flag **`Features:LoyaltyLevel`** (`FeatureSettings`, default `false` in `appsettings.json`).
- Flag on: customer responses include `LoyaltyLevel` (`Customer.CalculateLoyaltyLevel()`: Amsterdam 3, Den Haag 2, otherwise 1). Flag off: the property is left out of the JSON, so the v1 response is unchanged.
- There is one image, `pitstop/customermanagementapi:1.0`. The k8s v2 manifests (`customermanagementapi-v2*.yaml`) run that image with the environment variable `Features__LoyaltyLevel=true`. They keep the `version: "2.0"` labels, which the mesh routing (canary, mirroring) selects on.
- No feature-flag library: a settings class bound with `IOptions<T>` is enough for one switch.

## Rationale
- Code that only exists in comments is not built, not tested and rots. Behind a flag, both behaviors are covered by unit tests.
- One image means v1 and v2 can't drift apart, and the build and push scripts have one artifact per service.
- For the mesh demos, "v2" only has to behave differently and carry a different `version` label; whether that difference comes from a different image or a different configuration doesn't matter to the audience.

## Consequences

### Positive
- The v2 behavior is compiled and tested with every build.
- No separate 2.0 image to build, push and keep in sync.
- The flag also works outside Kubernetes (for example `Features__LoyaltyLevel=true` in Docker Compose or the Development settings).

### Negative
- A demo of a "real" image rollout (pulling a new image tag) is no longer shown; v1 and v2 differ only in configuration.
- The `version: "2.0"` label no longer corresponds to an image tag, which can confuse someone reading the manifests. The manifests carry a comment that explains this.

## Alternatives Considered
- **Keep the commented-out code and the separate 2.0 image.** No change, but untested code and a manual, error-prone build step. Rejected.
- **A separate v2 branch or build configuration (`#if`).** Keeps a real second image, but doubles the build and test matrix for one property. Rejected.
- **Remove the loyalty level and the v2 manifests.** Simplest, but breaks the canary and mirroring demos. Rejected.
- **A feature-flag library (for example Microsoft.FeatureManagement).** Adds targeting and filters that this one switch doesn't need. Rejected.
