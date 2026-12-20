# RY BNPL architecture

RY is a single-brand platform for consumers and corporate customers in Iran. Four browser applications share one ASP.NET Core deployment and one PostgreSQL database. Task 001 exposes operational APIs, not financial services. The [module catalog](module-catalog.md) distinguishes foundations from reserved boundaries; the [roadmap](../tasks/roadmap.md) describes delivery order.

## Runtime boundaries

```mermaid
flowchart LR
  C[Customer: mobile-first shell] --> API
  M[Merchant: business portal] --> API
  G[Gateway: isolated checkout] --> API
  B[Backoffice: operations] --> API
  API[RY.Api: system and health endpoints] --> PG[(PostgreSQL)]
  D[Development migration process] --> PG
```

Each React application builds and routes independently. Shared packages supply design tokens, accessible components, localization and the API client; apps never import one another. Keep remote data in TanStack Query, navigation in the URL and local interactions in React. Reserve Zustand for genuinely shared client state. A portal is not a security boundary: future access decisions must check the authenticated principal's relationship to each resource on the server.

Docker Compose runs the four web apps, API and persistent database locally. Browser clients need a browser-resolvable API origin, not a Compose service name. Only the server and migration process need database credentials. Redis is optional, not a readiness dependency. A failed PostgreSQL check should produce `503` from `/health/ready` while `/health/live` still reports a functioning process. Use `/api/v1/system/info` and `/api/v1/system/version` for safe metadata. Keep `/swagger` and detailed `/api/v1/system/modules` diagnostics behind development controls.

For deployment, serve the apps over HTTPS, restrict origins, inject secrets at runtime and apply reviewed migrations separately. Correlate requests, errors and database activity by trace ID, not request payloads. See [local development](../development/local-development.md) and [security](../adr/ADR-010-security.md).

## Backend dependencies

Arrows show permitted source dependencies, not runtime calls. The host wires adapters to interfaces; it must not perform business transactions.

```mermaid
flowchart TD
  Host[RY.Api composition root] --> Registration[Module registration]
  Registration --> Infra[Infrastructure adapters]
  Registration --> Presentation[Presentation]
  Presentation --> Application[Application slices and ports]
  Infra --> Application
  Infra --> Domain
  Application --> Domain
  Application --> Contracts[Published contracts]
  Domain --> Kernel[Minimal Shared Kernel]
```

Identity and Customers each use one assembly under `backend/src/Modules`. Keep implementation types internal. Only composition and published contracts should be public. The host may call registration; another module may use only contracts. Internal visibility cannot prevent incorrect references *within* an assembly, so architecture tests must check layer dependencies too.

Group a use case's request, validation, handler and response in an application feature. Endpoints translate HTTP; handlers coordinate domain behavior through ports. Infrastructure implements ports and owns EF mappings. Never return EF entities. Domain code must not know about HTTP, ASP.NET Core, EF, infrastructure or other modules. Avoid cycles and generic persistence wrappers.

Admit a primitive to the kernel only when its semantics are stable across contexts, an immediate use justifies sharing, and invariant tests cover it. Document the consumers and review the dependency cost. Keep policies, integrations, persistence, HTTP models and miscellaneous helpers out. [Money](financial-foundations.md) is shared; deciding whether a purchase amount is valid is not.

## Communication and recovery

Illustrative future flow, not an implemented checkout:

```mermaid
sequenceDiagram
  participant O as Orders
  participant C as Credit contract
  participant D as Credit storage
  participant R as Reporting
  O->>C: Query availability
  C-->>O: Snapshot only
  O->>C: Reserve amount with operation ID
  C->>D: Atomically check limit, reserve and record outbox event
  D-->>C: Commit
  C-->>O: Reservation ID
  D-->>R: Relay delivers versioned integration event
  R->>R: Deduplicate and update projection atomically
```

Use injected in-process interfaces for queries and explicit commands. A query grants no rights over later state. Keep domain events inside the owner. An in-memory notification can be lost on process failure; never rely on it for durable effects.

When reliable integration is needed, persist the event with the originating change. A relay retries with bounded backoff; retain failed records for investigation and controlled replay. Include event ID, schema version, source, UTC occurrence, aggregate sequence and causation/correlation IDs. Make additive changes compatible; version breaking contracts. Consumers store an inbox key and apply effects in one transaction. Handle duplicates and sequence gaps, and expose projection freshness. Reporting rebuilds its own projections from published events or owner-provided snapshots, never cross-schema joins. No broker, inbox or outbox is required by task 001.

## Persistence conventions

- One EF Core context, migration chain and history per implemented schema. Use opaque IDs for external references, never cross-module navigation properties, foreign keys or direct SQL. Schema names organize ownership; they do not enforce database privileges by themselves. Use least-privilege runtime roles and separate migration permissions in deployment.
- For business tables use lower `snake_case`, plural tables, singular columns, `id` primary keys and `<entity>_id` references. Prefer UUIDs for public identifiers. Name constraints `pk_<table>`, `fk_<table>_<parent>_<column>`, `uq_<table>_<columns>` and indexes `ix_<table>_<columns>`. Index lookup paths and enforce business uniqueness in the database.
- Store `created_at` and, for mutable records, `updated_at` as UTC `timestamptz`; use `date` for business dates. Use `bigint` for signed `amount_rial`. Guard mutable aggregates with an explicit version checked on update. Keep one local transaction per atomic change. No global soft delete; posted financial records are immutable.
- Name migrations by intent, e.g. `AddCustomerProfile`, with the EF timestamp prefix. Review generated SQL for destructive changes. From the repository root, restore tools with `dotnet tool restore`, set `ASPNETCORE_ENVIRONMENT=Development` and supply `ConnectionStrings__Postgres` securely. For Identity use `dotnet ef migrations add AddIdentityIndex -p backend/src/Modules/Identity/RY.Identity -s backend/src/Host/RY.Api -c IdentityDbContext -o Infrastructure/Migrations` after a model change. Substitute Customers for Identity throughout for its context.
- Apply pending development changes with `./scripts/migrate.sh`. Repeat against the same database to check history handling. Do not run automatic production migrations or delete volumes to fix drift.
