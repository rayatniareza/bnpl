# 20 — Master Product Backlog

Backlog IDs `BL-001`..`BL-015` are unique canonical references used by `data/development-backlog.csv` and `data/capabilities.csv`. They are recommendations, not authorization to begin engineering. Product Owner approval and a bounded task/phase scope are required. No duplicate “new feature” tasks are created for already-present development slices; remediation/verification is explicit.

## V1.1 — Audit, stabilization and hardening

### BL-001 — Reconcile dirty worktree and establish accepted baseline
- **Objective/scope:** review all pre-existing modified/untracked files with their owner, separate intended changes, record accepted revision and config, and publish clean baseline hash.
- **Out of scope:** reset/discard changes or merge without owner approval.
- **Domains/apps/dependencies:** Identity, security, all apps; depends on PO/engineering ownership.
- **Requirements:** preserve changes; review OTP/SMS, auth, migrations, production compose and frontend edits; no secret disclosure.
- **Acceptance:** every dirty path has disposition/owner; no unauthorized edits lost; baseline commit/tag documented; SMS/deployment status explicitly approved or excluded.
- **Tests/deliverables:** diff review, secret scan in approved environment, migration review; baseline handoff.
- **Effort/order:** M, first.

### BL-002 — Current full verification and acceptance gate
- **Objective/scope:** run supported `./scripts/test.sh`, backend build, four frontend builds and required isolated PostgreSQL/browser scenarios with pinned toolchain.
- **Out of scope:** weakening tests, touching owner DB/volumes, real payments, beginning Task 010 without authorization.
- **Domains/apps/dependencies:** all modules/apps; BL-001 and safe isolated environment.
- **Requirements:** synthetic data only; preserve existing services; capture exact commands, SDK/tool versions, failures and artifacts.
- **Acceptance:** current run result per suite; 45 recovery cases mapped; known failures fixed in separately approved task; no historical result counted as current.
- **Tests/deliverables:** prescribed scripts and acceptance evidence.
- **Effort/order:** L, after BL-001; blocking release gate.

### BL-003 — Production deployment fail-closed hardening
- **Objective/scope:** implement an approved production topology with immutable frontend artifacts, trusted TLS edge and dev-feature exclusion.
- **Out of scope:** deploy or expose publicly.
- **Domains/apps/dependencies:** Host, Identity, all apps; BL-001; infrastructure owner.
- **Requirements:** no dev auth/KYC in production; exact origins; HTTPS/trusted proxy; protected diagnostics; no secrets in browser/images; health/readiness and rollback.
- **Acceptance:** automated startup/profile test rejects dev flags and invalid origins; production artifacts contain static assets; TLS/proxy integration test passes; exact config reviewed.
- **Tests/deliverables:** deployment tests and runbook.
- **Effort/order:** M, before pilot.

### BL-004 — Close financial and product policy decisions
- **Objective/scope:** PO, Finance, Risk, Operations and counsel approve repayment, delinquency, refunds, product terms, accounting mappings and unknown-outcome approval.
- **Out of scope:** implement unapproved policy.
- **Domains/apps/dependencies:** Credit, Products, Lending, Ledger, Collections, Settlement; counsel and finance participation.
- **Acceptance:** decision records for OD-001..OD-006 with owners/effective dates; account mapping and product formulas reviewed; no contradictory policies.
- **Tests/deliverables:** decision/ADR updates and requirement trace links.
- **Effort/order:** M; can parallel BL-002.

### BL-005 — Generate canonical API/schema inventory
- **Objective/scope:** expand routes, verbs, authorization metadata, request/response contracts, data schema/table/index/FK/concurrency map from built metadata/snapshots.
- **Out of scope:** change API or schema.
- **Domains/apps/dependencies:** all modules; pinned SDK and generated OpenAPI.
- **Acceptance:** every concrete route has module, auth/permission, validation, frontend/capability/test mapping; all migrations/snapshots reconciled; exact counts are reproducible.
- **Tests/deliverables:** inventory generation/check script or documented deterministic extraction; API/data review.
- **Effort/order:** M; parallel after environment available.

## V1.2 — Sandbox and controlled-pilot readiness

### BL-006 — Production identity, access and account lifecycle
- **Objective/scope:** implement approved provider-backed OTP/identity, administrator MFA/provisioning/recovery and abuse controls.
- **Out of scope:** claim KYC verification based on OTP or development approval.
- **Domains/apps/dependencies:** DOM-01..03; BL-003, provider decision and legal review.
- **Security requirements:** rate limits, secure sessions, lifecycle audit, key management, no replay, privacy minimization.
- **Acceptance:** sandbox provider tests and negative cases; independently verified identity evidence before eligible statuses; admins require approved strong auth; recovery and lockout tested.
- **Effort/order:** L, pilot blocker.

### BL-007 — KYC/KYB document protection and review assurance
- **Objective/scope:** provider/manual workflow with approved verification statuses, encryption, malware scanning, access control and retention.
- **Out of scope:** real customer document handling before legal/security gate.
- **Acceptance:** upload allowlist/size/content checks; storage encryption/key custody; reviewer access audited; retention/erasure and restore verified; synthetic tests only until approval.
- **Effort/order:** L, depends BL-004/006.

### BL-008 — PSP integration and payment recovery
- **Objective/scope:** select approved PSP; implement authenticated callbacks, inquiry, receipts, idempotency, duplicate/late/unknown recovery, refunds and reconciliation.
- **Out of scope:** enabling live money without controlled authorization.
- **Financial/security requirements:** exact amount/party/purpose binding, callback signature/anti-replay, durable attempts/evidence, no blind retries.
- **Acceptance:** provider sandbox cert; failure/timeout/duplicate/conflicting/late callback tests; verified receipt to Ledger posting; reconciliation control and runbook.
- **Effort/order:** XL, BL-004/005/006.

### BL-009 — Bank payout and settlement recovery
- **Objective/scope:** approved bank transfer/inquiry adapter, maker-checker, destination verification, partial/unknown/failed payout recovery and statement matching.
- **Out of scope:** real payout before authorization.
- **Acceptance:** signed/secured bank protocol; no duplicate transfer; unresolved cash hold; retry requires verified failure; end-to-end reconciliation and audit evidence.
- **Effort/order:** XL, depends BL-008, BL-004.

### BL-010 — Ledger approval and transaction reconciliation
- **Objective/scope:** finance-approved chart and mappings; reconcile Credit movements, payment evidence, loans, payables, payout and Treasury at reference level.
- **Acceptance:** immutable balanced postings; stable source references; zero unexplained differences in test fixtures; reversal-only corrections; periods/approvals audited.
- **Effort/order:** L, depends BL-004/008/009.

### BL-011 — Production operations and recovery controls
- **Objective/scope:** observability, alert ownership, encrypted backups, restore, incident, key rotation, retention, capacity and DR exercises.
- **Acceptance:** approved SLO/RPO/RTO; restore and worker restart drills pass; alerts tested; secrets rotated; access and evidence retained.
- **Effort/order:** L, parallel with BL-006..010; mandatory before pilot.

## V1.3–V2.0 — Expansion after gates

### BL-012 — Organization credit program and portal
- **Objective/scope:** organization onboarding, employee roster/eligibility, program limits, statements, employer repayment/guarantee only as approved.
- **Acceptance:** membership resolved server-side; delegated roles; import conflict/revocation; employee and aggregate limits concurrency-safe; approved accounting/contract path.
- **Effort/order:** XL, V1.3 after BL-004/006/010.

### BL-013 — In-store POS and merchant network
- **Objective/scope:** cashier workflow, terminal/device identity, customer checkout, reversals, outage/duplicate protection and merchant analytics.
- **Acceptance:** authenticated terminal, scoped merchant/branch, signed requests, exact quote/consent, idempotent order; mobile/accessibility and sandbox pilot tests.
- **Effort/order:** XL, V1.4 after BL-008/009.

### BL-014 — Funding partner operations and liquidity
- **Objective/scope:** facilities/commitments, source-of-funds traceability, partner statements, cost-of-funds, liquidity forecasts and reconciliation.
- **Acceptance:** distinguish commitments from cash; approved facility limits; allocation cannot overdraw; independently approved transfer; statement match and cash forecast as-of time.
- **Effort/order:** XL, V1.5 after BL-004/009/010.

### BL-015 — Governed BI, support and responsible growth
- **Objective/scope:** governed reporting, support/disputes, CRM, marketing/loyalty and advanced credit products only after product approval.
- **Acceptance:** permission-filtered data products with provenance/freshness; case audit and SLA; consent/opt-out; responsible risk validation; no sensitive data leakage.
- **Effort/order:** XL, V1.6/V2.0 after BL-011/012 and data governance.

## Backlog quality and estimation

Effort values/ranges are planning estimates, not commitments; see `22-PRODUCT-ROADMAP.md`. Every implementation task must create scoped acceptance criteria, API/schema/security/financial requirements, test plan and rollout/rollback details before execution. Estimates exclude provider procurement, legal review and external certification waiting time.
