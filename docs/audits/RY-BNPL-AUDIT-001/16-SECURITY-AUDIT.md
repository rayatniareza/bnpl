# Security Audit

**Audit:** RY-BNPL-AUDIT-001, security workstream 16
**Disposition:** Material release blockers. This is a source-and-document review, not a penetration test, deployment verification, or compliance certification.

## Scope and evidence limits

Reviewed authentication and browser boundary code, Identity implementation, security and KYC architecture documents, selected tests, Dockerfiles and Compose manifests. No application code or services were changed by the audit. Findings about `compose.prod.yaml` and recent SMS/authentication work describe code dirty at kickoff and committed in `4f1b8fa` during audit work; they must not be attributed to kickoff commit `4c70341` without review.

No live provider call, production login, production database access, exploit attempt, or deployment was performed. No secrets or production data were read or reproduced. A test source file is evidence that a test is present, not that it passed in this worktree.

## Findings

### SEC-001 — Critical: production Compose defaults enable development authentication

**Evidence:** At audit kickoff, dirty `compose.prod.yaml` defaulted `DevelopmentAuth__Enabled` to `true` and `ASPNETCORE_ENVIRONMENT` to `Development` (`compose.prod.yaml:9,27`). The changes were later committed in audit-time HEAD `4f1b8fa` and differ from kickoff commit `4c70341`. Under those values, the host maps development authentication and private module APIs when auth is enabled (`backend/src/Host/RY.Api/Program.cs:163-186`). The host's non-development HTTPS rejection is conditional on the environment not being Development (`Program.cs:136`). The local development documentation describes the mock OTP inbox and development KYC as local-only (`docs/modules/identity.md:7,12`; `docs/architecture/kyc-workflow.md:5`).

**Test evidence:** `backend/tests/RY.IntegrationTests/AuthorizationTests.cs` exercises credentials, origins, CSRF, OTP and session behavior. No inspected test validates production Compose defaults, rejects a development environment in the production manifest, or confirms private routes are absent for the deployed configuration.

**Required gate:** Production/deployment configuration must fail closed: production environment, development auth disabled, no development OTP/KYC routes, and an automated test of resolved deployment configuration. Do not rely on undocumented operator overrides.

### SEC-002 — High: production deployment does not evidence a secure/static web edge

**Evidence:** `compose.prod.yaml` selects `infrastructure/docker/web.Dockerfile`, which runs `pnpm ... dev --host 0.0.0.0` (`web.Dockerfile:9`), rather than serving a production-built static bundle. The same manifest publishes nginx on port 80 (`compose.prod.yaml:128-137`). It mounts `./infrastructure/nginx/default.conf`, which is absent from this checkout; the only discovered nginx config is `infrastructure/nginx/demo-web.conf`. The API rejects non-HTTPS requests outside Development (`Program.cs:136`), but the production Compose files provide no checked-in TLS listener or complete verified proxy configuration. An external TLS terminator may be intended, but was not evidenced.

**Test evidence:** No production-container smoke test, TLS/proxy integration test, or Compose-manifest test was found. Existing browser and API tests do not establish edge TLS or production static serving.

**Required gate:** Provide an explicit, reviewed TLS termination/trust boundary, secure headers and forwarded-header policy; serve only production-built frontend assets; include the referenced nginx configuration; and test the actual deployment topology before exposure.

### SEC-003 — High: production administrator and identity assurance controls are not implemented/evidenced

**Evidence:** `docs/development/admin-provisioning.md:3-5` identifies administrative MFA, approved account recovery and operator provisioning as production prerequisites. `docs/architecture/authentication.md:17` states that no production customer or admin provider is configured in this phase. KYC is a development manual-review workflow (`docs/architecture/kyc-workflow.md:1-5`), and external identity verification ports/providers are not registered (`kyc-workflow.md:27`). Password-only login and the development provisioning CLI therefore are not evidence of production-grade administrator or customer assurance.

**Test evidence:** `AuthorizationTests.cs` covers local authorization, session and CSRF behavior; `IdentityTests.cs` covers OTP/session domain invariants. These tests do not demonstrate MFA, approved recovery, verified legal identity, or provider assurance.

**Required gate:** Approve and implement production account lifecycle, strong administrator authentication/MFA, recovery and provisioning controls, and the required identity checks. Keep synthetic/development outcomes distinct from external verification and eligibility.

### SEC-004 — High: sensitive identity-document protection and recovery controls remain prerequisites

**Evidence:** Customer document bytes are stored in PostgreSQL (`docs/architecture/document-storage.md:7`). The same documents can be present in backups, replicas and transaction logs (`document-storage.md:25`). The KYC architecture explicitly lists encryption at rest, managed key custody/rotation, restore-tested backups, least-privilege DB roles, retention/erasure and monitored access as requirements before production (`docs/architecture/kyc-workflow.md:29-31`). It also says no production malware scanner is active (`kyc-workflow.md:23-27`).

**Test evidence:** `backend/tests/RY.UnitTests/StorageTests.cs` is documented as covering synthetic image format, signature, traversal, dimensions, truncation, configured limits, scanner failure and version-specific keys (`document-storage.md:27`). Those unit cases do not prove deployed encryption, key custody, backup restoration, active scanning, privacy retention or access monitoring.

**Required gate:** Evidence each control in the actual environment; prohibit real identity evidence until approved controls and retention/deletion processes are operational.

### SEC-005 — Medium: authentication security records have no evidenced retention/cleanup job

**Evidence:** Failed password logins persist `LoginFailure` records (`backend/src/Modules/Identity/RY.Identity/Infrastructure/Authentication.cs:219-236`). Identity documentation calls out retention/cleanup for historical challenges, login failures and sessions as still required (`docs/modules/identity.md:43`).

**Test evidence:** Current unit/integration test sources cover selected OTP, login, session and authorization behavior. No retention job or cleanup test was identified. No current test execution is claimed.

**Required gate:** Define lawful retention and operational deletion/archive rules, implement bounded cleanup, and test that active security controls and audit requirements remain intact.

## Controls observed

- The host selects browser context by API route, checks configured origins, rejects private endpoints without explicit authorization metadata and validates antiforgery on mutations (`backend/src/Host/RY.Api/BrowserSecurity.cs:14-52`). `docs/architecture/authorization.md:5-9` documents separate cookie schemes, session validation and permission rebuilding.
- Session revocation, lockout, OTP quotas and fixed-time OTP comparison have implementation and test-source coverage (`Authentication.cs:122-185,219-260`; `backend/tests/RY.UnitTests/IdentityTests.cs`; `AuthorizationTests.cs`). This is not a claim that the current dirty tree passed those tests or that the controls have been independently attacked.
- `docs/architecture/kyc-workflow.md:5` and `docs/modules/identity.md:7,12` explicitly limit development approval and mock OTP to synthetic/local usage. The defaults in SEC-001 conflict with that intended boundary.

## Iran counsel and compliance investigation

No legal conclusion is made. Counsel and accountable compliance owners should determine, with current Iranian law and competent authorities, at least:

- Operator/product licensing, supervisory approvals and permissible BNPL/consumer-credit structure.
- Mandatory credit terms, pricing/fees, consumer disclosures, consent, contract and electronic-signature/evidence rules.
- KYC, beneficial-owner, AML, sanctions, fraud, credit-bureau and identity-provider obligations and acceptable verification methods.
- Privacy lawful basis and notice/consent, data localization/residency, cross-border/provider processing, retention, erasure exceptions, breach response and customer rights for identity and financial data.
- Payment-provider, settlement, refund, complaint handling and SMS sender/content/consent requirements.
- Accounting, tax, audit evidence and mandatory financial-record retention.

These are investigation questions, not asserted legal requirements or a determination of compliance.

## Worktree caveat

At audit kickoff the branch was `main` at `4c70341` with modified auth, Identity, host, Compose, frontend and test files and untracked SMS.ir implementation/tests, a migration, `compose.demo-smsir.yaml`, and an SMS audit report. These changes later appeared in HEAD `4f1b8fa`. Findings SEC-001 and SEC-002 rely on that changed source. No such application change was made by the audit, and the commit itself is not verification.
