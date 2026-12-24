# Pitstop - Architecture Documentation (Arc42)

**About this document:** This is the architecture documentation for Pitstop, a fictitious Garage Management System. It follows the [Arc42](https://arc42.org/) template for architecture documentation.

---

## Table of Contents

1. [Introduction and Goals](01-introduction-and-goals.md)
2. [Architecture Constraints](02-architecture-constraints.md)
3. [System Scope and Context](03-system-scope-and-context.md)
4. [Solution Strategy](04-solution-strategy.md)
5. [Building Block View](05-building-block-view.md)
6. [Runtime View](06-runtime-view.md)
7. [Deployment View](07-deployment-view.md)
8. [Cross-cutting Concepts](08-cross-cutting-concepts.md)
9. [Architecture Decisions](09-architecture-decisions.md)
10. [Quality Requirements](10-quality-requirements.md)
11. [Risks and Technical Debt](11-risks-and-technical-debt.md)
12. [Glossary](12-glossary.md)

## Related Documents

- [Architecture Decision Records](../ADRs/) — the reasoning behind the decisions summarized in [chapter 9](09-architecture-decisions.md).
- [Infrastructure.Messaging README](../../src/Infrastructure.Messaging/README.md) — dead-lettering, transactional outbox and release notes of the messaging library.
- [Infrastructure.Messaging DEVELOPMENT](../../src/Infrastructure.Messaging/DEVELOPMENT.md) — local package mode for testing a library change in the solution.
- [WebApp README](../../src/WebApp/README.md) — front-end build with pnpm and Vite.

> **Diagrams:** the PNG files in `img/` are rendered from the PlantUML sources in `diagrams/`. After changing a `.puml` file, re-render its PNG (for example with the PlantUML VS Code extension or `plantuml -tpng`).
