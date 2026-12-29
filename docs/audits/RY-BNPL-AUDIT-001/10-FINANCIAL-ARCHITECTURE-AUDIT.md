# RY-BNPL-AUDIT-001: Financial Architecture Audit

## Scope and evidence semantics

This is a source-and-documentation audit of Ledger, Credit, Orders, Payments, Lending, Settlement, Treasury, Reconciliation, and Collections. It is not a production-readiness decision. No live financial data or provider credentials were accessed.

Keep these dimensions separate:

| Dimension | Finding |
|---|---|
| Operational status | Financial workflows are development-only; no active local Compose services were running at audit time. |
| Implementation status | PostgreSQL-backed financial modules and cross-module workflows exist in source. Provider and bank behavior is synthetic/local. |
| Execution status | The focused financial test command did not start because the required .NET 10.0.405 SDK is absent. Source test definitions are not passing execution evidence. |
| Readiness | Not production-ready. No real/sandbox financial provider, bank transfer, authenticated provider callback, or production accounting approval is evidenced. |

The inspected financial source/docs were tracked and unmodified at kickoff. Identity/SMS, host/configuration, frontend and two test file changes later appeared in `4f1b8fa`; this does not establish that financial tests passed or that financial integrations changed. `PostgresTests.cs` changes the Identity migration count, and `WorkflowTests.cs` expands a test origin match.

## System boundaries and transaction shape

```mermaid
flowchart LR
  O[Orders: checkout/refund coordination] -->|published contracts| C[Credit: limits/reservations/draws]
  O -->|payment intent/evidence| P[Payments: attempts and consumption]
  O -->|loan/payable/funding| L[Lending]
  O -->|trusted posting| G[Ledger: journals, balances, cash holds]
  O --> S[Settlement: merchant payable claims]
  O --> T[Treasury: commitments and allocation]
  L --> C
  L --> P
  L --> G
  S --> P
  S --> G
  T --> P
  T --> G
  R[Reconciliation] --> P
  R --> C
  R --> L
  R --> S
  R --> T
  R --> G
  K[Collections] --> L
  K --> N[Notifications: local inbox]
```

Each module owns its schema and migrations; module contracts exchange opaque IDs. Ledger alone writes journals and projections. Reconciliation consumes published query contracts rather than cross-schema reads. The module catalog labels 006–008 development workflows synthetic: `docs/architecture/module-catalog.md:18-30`.

```mermaid
sequenceDiagram
  participant Caller as Scoped application workflow
  participant Owner as Owning module / Payments
  participant DB as One PostgreSQL database
  participant Ledger
  Caller->>Owner: Persist business intent / attempt
  Owner->>DB: Commit evidence or pending state
  Note over Owner,DB: Provider behavior is local simulation; no external I/O
  Caller->>Owner: Fresh worker transaction consumes verified evidence
  Caller->>Ledger: Trusted balanced posting, stable operation key
  Ledger->>DB: Lock 804004; commit journal, lines, dedupe and projection
  Owner->>DB: Persist journal link and audit in same outer transaction
  Note over Caller,DB: Publish success only after outer transaction commits
```

The prescribed transaction boundary, sequential enlistment and prohibition on external calls inside the transaction are documented at `docs/architecture/financial-posting.md:7-24`. Actual workers use `TransactionScope` and persist provider evidence before subsequent financial application in representative paths: `backend/src/Modules/Payments/RY.Payments/Infrastructure/PspDeposits.cs:49-77`, `backend/src/Modules/Settlement/RY.Settlement/Infrastructure/Payouts.cs:110-169`.

## Critical invariants

| Invariant | Source evidence | Audit assessment / remaining gate |
|---|---|---|
| Exact IRR money | `docs/architecture/financial-foundations.md:5-17`; `backend/src/Modules/Orders/RY.Orders/Infrastructure/Refunds.cs:171-198`; `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityReservations.cs:44-59` | Integer Rial and exact allocation are visible in inspected paths. Perform a broader input/output boundary audit before release; source inspection is not runtime verification. |
| Balanced immutable ledger | `docs/architecture/financial-foundations.md:19-23`; `backend/src/Modules/Ledger/RY.Ledger/Infrastructure/Posting.cs:32-60,63-90`; `backend/src/Modules/Ledger/RY.Ledger/Infrastructure/Migrations/20261220133000_InitialLedger.cs:11-23` | Trusted posting, idempotency, duplicate event rejection, reversal path and forward-only initial migration are implemented. Production chart/treatment remains unapproved by finance owner (`docs/architecture/financial-posting.md:26-39`). |
| Ledger serialization and no partial commit | `backend/src/Modules/Ledger/RY.Ledger/Infrastructure/LedgerEngine.cs:26-57`; `docs/architecture/financial-concurrency.md:1-9` | Advisory lock 804004 serializes posting/account/period/integrity operations. Transactional behavior is specified and exercised by test definitions, not execution in this audit. |
| Stable idempotency, not trace IDs | `backend/src/Modules/Ledger/RY.Ledger/Infrastructure/Posting.cs:9-29`; `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityEngine.cs:74-100`; `docs/architecture/financial-idempotency.md:1-9` | Fingerprinted retries and business-reference uniqueness exist in Ledger/Credit. Workflow-specific keys are visible in Payments, refunds, payouts and Treasury. Verify conflict/replay behavior under PostgreSQL before sign-off. |
| Credit capacity atomicity | `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityEngine.cs:49-100`; `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityReservations.cs:31-61,69-109`; `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacitySettlement.cs:9-65` | Advisory scopes, persisted operation result, reservation/capture state and movement are coordinated in a transaction. Capture requires verified payment when immediate amount is positive; unknown protects reservation. |
| Payment evidence verified and consumed once | `backend/src/Modules/Payments/RY.Payments/Infrastructure/PaymentOperations.cs:103-132`; `backend/src/Modules/Payments/RY.Payments/Infrastructure/ManualPaymentResolution.cs:59-94` | Evidence is checked against purpose/business/party/amount before consumption. Manual resolution is audited and late evidence wins; it is development-only and not maker-checker. |
| Payout cash cannot be double-spent | `docs/architecture/financial-concurrency.md:11-17`; `backend/src/Modules/Settlement/RY.Settlement/Infrastructure/Payouts.cs:121-162`; `docs/architecture/financial-workflows-006-008.md:78-91` | Payout revalidates approved destination, claims payables, holds cash and posts only after verified synthetic evidence. Unknown keeps claim/hold unresolved; no real transfer exists. |
| Refund adjustment is not cash payment | `backend/src/Modules/Orders/RY.Orders/Infrastructure/Refunds.cs:255-349`; `docs/architecture/financial-workflows-006-008.md:58-63` | Correction/restoration/payable and customer payable are separated from cash disbursement. Failed/unknown cash preserves payable; retries create distinct payment business IDs and hold references. |
| Maker-checker | `docs/architecture/financial-periods.md:34-38`; `backend/src/Modules/Settlement/RY.Settlement/Infrastructure/Payouts.cs:68-85`; `backend/src/Modules/Treasury/RY.Treasury/Infrastructure/TreasuryOperations.cs:82-96` | Ledger reversal approval, payout and Treasury transfer require a different operator. Unknown payment decision only requires authorized operator/reason/key (`ManualPaymentResolution.cs:19-42`); independent checker is not implemented. |
| Period closure and business date | `docs/architecture/financial-periods.md:3-18`; `backend/src/Modules/Ledger/RY.Ledger/Infrastructure/LedgerEngine.cs:48-57`; `backend/src/Modules/Lending/RY.Lending/Infrastructure/Repayments.cs:103-109` | Period verification and writes share the Ledger lock; inspected workflows derive Tehran business dates. Runtime and DST/date boundary execution not performed here. |
| Reconciliation cannot rewrite evidence | `backend/src/Modules/Reconciliation/RY.Reconciliation/Infrastructure/Statements.cs:127-180`; `backend/src/Modules/Reconciliation/RY.Reconciliation/Infrastructure/ControlReport.cs:28-53`; `docs/architecture/financial-workflows-006-008.md:71-76` | Cases add metadata/history only. Six aggregate controls and Credit snapshot are present; Credit movement-to-journal mapping is not transaction-by-transaction. |
| Collection does not invent credit restriction policy | `backend/src/Modules/Collections/RY.Collections/Infrastructure/CollectionDesk.cs:39-87`; `docs/architecture/financial-workflows-006-008.md:99-104` | Overdue tracking and local reminders exist. Delinquency-to-restriction/release threshold is explicitly unresolved; no such business rule should be inferred. |

## Workflow inventory

| Workflow | Operational status | Implementation status | Recovery / concurrency / approval evidence |
|---|---|---|---|
| Ledger manual vouchers, postings, periods, reversals | Development module; no live service observed | Implemented PostgreSQL module | Global advisory lock, source/action/key fingerprint, immutable posted lines, full reversal; manual approval has maker-checker. `Posting.cs`; `LedgerEngine.cs`; `docs/architecture/financial-periods.md:34-38`. |
| Checkout and purchase confirmation | Development-only | Implemented with local payment simulation | Order row lock, Credit reservation/capture, persisted intent/evidence, worker application, stable capture/post keys; late receipt has explicit payable/refund recovery. `backend/src/Modules/Orders/RY.Orders/Infrastructure/Checkout.cs:48-94`; `PurchaseConfirmation.cs:19-86`. |
| Lending schedule and repayment | Development-only | Implemented schedule/loan/repayment path | One pending repayment guard per loan, loan advisory lock, evidence consumption, Credit restore and Ledger posting in worker transaction. `backend/src/Modules/Lending/RY.Lending/Infrastructure/Repayments.cs:30-54,86-116`. |
| Refund and cash retry | Development-only | Implemented correction plus synthetic cash attempt | Purchase lock, cumulative item allocation, attempt-specific ID, cash hold; retry only after terminal failed evidence. `backend/src/Modules/Orders/RY.Orders/Infrastructure/Refunds.cs:96-125,171-198,255-349`. |
| Settlement batch and payout | Development-only | Implemented payable claims and synthetic payout | Maker-checker; destination version recheck before dispatch; hold and unresolved state retained; batch/item rows locked. `backend/src/Modules/Settlement/RY.Settlement/Infrastructure/Payouts.cs:29-85,110-189`. |
| Treasury transfer/allocation | Development-only | Implemented synthetic receipts/repayments and allocation | Source row locks, distinct approver, stable transfer key, locked allocation sources and fail-closed insufficient funding. `backend/src/Modules/Treasury/RY.Treasury/Infrastructure/TreasuryOperations.cs:60-140,142-184`. |
| Statement reconciliation | Manual development operation | Implemented bounded import, matching, aggregate controls and discrepancy cases | Digest idempotency, row/case locks, repeatable-read control snapshot, evidence is not rewritten. `backend/src/Modules/Reconciliation/RY.Reconciliation/Infrastructure/Statements.cs`; `ControlReport.cs:28-53`. |
| Collections case handling | Development worker and operator workflow | Implemented case tracking and local notice | Stable unique installment case and bounded scans; no Credit restriction policy or external outreach. `backend/src/Modules/Collections/RY.Collections/Infrastructure/CollectionDesk.cs`. |

## Remediation priorities

| Priority | Remediation gate | Reason / exact evidence |
|---|---|---|
| P0 | Install/pin required .NET 10.0.405 in verification environment and execute isolated PostgreSQL financial tests and full regression; record exact results. | Test attempt blocked before execution by `global.json`; tests are not runtime evidence. `backend/tests/RY.IntegrationTests/LedgerConcurrency.cs`; `PurchaseCycleTests.cs`; `PayoutCycleTests.cs`; `TreasuryCycleTests.cs`. |
| P0 | Keep real provider and production financial operations disabled until provider protocols, callback authentication, bank instructions, credential management, timeout/unknown recovery, and operational reconciliation are specified and tested. | Only local provider exists: `backend/src/Modules/Payments/RY.Payments/Infrastructure/PaymentOperations.cs:13-33`; development-only limit in `docs/architecture/financial-workflows-006-008.md:1-3,99-105`. |
| P0 | Obtain finance-owner approval for chart, posting treatment, and product fee/principal allocation before any production use. | Development mappings explicitly are not production approval: `docs/architecture/financial-posting.md:26-39`. |
| P1 | Close the Credit-to-Ledger transaction-level reconciliation gap and provide stable source mapping for every movement/posting that is expected to correspond. | Current report explicitly says movements are not all cash posting events and lacks transaction-by-transaction mapping: `docs/architecture/financial-workflows-006-008.md:75`. |
| P1 | Define an owner-approved Credit delinquency restriction/release policy and public Credit-owned command/contract before claiming collections restriction complete. | Policy is unresolved: `docs/architecture/financial-workflows-006-008.md:99-104`. |
| P1 | Decide whether operator payment resolution needs an independent approver; if so, implement separation and test late-provider race without changing authority semantics. | Current implementation permits the authenticated authorized actor to request; worker applies: `backend/src/Modules/Payments/RY.Payments/Infrastructure/ManualPaymentResolution.cs:19-42,59-94`. |
| P2 | Run deployment-role/database privilege review and recovery drills for lock contention, commit ambiguity, stuck holds, worker restart and statement discrepancy. | Docs require runtime DDL/trigger restrictions and controlled projection rebuild; current Compose owner is privileged: `docs/architecture/financial-concurrency.md:7-17`. |
| P2 | Complete transaction-level UI and browser acceptance after backend gates; do not infer acceptance from API or test-source definitions. | Current acceptance limitations: `docs/architecture/financial-workflows-006-008.md:103-105`; source-only/browser distinction: `docs/audits/RY-BNPL-006-008-scope-matrix.md:3-5`. |

## Verification blockers and limits

- `dotnet test backend/tests/RY.IntegrationTests/RY.IntegrationTests.csproj --no-restore -c Release -m:1 --filter 'FullyQualifiedName~Ledger|FullyQualifiedName~CreditConcurrency|FullyQualifiedName~PayoutCycle|FullyQualifiedName~PurchaseCycle|FullyQualifiedName~TreasuryCycle|FullyQualifiedName~PaymentProof'` did not execute: requested SDK 10.0.405 unavailable; installed versions were 8.0.121 and 9.0.306.
- `docker compose ps --format json` returned no running services. No services or migrations were started/applied during the audit.
- Test definitions inspected are source evidence only. No green test result is claimed here.
- No production/sandbox provider endpoint, callback, banking credentials, live statement, or intended production DB was available or used.
- No detailed product-specific acceptance criteria beyond the requester-supplied PRD-01..09 names were identified in repository docs. The capability mapping is explicitly provisional in `11-CREDIT-PRODUCT-INVENTORY.md`.
