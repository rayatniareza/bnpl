# RY-BNPL-AUDIT-001: Integration Inventory

## Status dimensions

| Dimension | Meaning |
|---|---|
| Operational status | Whether an operational service is observed/configured, independent of source presence. No local Compose services were running during the audit. |
| Implementation status | Whether code exists for a local simulation or connector. |
| Verification status | Whether runtime tests were executed in this audit. The focused financial test command was blocked before startup by missing .NET SDK 10.0.405. |
| Readiness status | Whether production use is evidenced. No financial integration is shown production-ready. |

Classifications in this inventory use **REAL**, **SANDBOX**, **MOCK**, **SIMULATED**, **MANUAL**, **NOT IMPLEMENTED**, or **UNKNOWN** for integration mode. Mode is not operational status or release readiness.

## Financial/external integration inventory

| Integration / boundary | Mode classification | Operational status | Implementation status | Verification / recovery / idempotency |
|---|---|---|---|---|
| PSP payment initiation/inquiry/callback | **SIMULATED** local adapter; real and sandbox **NOT IMPLEMENTED** | Development-only; no service observed | `LocalProvider` stores local attempts; no outbound provider protocol or callback endpoint in Payments | Attempt ordered by sequence; evidence verified and consumed once. Unknown state can be manually resolved; no external callback authentication is implemented. `backend/src/Modules/Payments/RY.Payments/Infrastructure/PaymentOperations.cs:13-33,103-132`; `ManualPaymentResolution.cs:19-94`. |
| Bank settlement / merchant payout instruction | **SIMULATED** through Payments local provider; real/sandbox **NOT IMPLEMENTED** | Development-only | Settlement claims payables, maker-checks, starts local payment intent, and posts after success | Destination account/version revalidated; cash hold retained while unknown; failed terminal result releases own hold. `backend/src/Modules/Settlement/RY.Settlement/Infrastructure/Payouts.cs:29-85,110-189`. |
| PSP-to-bank deposit/clearing | **SIMULATED** | Development-only | Operator request validates consumed receipt; worker locally simulates bank deposit and then posts 1110/1120 | Receipt ID stable; one deposit row; journal linked; evidence/consumption boundary. Not an actual bank statement or transfer. `backend/src/Modules/Payments/RY.Payments/Infrastructure/PspDeposits.cs:21-77`. |
| Funding partner receipt/repayment | **SIMULATED** | Development-only | Treasury source/commitment and transfer workflow, with local successful payment | Source/transfer locks, idempotency key and maker-checker; commitment does not itself increase cash. No partner API or bank instruction. `backend/src/Modules/Treasury/RY.Treasury/Infrastructure/TreasuryOperations.cs:37-140`; `docs/architecture/financial-workflows-006-008.md:65-69`. |
| Customer installment repayment | **SIMULATED** | Development-only | Lending creates local payment intent and success attempt, then worker allocates/restores/posts | Loan advisory lock; only one pending repayment; payment consumed once in worker transaction. No bank/card/acquirer connectivity. `backend/src/Modules/Lending/RY.Lending/Infrastructure/Repayments.cs:30-54,86-116`. |
| Customer refund disbursement | **SIMULATED** | Development-only | Refund correction and customer payable are separate from synthetic cash attempt | New attempt and hold per retry; retry requires recorded failure; unknown retains obligation. `backend/src/Modules/Orders/RY.Orders/Infrastructure/Refunds.cs:96-125,291-349`. |
| Payment unknown-outcome inquiry/resolution | Inquiry is local **SIMULATED**; authorized outcome entry is **MANUAL** | Development-only | Persisted operator request is applied by worker as `RY-OPS` evidence | Key/reason/actor persisted; late payment wins and request becomes Superseded. No external independent inquiry. Not maker-checker. `backend/src/Modules/Payments/RY.Payments/Infrastructure/ManualPaymentResolution.cs:19-94`. |
| Bank/PSP statement intake | **MANUAL** | Development-only | Bounded CSV/XLSX statement preview, confirmation and matching to local evidence | Digest preview dedupe, row matching and immutable confirmed result; case history records operator resolution without altering source evidence. No automated feed. `backend/src/Modules/Reconciliation/RY.Reconciliation/Infrastructure/Statements.cs:23-83,127-180`. |
| Cross-module financial controls | Internal contract aggregation; **SIMULATED** data sources | Development-only | Repeatable-read snapshot compares six totals and includes Credit integrity/exposure snapshot | Read-only controls; aggregate comparisons are not full transaction-level journal matching. `backend/src/Modules/Reconciliation/RY.Reconciliation/Infrastructure/ControlReport.cs:28-53`; `docs/architecture/financial-workflows-006-008.md:75`. |
| Collections communications | Local inbox **MOCK/SIMULATED**; external SMS/voice/agency **NOT IMPLEMENTED** in Collections | Development-only | Collections publishes local transactional inbox notices and tracks contacts/promises | Stable installment case and idempotent local notice behavior documented. No external collections service; restriction policy unresolved. `backend/src/Modules/Collections/RY.Collections/Infrastructure/CollectionDesk.cs:54-87`; `docs/architecture/financial-workflows-006-008.md:76,99-104`. |
| Order webhook receiver | **SIMULATED** local in-process receiver | Development-only | No URL accepted or resolved; worker stores local receipt | Delivery attempts are bounded; row lock and local receipt dedupe. Does not prove any merchant endpoint received a webhook. `backend/src/Modules/Orders/RY.Orders/Infrastructure/LocalWebhook.cs:11-69`. |
| External credit bureau, fraud/risk data, identity/KYC provider | **NOT IMPLEMENTED / UNKNOWN** for any external route | No operational evidence | Risk and KYC development workflows exist, but no financial external provider evidence was found | No endpoint/contract, credential setup or integration test establishing an external connection. Do not interpret internal recommendation as external validation. `backend/src/Modules/Risk/RY.Risk/Contracts/RiskAssessment.cs:51-52`; `docs/architecture/module-catalog.md:15-17`. |

## Implementation and verification evidence

- Module catalog explicitly calls 006–008 local synthetic provider behavior and disclaims production readiness: `docs/architecture/module-catalog.md:18-30`.
- Workflow documentation states every provider, deposit, payout and funding result is synthetic and that no external financial service, webhook destination, or messaging service is configured: `docs/architecture/financial-workflows-006-008.md:99-105`.
- No `AddHttpClient`, `HttpClient`, `WebRequest`, socket or gRPC integration source was found under inspected financial module source paths. This negative source search is not proof about infrastructure outside this repository.
- Financial source and docs were not modified by the audit. SMS.ir adapter code and tests were dirty at kickoff and later committed in `4f1b8fa`; they belong to Identity OTP, not payment/credit/banking integrations, and were excluded from the financial integration classifications.
- The focused integration test command did not execute because SDK 10.0.405 required by `global.json` was unavailable. Test source definitions are not run evidence. No live/sandbox credentials or endpoint were available or accessed.

## Remediation priorities

| Priority | Remediation |
|---|---|
| P0 | Make integration mode unmistakable in deployment configuration and user/operator surfaces; keep simulated evidence from being represented as a real provider confirmation. Current provider is local: `backend/src/Modules/Payments/RY.Payments/Infrastructure/PaymentOperations.cs:13-33`. |
| P0 | Before any real traffic, specify and implement provider authentication, server-side inquiry, merchant/order/amount/currency/reference matching, callback dedupe and out-of-order state transitions; add isolated provider contract tests. Requirements are documented but absent from current connectors: `docs/architecture/financial-foundations.md:32-36`. |
| P0 | Define bank transfer/deposit operational controls, terminal result semantics, idempotency keys, unknown-outcome inquiry and reversal/recovery before connecting settlement or treasury. Current payout/treasury call local Payments simulation only. |
| P0 | Keep production secrets and endpoints out of local/demo configuration; use only reviewed runtime secret injection if a later authorized integration is approved. No such approval is established here. |
| P1 | Add transaction-level reconciliation across provider references, consumed evidence, Ledger journals, payable claims and funding transfers; retain manual discrepancy ownership and no history rewrite. Current aggregate limitation: `docs/architecture/financial-workflows-006-008.md:73-76`. |
| P1 | Establish independently tested operator resolution controls, including whether maker-checker is required, actor permissions, late-evidence race and audit trail. Current resolution is manual authorized action, not independent checker: `backend/src/Modules/Payments/RY.Payments/Infrastructure/ManualPaymentResolution.cs:19-94`. |
| P2 | Execute worker restart, stuck hold, commit-ambiguity and bounded retry recovery drills after .NET 10 and isolated PostgreSQL verification are available. See `docs/architecture/financial-concurrency.md:7-17`. |
