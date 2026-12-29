# RY-BNPL-AUDIT-001 — As-is architecture (repository evidence)

## Evidence boundary

This is a repository-source/documentation inventory, not a deployment inspection. No services were started, no tests/builds were run, and no browser or infrastructure was queried. Architecture statements are categorized as **documented intent**, **repository implementation evidence**, or **unverified**. Source-level client API paths do not prove that the deployed backend serves them.

## System shape

```mermaid
flowchart LR
  Customer[Customer browser app] --> Host[RY.Api ASP.NET Core host]
  Merchant[Merchant browser app] --> Host
  Gateway[Checkout browser app] --> Host
  Admin[Backoffice browser app] --> Host
  Host --> PG[(PostgreSQL; module schemas)]
  Migrate[Development migration process] --> PG
```

This summarizes the repository's documented local/single-host model. It is not a live runtime topology or a verified production deployment.

### Documented target/topology

`docs/architecture/overview.md` describes one single-brand platform, four independently built/routed browser apps, one ASP.NET Core deployment, and one PostgreSQL database. Its runtime-boundary diagram connects Customer, Merchant, Gateway, and Backoffice browser clients to RY.Api and PostgreSQL; a development migration process also connects to PostgreSQL (`overview.md:1-21`). This is architecture documentation, not observed live topology.

The same document describes a modular-monolith dependency direction: host composition and registration, presentation, application slices/ports, infrastructure adapters and domain; modules communicate through published contracts. It explicitly calls a checkout sequence illustrative/future rather than implemented (`overview.md:23-68`). `docs/architecture/module-catalog.md` is the documented module boundary catalog. Do not treat diagrams, reserved boundaries, or future flows as implementation proof.

### Repository implementation evidence

- **Web:** Four separate React/Vite applications are present at `frontend/apps/customer`, `frontend/apps/merchant`, `frontend/apps/gateway`, and `frontend/apps/backoffice`; each has its own entrypoint, manifest, and route/layout code. App dependencies are declared in their `package.json` files. Shared packages are under `frontend/packages` (notably `api-client`, `localization`, `ui`, `shell`, `design-tokens`, `utilities`, and TypeScript/ESLint configuration). Workspace globs are in `pnpm-workspace.yaml`; the frontend workspace decision is documented in `docs/adr/ADR-005-frontend-workspace.md`.
- **Web stack:** Root dependencies/scripts and app manifests indicate React 19, React Router, TypeScript, Vite, Tailwind Vite plugin, TanStack Query, Zod, React Hook Form and shared `@ry/*` packages (`package.json`, `frontend/apps/*/package.json`, `frontend/vite.ts`). `frontend/vite.ts` builds app-specific base paths and ports and has an `RY_HTTP_DEMO` build option. This records configuration source, not build output or active deployment settings.
- **API transport:** `frontend/packages/api-client/index.ts` defines a fetch-based client with Zod response parsing, timeout/abort handling, correlation ID, no-store and redirect error behavior. Session clients use `credentials: include`, CSRF token flow on non-GET operations, auth-expiry event dispatch and customer/admin/merchant API root allowlists. The gateway uses the customer session client. These are client controls; backend enforcement remains separate.
- **Localization/presentation:** App HTML entry files declare `lang="fa-IR"` and `dir="rtl"`; viewport metadata is present. The shared localization package implements Persian digit handling, mobile normalization, money formatting and Jalali/Tehran date formatting. App CSS files contain responsive layout rules, but CSS inspection does not establish actual device/browser behavior.
- **Backend and persistence (documented, not re-audited here):** `overview.md` documents .NET modular monolith, ASP.NET Core host, EF Core contexts/migrations and PostgreSQL. This inventory intentionally does not repeat backend module or endpoint discovery; no claim is made here about current backend runtime state.
- **Local orchestration (documented):** `overview.md:19-21` says Docker Compose runs four web apps, API, and persistent database locally; it also describes browser-resolvable API origin and separate migration process. The live services were not examined. Security workstream 16 inspected the audit-time `compose.prod.yaml` source and recorded development defaults, Vite dev-server use, port 80, and a missing referenced nginx config; those findings are source-level and refer to code committed after the kickoff baseline. See `16-SECURITY-AUDIT.md` and `19-PRODUCTION-READINESS.md`.

## Application boundary summary

| Application | Intended/observed source role | Source API boundary evidence | Key limitation |
| --- | --- | --- | --- |
| Customer | Consumer account, onboarding/KYC, credit, purchases, installments, stores | Customer auth and `/api/v1/customers/me/*` in app source | Source calls are not endpoint/runtime verification; customer auth files are dirty |
| Merchant | Merchant workspace, memberships and merchant operations | Merchant auth and `/api/v1/merchant/*` | UI-selected merchant context is not authorization; backend checks unverified |
| Gateway | Checkout experience | Customer auth and `/api/v1/customers/me/checkout` | Explicitly experimental/simulated; no evidence of real payment processor transfer |
| Backoffice | Operator/admin control plane | Admin auth and `/api/v1/admin/*`; health/system calls | UI permission filtering does not prove server enforcement; broad route surface unverified at runtime |

Detailed route/page/API inventory is in `02-APPLICATION-INVENTORY.md`.

## Security and trust boundaries visible in web source

Customer, merchant and admin apps each use a role-specific session client and private route gates. Shared transport uses browser credentials for session clients, CSRF tokens for mutations, no-store fetches, path allowlists and expiry signaling. Backoffice pages filter by session permissions; merchant pages use active memberships and permissions. These mechanisms improve UI/transport behavior but cannot authorize a resource by themselves. In particular, merchant membership/branch ownership must be revalidated server-side on each scoped operation. No security testing or backend policy verification was performed.

Gateway source labels the experience experimental with no real money movement and provides simulated payment outcomes. Therefore the source establishes neither a production payment provider nor real settlement integration. `docs/architecture/overview.md:48-68` separately describes a future/illustrative checkout communication flow; that sequence must not be presented as implemented.

## Tests and verification status

Repository scripts include root `pnpm test` (Vitest), `pnpm typecheck`, `pnpm lint`, `pnpm build`, and `pnpm e2e` (`package.json`). App-level test files exist for customer, merchant, gateway and backoffice, and frontend Playwright specs/configuration are under `frontend/tests` and `frontend/playwright*.config.ts`. The existence of these files/scripts is not evidence that a command passed. The cited application tests use API mocks in relevant cases; historical reports or documentation claims were not treated as current test results. **No tests/builds/E2E or runtime verification were performed for this audit.**

## Worktree state and evidence risk

At audit kickoff, `git status --short --branch` reported `## main...origin/main` and the following pre-existing dirty paths. They were not modified by the audit; source diffs were not inspected in this frontend workstream. During the audit they appeared in commit `4f1b8fa`. The list records kickoff state, not final git status.

```text
.env.example
README.md
backend/src/Host/RY.Api/BrowserSecurity.cs
backend/src/Host/RY.Api/FoundationSettings.cs
backend/src/Host/RY.Api/Program.cs
backend/src/Modules/Identity/RY.Identity/Domain/Authentication.cs
backend/src/Modules/Identity/RY.Identity/IdentityModule.cs
backend/src/Modules/Identity/RY.Identity/Infrastructure/Authentication.cs
backend/src/Modules/Identity/RY.Identity/Infrastructure/IdentityDbContext.cs
backend/src/Modules/Identity/RY.Identity/Infrastructure/Migrations/IdentityDbContextModelSnapshot.cs
backend/src/Modules/Identity/RY.Identity/Infrastructure/Sessions.cs
backend/tests/RY.IntegrationTests/PostgresTests.cs
backend/tests/RY.IntegrationTests/WorkflowTests.cs
backend/tests/RY.UnitTests/IdentityTests.cs
compose.prod.yaml
compose.yaml
docs/adr/ADR-013-local-identity-transaction.md
docs/modules/identity.md
frontend/apps/customer/src/Login.tsx
frontend/apps/customer/src/api.ts
frontend/apps/customer/src/customer.test.tsx
frontend/apps/gateway/src/Payment.tsx
```

Untracked paths at inspection:

```text
backend/src/Modules/Identity/RY.Identity/Infrastructure/Migrations/20261229103500_OtpSendBudget.cs
backend/src/Modules/Identity/RY.Identity/Infrastructure/SmsIr.cs
backend/tests/RY.IntegrationTests/SmsIrHttpTests.cs
backend/tests/RY.UnitTests/SmsIrTests.cs
compose.demo-smsir.yaml
docs/reports/RY-SMS-OTP-support-audit-report.md
```

Dirty backend/compose paths could affect current auth, delivery, or topology interpretation; their changes were deliberately not discovered here. The listed frontend files may also be in-progress. Worktree status may have changed after this snapshot.

## Missing or unverified release architecture

The repository evidence reviewed does **not** establish the actual release architecture: deployed app/API/database placement and version alignment; ingress/reverse proxy, TLS termination and routing; production origin/CORS configuration; DNS/CDN/WAF; secret injection and rotation; identity/SMS/payment-provider connectivity; production database HA/backup/restore/DR; network segmentation and runtime database roles; monitoring/alerting/SLOs; release pipeline, artifact provenance, promotion/rollback, migration sequencing, or environment-specific feature flags. `overview.md` provides broad deployment guidance, but no current production topology, runbook, release pipeline evidence, or runtime observation was verified. Do not treat the documented local Compose setup as the production design.

## Sources inspected

`AGENTS.md`; `docs/architecture/overview.md`; `docs/architecture/module-catalog.md` (path/catalog reference); `docs/adr/ADR-005-frontend-workspace.md`; root `package.json`; `pnpm-workspace.yaml`; `frontend/vite.ts`; app manifests, entrypoints, route/auth/API files, representative app tests and styles; and shared API-client/localization source. Command: `git status --short --branch`. No source code was edited; only this audit document and `02-APPLICATION-INVENTORY.md` are authorized deliverables for this task.
