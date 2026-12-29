# 18 — Technical Debt Register

Canonical machine-readable entries are in [`data/technical-debt.csv`](data/technical-debt.csv). Debt `TD-001`..`TD-012` separates confirmed source/document gaps from suspected concerns needing further inspection. Severity is risk prioritization, not proof of exploit or incident. Worktree-specific findings must not be assigned to clean `origin/main` until reviewed.

| ID | Category / severity | Finding | Evidence and impact | Remediation / effort |
|---|---|---|---|---|
| TD-001 | Security / Critical | Dirty production compose defaults development auth and Development environment. | Uncommitted `compose.prod.yaml:9,27`; Host maps development routes conditionally. Risk of exposing dev auth/KYC. | Fail-closed config and environment tests; M |
| TD-002 | Infrastructure / High | Production path uses Vite dev server, port 80 only and missing nginx config. | Uncommitted compose references `infrastructure/nginx/default.conf`; `web.Dockerfile` launches Vite. Deployment/TLS not demonstrated. | Immutable production assets, reviewed trusted edge, deployment test; M |
| TD-003 | Integration / Critical | Payment, payout, deposit and funding provider operations are local simulations. | `Payments/Infrastructure/PaymentOperations.cs`, `PspDeposits.cs`; no real bank/PSP adapter. | Provider-specific contracts, sandbox, callback, recovery/reconciliation; XL |
| TD-004 | Security / High | Production KYC/identity assurance and administrator lifecycle incomplete. | `docs/architecture/kyc-workflow.md`, `docs/development/admin-provisioning.md`. | Owner-approved providers, MFA, recovery, provisioning, security review; L |
| TD-005 | Data protection / High | KYC document bytes in PostgreSQL without evidenced deployed encryption/retention/restore controls. | `docs/architecture/document-storage.md`, `kyc-workflow.md`. | Managed encryption/key lifecycle, retention, access audit, restore and malware controls; L |
| TD-006 | Verification / High | Full current integrated regression and browser acceptance remain open. | `docs/tasks/RY-BNPL-009-progress.md:75-97`; audit did not execute current suite. | Resolve pinned SDK and run full isolated gate with evidence; L |
| TD-007 | Financial / High | Credit movement-to-Ledger transaction mapping is incomplete. | `docs/architecture/financial-workflows-006-008.md:71-76`. | Define expected posting map and transaction-level reconciliation; L |
| TD-008 | Financial/Product / High | Collections delinquency restriction/release policy unresolved. | `financial-workflows-006-008.md:99-104`. | Product/risk approval, Credit-owned contract and boundary tests; M |
| TD-009 | Operations / Medium | Payment unknown-outcome resolution lacks independent maker-checker. | `Payments/Infrastructure/ManualPaymentResolution.cs`; decide risk policy. | PO/Finance decision and implement independent approval if required; M |
| TD-010 | Privacy/operations / Medium | Identity challenge/login/session retention cleanup not evidenced. | `docs/modules/identity.md:43`; login failures persisted in `Authentication.cs`. | Approve retention schedule and tested cleanup/archive; M |
| TD-011 | API inventory / Medium | Expanded route inventory and authorization metadata audit not generated. | 283 source mapping declarations only; dynamic route composition. | Generate OpenAPI/endpoint metadata and compare frontends/permissions; M |
| TD-012 | Data inventory / Medium | Complete table/FK/index/monetary/concurrency inventory not yet compiled. | Existing module migrations/snapshots; present audit inventory is qualified/partial. | Extract from snapshots and verify PostgreSQL schema in isolated DB; M |

## Confirmed debt versus investigation

TD-001 through TD-010 are confirmed from repository source/docs, though TD-001/002 depend on dirty uncommitted deployment files. TD-011/012 are confirmed audit deliverable gaps, not necessarily application defects. Potential direct project dependencies and dense module coupling are not labeled a violation without failed boundary evidence; architecture tests exist but were not executed here.

## Priority

Address TD-001/002 before any deployment, TD-003/004/005 before real transactions or identity data, TD-006 before any readiness declaration, and TD-007/008/009 before representing reconciliation/collections/payment resolution as complete. TD-011/012 support safe backlog acceptance and can run in parallel with audit decisions.
