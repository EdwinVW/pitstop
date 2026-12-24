# ADR-0017: Front-End Libraries via pnpm and Vite

## Status
Accepted

## Date
2026-12-22

## Context
The WebApp needs Bootstrap, jQuery and jquery-validation (with the unobtrusive adapter for ASP.NET Core validation). The common ASP.NET Core template approach, a CDN with a local fallback copy in `wwwroot/lib`, has drawbacks:

- The CDN references and the fallback copy are two sets of versions that can drift apart; the layout breaks when the CDN is unavailable and the fallback is a different major version.
- Demos without internet access depend on the fallback.
- A copied library folder easily contains far more than needed (docs, tests, build scripts), and there is no lock file or vulnerability scan.
- Older versions are end-of-life or have known XSS vulnerabilities (Bootstrap 3; jQuery before 3.5: CVE-2015-9251, CVE-2019-11358, CVE-2020-11022/11023).

## Decision
- All front-end libraries are **pnpm** dependencies with a committed `pnpm-lock.yaml`: Bootstrap 5.3 (+ Popper), jQuery 3.7, jquery-validation and jquery-validation-unobtrusive. A `pnpm-workspace.yaml` override makes the whole dependency tree use one jQuery version.
- **Vite** bundles them into two bundles: `main` (Bootstrap + site code, on every page) and `validation` (only on pages with a form).
- No CDN references; `wwwroot/lib` is removed. All views use Bootstrap 5 markup.
- The WebApp Dockerfile runs `pnpm install --frozen-lockfile`, `pnpm audit --audit-level high` and `pnpm run build`.

See the [WebApp README](../../src/WebApp/README.md) for commands and bundle contents.

## Rationale
- One source of truth for library versions, with a lock file and an automated vulnerability scan.
- No runtime dependency on an external CDN, which also helps offline demos.
- Bootstrap 3 is end-of-life; staying on it would only postpone the migration.

## Consequences

### Positive
- Reproducible front-end builds; the Docker build fails on high or critical vulnerabilities.
- The WebApp works without internet access.

### Negative
- Node.js and pnpm are needed to build the WebApp (locally and in the Docker build stage).
- The UI tests (`src/UITest`) depend on ids and markup in the views; run them after every view change.

## Alternatives Considered
- **CDN with a local fallback** (Bootstrap 3.4.1 with XSS fixes, jQuery 3.x). Least tooling, but an end-of-life Bootstrap, the CDN/fallback version split and no lock file or scan. Rejected.
