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

## Component architecture

```mermaid
flowchart TB
  subgraph Host[RY.Api Host]
    Router[HTTP endpoints and authorization metadata]
    Composition[DI and module composition]
    Workers[Hosted workers]
  end
  subgraph Module[Example bounded module]
    Presentation[Presentation: HTTP translation]
    App[Application: use cases and ports]
    Domain[Domain: entities and invariants]
    Infra[Infrastructure: EF mappings and adapters]
    Presentation --> App
    App --> Domain
    Infra --> App
    Infra --> Domain
  end
  Router --> Presentation
  Composition --> Module
  Workers --> App
  Infra --> Schema[(Module-owned schema)]
  App --> Contracts[Other modules' published contracts]
  Contracts --> Owners[Owning module application APIs]
```

## Domain dependency map

```mermaid
flowchart LR
  Identity --> Customers
  Identity --> Merchants
  Customers --> Organizations
  Products --> Credit
  Risk --> Credit
  Merchants --> Credit
  Organizations --> Credit
  Customers --> Credit
  Credit --> Orders
  Payments --> Orders
  Lending --> Orders
  Ledger --> Orders
  Treasury --> Orders
  Settlement --> Orders
  Credit --> Lending
  Payments --> Lending
  Ledger --> Lending
  Payments --> Settlement
  Ledger --> Settlement
  Payments --> Treasury
  Ledger --> Treasury
  Payments --> Reconciliation
  Credit --> Reconciliation
  Lending --> Reconciliation
  Settlement --> Reconciliation
  Treasury --> Reconciliation
  Ledger --> Reconciliation
  Lending --> Collections
  Notifications --> Collections
  Audit -.published audit contract.-> All[Modules]
```

This is the recommended public-contract interaction map, not a proposal for a project-reference graph with new edges. Repository project references and boundary tests remain in `21-DEPENDENCY-MAP.md`.

## Application-to-module mapping

```mermaid
flowchart LR
  Customer[Customer App] --> Identity
  Customer --> Customers
  Customer --> Credit
  Customer --> Lending
  Customer --> Orders
  Customer --> Notifications
  Gateway[Checkout Gateway] --> Identity
  Gateway --> Orders
  Gateway --> Credit
  Merchant[Merchant Portal] --> Identity
  Merchant --> Merchants
  Merchant --> Orders
  Merchant --> Settlement
  Admin[Backoffice workspaces] --> Identity
  Admin --> Customers
  Admin --> Merchants
  Admin --> Organizations
  Admin --> Credit
  Admin --> Risk
  Admin --> Payments
  Admin --> Lending
  Admin --> Ledger
  Admin --> Settlement
  Admin --> Treasury
  Admin --> Reconciliation
  Admin --> Collections
  Org[Future Organization] -.workspace first.-> Organizations
  POS[Future POS] -.scope.-> Orders
  Partner[Future Funding] -.workspace first.-> Treasury
  BI[Future BI] -.governed projection.-> Reporting
```

The arrows represent API/capability usage, not direct schema access. `Reporting` remains a proposed module; future applications/workspaces have no implemented API until separately authorized.

## Financial transaction lifecycle

```mermaid
sequenceDiagram
  actor Buyer as Customer / cashier
  participant Order as Orders
  participant Credit
  participant Pay as Payments adapter
  participant Lend as Lending
  participant Fund as Treasury
  participant Settle as Settlement
  participant Ledger
  Buyer->>Order: Confirm server quote and consent
  Order->>Credit: Reserve exact IRR with stable operation ID
  Order->>Pay: Persist payment intent
  Pay-->>Order: Verified / failed / pending / unknown evidence
  alt Verified or zero-upfront allowed path
    Order->>Credit: Capture reservation
    Order->>Lend: Create immutable contract and schedule
    Order->>Fund: Allocate approved capital
    Order->>Settle: Accrue merchant payable
    Order->>Ledger: Post balanced journal with source reference
    Ledger-->>Order: Posting result in local transaction
    Order->>Order: Commit and publish confirmed state
  else Unknown result
    Order->>Credit: Keep reservation protected
    Order->>Pay: Inquire/reconcile; do not blind retry
  else Definitive failure/cancel
    Order->>Credit: Release only after owner state is terminal
  end
```

Current provider interactions represented by this sequence are local/simulated. It is a target state-machine and transaction boundary, not a claim that external payments work.

## Deployment architecture

```mermaid
flowchart TB
  Internet[Browser clients] --> TLS[Managed TLS edge, WAF and exact host routing]
  TLS --> Web[Immutable static frontend artifacts]
  TLS --> Api[ASP.NET Core API instances]
  Api --> Db[(PostgreSQL HA/managed service; owned schemas)]
  Api --> Secret[Managed secret store and key management]
  Api --> ProviderNet[Restricted outbound provider network]
  Worker[Bounded background worker instances] --> Db
  Worker --> ProviderNet
  Api --> Telemetry[Protected logs, metrics, traces and alerts]
  Worker --> Telemetry
  Db --> Backup[Encrypted backups and tested restore path]
  Deploy[Signed build and release pipeline] --> Web
  Deploy --> Api
```

Topology and HA product choices remain open. Database roles for runtime and migration, RPO/RTO, provider allowlists, TLS termination and rollout/rollback must be selected and tested; the diagram is a target recommendation, not current deployment evidence.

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
