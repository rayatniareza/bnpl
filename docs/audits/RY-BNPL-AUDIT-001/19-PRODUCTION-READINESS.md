# Production Readiness

**Audit:** RY-BNPL-AUDIT-001, production-readiness workstream 19
**Status: NOT READY FOR PRODUCTION.** This is a release-blocking assessment, not deployment approval.

## Release gates

| Gate | Severity | Status | Evidence and exit condition |
| --- | --- | --- | --- |
| Production environment and development-route exclusion | Critical | **Blocked** | At audit kickoff, dirty `compose.prod.yaml:9,27` defaulted development auth on and ASP.NET Core environment to Development; the change later appeared in HEAD `4f1b8fa`. `Program.cs:163-186` maps development private APIs in that condition. Require fail-closed production configuration and automated validation that dev OTP/KYC/auth routes cannot be enabled in the production profile. |
| HTTPS, trusted proxy and public edge | Critical | **Not evidenced; blocked** | `compose.prod.yaml:128-137` exposes nginx on port 80; it references absent `infrastructure/nginx/default.conf`. `Program.cs:136` requires HTTPS outside Development. Document and test the real TLS terminator, trusted proxy identities/headers, origin routing, HSTS and request limits end to end. |
| Production frontend artifacts | High | **Blocked** | `compose.prod.yaml` uses `infrastructure/docker/web.Dockerfile`; `web.Dockerfile:9` starts Vite's development server. Replace this deployment path with production-built, static assets and verify immutable/reproducible image contents. |
| Admin/customer authentication and account lifecycle | High | **Blocked** | `docs/development/admin-provisioning.md:3-5` lists MFA, recovery and operator provisioning as prerequisites; `docs/architecture/authentication.md:17` states production customer/admin providers are not configured. Approve and implement production identity, MFA, provisioning, recovery, suspension and incident procedures. |
| KYC and customer assurance | High | **Blocked** | `docs/architecture/kyc-workflow.md:5,23-31` describes development manual review, no active production scanner/provider, and required production retention, encryption, key custody, backups and access controls. No real identity documents or unverified approvals may be represented as production verification. |
| Data protection and recovery | High | **Not evidenced; blocked** | KYC bytes are in PostgreSQL and can also be present in backups/replicas/WAL (`docs/architecture/document-storage.md:7,25`). Require deployed at-rest/in-transit protection, managed and rotated keys, restricted database/migration roles, restore-tested encrypted backups, retention/erasure, monitoring and incident response. |
| Full current regression and release evidence | High | **Blocked** | Current source inventory is not execution evidence. Historical `RY-BNPL-009.3-report.md:55,64` includes a failed mandatory run and a separate Vitest rerun; the current audit ran no tests. Require one clean, current, uninterrupted release gate plus documented resolution of failures and acceptance gaps. |
| Security assurance | High | **Not evidenced; blocked** | No current independent penetration test, threat-model review, SAST/DAST, dependency vulnerability report, secret-scanning result, SBOM, or production performance/load result was established. Obtain scoped evidence and track remediation before release. |
| Retention and audit operations | Medium | **Blocked** | `docs/modules/identity.md:43` calls out missing cleanup/retention for historical challenges, login failures and sessions. Approve policy, implement cleanup/archive and verify audit/security requirements remain satisfied. |
| Financial/accounting/legal approval | High | **Pending counsel and accountable owners** | `docs/architecture/financial-posting.md:39` says mappings are development examples and not production accounting approval. Obtain finance, legal, compliance and risk sign-off for actual product, ledger, settlement and reporting treatment. |

## Deployment and service evidence

- Static inspection found a single running container named `ry-sms-integration`; no credentials, environment, logs or data were inspected. Its presence does not establish that the current repository deployment is healthy or production-like.
- The production Compose path was inspected as source only. It was not rendered, started, migrated, or exercised. The missing referenced nginx file and the dev-server Dockerfile are repository evidence; no claim is made about an external infrastructure layer that was not supplied.
- No production database, real customer data, real OTP recipient, SMS.ir credentials, payment provider, bank, credit bureau or other external production integration was contacted.
- No TLS handshake, public DNS, firewall/WAF, observability/alert delivery, backup/restore, failover, disaster recovery or capacity check was performed.

## Current verification and count caveat

The repository-local pinned `.dotnet/dotnet` was absent at inspection (no matching file). `docs/tasks/RY-BNPL-009-progress.md:54` records that a temporary SDK had been removed and downloads timed out; earlier temporary-SDK build/test notes are historical only. No tests or build were run for this read-only audit. See [17-Test-Coverage-Audit](17-TEST-COVERAGE-AUDIT.md) for static declaration counts, historical execution counts and their distinct bases. None establishes a current full-gate pass.

## Counsel investigation: Iran

No legal conclusion or compliance status is asserted. Before release, Iranian counsel and accountable compliance owners must determine the current applicable obligations, authorities and approvals, including:

- Whether the operator and each BNPL/consumer-credit product require licensing, registration, supervision or other approvals.
- Permitted product structure, pricing/fees, mandatory disclosures, repayment and collection terms, contract form, consent evidence and electronic-signature enforceability.
- Customer/merchant KYC, beneficial-owner verification, AML, sanctions, fraud monitoring, credit-bureau checks and acceptable verification providers.
- Privacy basis/notices/consents, data residency and localization, cross-border processing, provider access, data-subject rights, retention/deletion exceptions and breach notification.
- Payment, settlement, refund, complaint-handling and SMS sender, message-content and consent rules.
- Accounting, tax, financial record, audit-trail and regulatory reporting obligations.

Record determinations and accountable approvals before production data or real financial activity is enabled. These questions are for counsel investigation, not claims that a particular rule applies or has been satisfied.

## Dirty worktree and decision

At audit kickoff the `main` worktree contained modified host, Identity, authentication, Compose, frontend, test and documentation files and untracked SMS.ir code/tests, a migration, an SMS Compose overlay and report. Those changes later appeared in HEAD `4f1b8fa` during audit work. Production/security findings describe the resulting observed source and do not assert that it is an approved deployment; they are not statements about kickoff commit `4c70341`. Preserve the distinction and review the commit before release.

**Decision: NOT READY.** Do not deploy or accept real customer/identity/financial data until every Critical and High gate above has concrete implementation and independently reviewable evidence, the current full test/release gate passes, operational recovery is demonstrated, and legal/finance/compliance owners approve their respective scope. This document does not authorize deployment.
