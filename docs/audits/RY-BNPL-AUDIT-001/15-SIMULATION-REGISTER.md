# RY-BNPL-AUDIT-001: Simulation Register

## Status semantics

Simulation mode describes how workflow results are produced. It does not imply a running service, successful test execution, actual external settlement, or production readiness.

| Dimension | Audit result |
|---|---|
| Operational | Financial workflows are development-only. No Compose services were running at audit time. |
| Implementation | Local provider and worker simulations are present in source. |
| Verification | Focused financial integration tests were blocked before execution because .NET SDK 10.0.405 was unavailable. |
| Readiness | Not production-ready. No real or sandbox financial provider integration is established. |

## Current synthetic behavior

| Simulation | Current behavior | Evidence / caution |
|---|---|---|
| Payment attempt | `LocalProvider` creates `SIM-...` attempt references, stores mode and amount, and makes delayed success visible after five seconds. Provider calls are forbidden outside Development. | `backend/src/Modules/Payments/RY.Payments/Infrastructure/PaymentOperations.cs:13-33`; `backend/src/Modules/Payments/RY.Payments/Domain/Intent.cs:31-53`. This is not a PSP sandbox. |
| Payment status modes | Local enum has success, delayed success, failure, cancel, unknown and timeout modes; result transitions are local. | `backend/src/Modules/Payments/RY.Payments/Domain/Intent.cs:31-48`; mode mapping is in `backend/src/Modules/Orders/RY.Orders/Infrastructure/Checkout.cs:73-87`. Exact timeout/unknown semantics still require executed tests. |
| Manual payment resolution | Authorized operator stores outcome/reason/key; worker appends `OPS-...` attempt with provider label `RY-OPS`, or marks request Superseded if intent is no longer unresolved. | `backend/src/Modules/Payments/RY.Payments/Infrastructure/ManualPaymentResolution.cs:19-42,59-94`; synthetic operator assertion is not external provider verification. |
| PSP deposit | Deposit worker simulates successful local deposit evidence, then consumes it and posts operating cash versus PSP clearing. | `backend/src/Modules/Payments/RY.Payments/Infrastructure/PspDeposits.cs:49-77`. No bank statement or actual funds movement. |
| Merchant payout | Payout's configured mode maps to local success/failure/unknown/timeout/delayed payment. Cash hold and payable claim remain pending when outcome is unresolved. | `backend/src/Modules/Settlement/RY.Settlement/Infrastructure/Payouts.cs:121-169`; no bank instruction is sent. |
| Treasury transfer | Once approved and an open period/required hold is available, Treasury directly asks Payments for `Simulation.Success`; subsequent pass consumes evidence and posts. | `backend/src/Modules/Treasury/RY.Treasury/Infrastructure/TreasuryOperations.cs:112-140`. There is no actual funding receipt. |
| Customer repayment | Repayment start requests a local successful simulation; a fresh worker later allocates, restores Credit, consumes evidence and posts. | `backend/src/Modules/Lending/RY.Lending/Infrastructure/Repayments.cs:30-54,86-116`. There is no actual card/bank receipt. |
| Refund cash | Refund row carries simulation mode; worker creates an attempt and local evidence, protects cash with a hold, releases only on failure, and posts only after success. | `backend/src/Modules/Orders/RY.Orders/Infrastructure/Refunds.cs:255-349`. Correction remains separate from cash payout. |
| Statement reconciliation | Operator uploads rows, matching them against repository payment references and amounts. Cases and resolutions are metadata, not corrective postings. | `backend/src/Modules/Reconciliation/RY.Reconciliation/Infrastructure/Statements.cs:23-83,127-180`. Imported statements are not bank-authenticated. |
| Collections reminder | Worker derives due/overdue cases and publishes local notification inbox items. | `backend/src/Modules/Collections/RY.Collections/Infrastructure/CollectionDesk.cs:54-87`. Not SMS, voice, legal notice, or third-party collections. |
| Order webhook | Development-only local in-process envelope/receipt with retries and local dedupe. | `backend/src/Modules/Orders/RY.Orders/Infrastructure/LocalWebhook.cs:11-69`. No merchant endpoint is contacted. |

## Financial implications and controls

- Synthetic success evidence can trigger real PostgreSQL state transitions and real test-database Ledger postings. “Simulated” means provider evidence/result is synthetic; it does not mean persistence or accounting code is mocked. Example: `backend/src/Modules/Payments/RY.Payments/Infrastructure/PspDeposits.cs:59-74` and `backend/src/Modules/Orders/RY.Orders/Infrastructure/PurchaseConfirmation.cs:59-85`.
- Ledger postings are immutable and balanced within the application, but chart/account mapping and accounting treatment are expressly development mappings, not finance-owner approval: `docs/architecture/financial-posting.md:26-39`.
- Unknown is distinct from failure. Checkout protects reservation; payout/refund/funding repayment use cash holds as applicable; age alone does not release a hold. `docs/architecture/financial-workflows-006-008.md:51-69`; `docs/architecture/financial-concurrency.md:11-17`.
- Stable business references, idempotency keys and distinct attempt references are expected. A retry should not produce a second purchase/refund correction/principal restoration. `docs/architecture/financial-idempotency.md:1-9`.
- Manual reconciliation and payment resolution remain operator actions. A manual outcome must not be presented as provider-confirmed. Reconciliation resolution does not fix Ledger or alter evidence: `docs/architecture/financial-workflows-006-008.md:71-76`.
- Do not use real or sensitive data in development simulations. Do not point test migrations or fault injection at a live/development shared database; the workflow document requires isolated verification DBs: `docs/architecture/financial-workflows-006-008.md:93-97`.

## Simulation and execution evidence

| Evidence class | Evidence observed | What it proves / does not prove |
|---|---|---|
| Documentation | `docs/architecture/financial-workflows-006-008.md:1-3,99-105`; `docs/architecture/module-catalog.md:18-30` | Explicitly labels workflows development-only and providers synthetic. Does not prove runtime state or test pass. |
| Source | Local provider, workers, simulation modes, synthetic `RY-OPS` and local webhook implementation cited above | Source implements local behavior and some guards. Does not prove deployment configuration, provider connectivity, operational reliability or all concurrency outcomes. |
| Test definitions | `backend/tests/RY.IntegrationTests/PurchaseCycleTests.cs`; `PayoutCycleTests.cs`; `TreasuryCycleTests.cs`; `PaymentProofTests.cs`; `LedgerConcurrency.cs` | Define candidate isolated PostgreSQL coverage. Test existence is not execution evidence. |
| Execution | Focused `dotnet test` attempt failed before startup: SDK 10.0.405 required by `global.json` unavailable; 8.0.121 and 9.0.306 installed. | No test pass/fail result is claimed. |
| Runtime environment | `docker compose ps --format json` returned `[]`. | No running local services observed. No financial services started in this audit. |
| External endpoints/data | No production/sandbox credentials, provider endpoint, callback destination or real statement was accessed. | Real/sandbox status cannot be established; inspected financial integration implementation is local synthetic/manual only. |

## Remediation priorities

| Priority | Remediation |
|---|---|
| P0 | Preserve explicit environment guards and ensure a production configuration cannot silently select local success simulations as actual payment or bank confirmation. Audit deployment composition/configuration before release. |
| P0 | Run local simulation cases with .NET 10.0.405 and isolated PostgreSQL; record exact results for unknown, delayed success, failure, cancellation, duplicate attempt, restart and commit ambiguity. |
| P0 | Add no real credentials/data to simulation tests. Continue using isolated disposable PostgreSQL for migrations, race/fault tests and financial fixtures. |
| P1 | Add tested operational visibility/recovery for unresolved intents, requested manual resolutions, active holds and worker backlog, while retaining ownership and audit history. |
| P1 | Establish statement-source authentication/provenance and transaction-level matching before calling reconciliation operationally complete. Current import is manual and matching is to local evidence. |
| P2 | When separately authorized, specify provider-specific contracts and sandbox acceptance without implying REAL mode; only after contract, callback authentication, idempotency, recovery and finance treatment are approved should a real connector be considered. |

## Non-claims

- No real payment, bank deposit, merchant payout, partner funding, credit bureau inquiry, or external collections action occurred or is supported by evidence in this audit.
- No sandbox endpoint or sandbox credential was found or exercised.
- No provider simulation test passed during this audit; the focused run was blocked before tests started.
- No financial production readiness, accounting policy approval, release authorization, or RY-BNPL-006–008 owner authorization is implied.
