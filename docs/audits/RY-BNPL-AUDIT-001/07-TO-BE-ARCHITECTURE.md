# 07 — TO-BE Architecture

## Architecture decision

Preserve the existing Modular Monolith and domain-driven boundaries. It matches the single Iranian operator, permits local atomic transactions across published module contracts, keeps financial operations auditable, and avoids premature service/network failure modes. No evidence currently justifies microservices. Extract a deployable service only after measured scaling/isolation requirements, clear ownership, durable integration contracts and migration/reconciliation plans are approved.

## Target system context

```mermaid
flowchart LR
  Customer[Individual customer] --> Apps[Customer, Merchant, Checkout, Backoffice and future workspaces]
  Merchant[Merchant and cashier] --> Apps
  Org[Organization and employee] --> Apps
  Partner[Funding partner] --> Apps
  Ops[Operations, finance, risk, support] --> Apps
  Apps --> Edge[Trusted TLS edge / exact origins]
  Edge --> API[RY API: modular monolith]
  API --> PG[(PostgreSQL module-owned schemas)]
  API --> Providers[Provider adapters]
  Providers --> PSP[PSP / bank]
  Providers --> Identity[Identity / bureau / KYB]
  Providers --> SMS[SMS / notifications]
  Providers --> HR[HR / payroll / commerce / accounting]
  API --> Obs[Logs, metrics, traces, alerts]
```

## Container architecture

```mermaid
flowchart TB
  subgraph Browser
    C[Customer]
    M[Merchant]
    G[Checkout]
    B[Backoffice workspaces]
    X[Organization / partner / developer / BI workspaces]
  end
  C --> WAF[Trusted TLS proxy / WAF / exact origin controls]
  M --> WAF
  G --> WAF
  B --> WAF
  X --> WAF
  WAF --> Host[ASP.NET Core host + API versioned endpoints]
  Host --> Modules[Modules: Identity, Customers, Merchants, Organizations, Products, Risk, Credit, Orders, Payments, Lending, Ledger, Settlement, Treasury, Reconciliation, Collections, Notifications, Audit]
  Modules --> DB[(PostgreSQL; owned schemas, constraints, backups)]
  Modules --> Ext[Isolated provider adapters]
  Host --> Telemetry[OpenTelemetry / Serilog / protected diagnostics]
  Worker[Hosted background workers] --> Modules
```

## Component and domain rules

Presentation translates HTTP to application use cases; application depends on domain and ports; infrastructure implements ports. The host composes modules. Cross-module dependencies use published contracts only; no shared EF entities or cross-schema SQL. Ledger alone owns journals, balances, holds and financial reports. Orders coordinates purchase lifecycle but does not own provider secrets. Payments owns attempts/evidence and must cryptographically authenticate provider callbacks. External I/O remains outside local financial transaction scope; durable intent/evidence, idempotent application and recovery are explicit. In-memory dispatch cannot guarantee delivery.

The proposed topology is illustrated in `08-DOMAIN-MAP.md` and `21-DEPENDENCY-MAP.md`.

## Financial core

Use integer checked IRR values, immutable balanced journal lines, stable business/event/idempotency identifiers, owner-specific locks and database constraints. A local transaction must coordinate intended module writes in documented sequence, audit writes included, and report success only after outer commit. For remote providers, use persisted state machines and callback/inquiry/reconciliation recovery rather than pretending a remote effect is part of the PostgreSQL transaction. Define maker-checker on high-risk operations and non-repudiable operator trace.

## External provider boundaries

Define adapter contracts and per-provider credential ownership, request signing, callback verification, timeout/unknown states, bounded retries, circuit/rate limits, idempotency semantics, reconciliation feed, data minimization, retention, sandbox and certification. Keep no secret in Vite, logs, images, command lines or browser artifacts. Do not launch an integration before provider/legal/operational obligations are approved.

## Security architecture

Authenticate principal before resolving current customer/merchant/branch/organization membership. Re-authorize every scoped read/write at server side; UI permission hiding is not security. Separate Customer, Merchant, Gateway and Admin origins/schemes; exact CORS; HTTPS outside development; CSRF for cookie mutations; no-store private responses; restrictive file uploads; rate-limited OTP/auth; MFA/admin lifecycle; protected diagnostics; managed secrets and encryption/key lifecycle. Audit all privileged financial and identity events.

## Data and analytics

Module owns schema, mappings, migrations, constraints, tests and data retention rules. Use append-only financial facts and explicit correction/reversal. Keep PII/document storage encrypted and access-logged with retention/erasure rules. Backups must be encrypted and restore-tested. BI consumes governed, permission-filtered projections/export contracts with freshness/provenance; do not join other module schemas directly or leak personal financial data.

## Operations, scalability and disaster recovery

Scale the monolith horizontally behind the edge only after verifying stateless HTTP/session handling, database contention and background worker coordination. Separate worker concurrency limits by operation; monitor queue age, unresolved payment outcomes, stuck holds, ledger integrity, reconciliation mismatches, settlement aging and provider health. Define SLOs and alert ownership. Deploy immutable frontend artifacts and versioned API images, staged migrations, rollback/forward-fix plans, SBOM, signed artifacts, secrets rotation and canary/controlled rollout. Set RPO/RTO with the owner, then test encrypted backup restore and regional/service failure recovery. No RPO/RTO is invented here.

## Application mapping

Existing four apps remain. The safest near-term path is to extend Backoffice as role-permissioned operational workspaces and Merchant as merchant integration/settings; avoid independent portals until distinct auth, API scope and deploy requirements are demonstrated. Organization, POS, Funding Partner, Developer, BI and Public Website decision criteria are in `02-APPLICATION-INVENTORY.md` and `20-MASTER-BACKLOG.md`.

## Migration impact and trade-offs

The recommendation is mostly preservation, not a rewrite. Required impact is incremental: close module boundary gaps via contract tests; add durable provider states/adapters; harden runtime and data controls; add analytics projections only with governed ownership. Costs include more explicit contracts and operational state handling; benefits are local transaction integrity and simpler deployment. Revisit architecture only with evidence of database bottlenecks, independent release needs, regulatory isolation or team ownership that cannot be met inside the monolith.
