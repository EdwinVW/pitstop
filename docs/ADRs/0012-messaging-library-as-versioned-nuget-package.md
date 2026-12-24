# ADR-0012: Consume Infrastructure.Messaging as a Versioned NuGet Package

## Status
Accepted

## Date
2026-12-22

## Context
The source of the `Infrastructure.Messaging` library ([ADR-0009](0009-infrastructure-messaging-abstraction.md)) lives in this repository, but the services consume it as the NuGet package `Pitstop.Infrastructure.Messaging` (version pinned in `src/Directory.Packages.props`).

A change to the library source is therefore **not used** by any service until it is released under a new version. A change that keeps the version number of an already published package is never picked up at all, because the restore takes the published package (or the cached one).

The Dockerfiles copy only the folder of the service they build, so a `ProjectReference` would require a build context at the repository root.

## Decision
The services keep consuming the library as a **`PackageReference`**. Every change to the library:

1. bumps `<Version>` in `Infrastructure.Messaging.csproj` (semantic versioning; breaking changes bump the major version),
2. is tested against the solution through a **local package feed** (`SwitchPackageSource local`),
3. is published to nuget.org, after which the solution switches back (`SwitchPackageSource online`) before committing.

The `SwitchPackageSource.sh` / `.ps1` script in `src/Infrastructure.Messaging` makes the local mode repeatable: it packs the library as `<Version>-local.<timestamp>`, generates `nuget.config`, points `Directory.Packages.props` at the local version and adds the feed to the .NET SDK base Docker image. See the [library developer documentation](../../src/Infrastructure.Messaging/DEVELOPMENT.md).

## Rationale
- The library stays an independently versioned artifact, which is also what external users of the package see.
- The Docker build setup (one build context per service) stays as it is.
- A unique prerelease version per local pack never collides with the published package or an earlier local pack in the NuGet cache.

## Consequences

### Positive
- Version numbers in `Directory.Packages.props` always say exactly which library code a service runs.
- Library changes can be tested end-to-end (including Docker images) before publishing.

### Negative
- Every library fix needs a release step (bump, pack, publish).
- In local mode `Directory.Packages.props`, `dotnet-sdk-base-dockerfile` and a generated `nuget.config` are modified. They must be switched back to `online` before committing.
- Until a new version is published, a normal restore (IDE, CI, Docker) fails; only local mode works (see risk R8 in [chapter 11](../arc42/11-risks-and-technical-debt.md)).

## Alternatives Considered
- **`ProjectReference` within the solution.** Changes are used immediately and tested together, and the NuGet package would only be a publication artifact. Requires changing all Dockerfiles to use the repository root as build context. Rejected to keep the per-service Docker build.
