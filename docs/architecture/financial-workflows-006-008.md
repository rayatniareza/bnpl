# RY-BNPL-006–008 Development Financial Workflows

> **Status: development-only and not deployment-ready.** This document describes the local synthetic-provider implementation. It does not authorize real provider traffic, real bank instructions, external callbacks or production financial accounting.

## Ownership and boundary

- Orders owns checkout, cancellation, refund selection and order history. Payments owns payment intents, provider attempts, immutable evidence, consumption and operational payment resolutions. Lending owns loans, installments and repayments. Credit owns facility positions and reservation/capture/restoration ledgers. Settlement owns merchant payable claims and payout batches. Treasury owns funding sources, commitments, allocation and transfers. Ledger alone owns journals, balances and operating-cash holds. Reconciliation owns statement imports and discrepancy case history. Collections owns overdue cases, assignment, contacts, promises and follow-up dates. Notifications owns the private transactional inbox.
- Modules exchange published contracts and opaque IDs. No module reads or writes another module's schema in production application code. The HTTP surface authenticates and validates; provider evidence and trusted financial transitions are consumed by scoped development workers.
- All money is signed checked integer IRR. Browser/wire amounts remain decimal strings; no floating-point accounting. Business dates are Asia/Tehran dates, while persisted activity times are UTC instants.

## API and permission inventory

| Capability | Route (base paths shown) | Required permission | Notes |
|---|---|---|---|
| Merchant order create/list/read/cancel/refund | `POST/GET /api/v1/merchant/orders`, `POST /{orderId}/cancel`, `POST/GET /{orderId}/refunds` | `Merchant` plus current merchant/branch membership and operation permission | Requests remain scoped to server-resolved merchant, branch, terminal and customer. Existing amount-based refund input remains valid. Item refund input is `{items:[{productReference,quantity}]}`; the amount, if also sent, must match the computed item amount exactly. |
| Merchant refund cash attempt history | `GET /api/v1/merchant/orders/{orderId}/refunds/{refundId}/attempts?merchantId=…` | `Merchant`, `payments.read` plus current branch scope | Exposes attempt number, intent ID, synthetic mode, status, reason and UTC timestamps; no provider credentials. |
| Payment inquiry and local deposits | `/api/v1/admin/payments` | `payments.read`, `payments.inquire`, `payments.deposit` | Synthetic development-only operations. |
| Resolve an unknown payment | `POST /api/v1/admin/payments/{id}/resolve`; list at `GET /api/v1/admin/payments/resolutions` | `payments.resolve` | Requires an `Idempotency-Key`, outcome `Succeeded` or `Failed`, and a reason. HTTP persists the decision only; a scoped worker applies it. A late provider result wins if it arrives first. Synthetic success evidence is marked `RY-OPS`. |
| Retry terminally failed cash refund | `POST /api/v1/admin/orders/refunds/{id}/retry-cash` | `payments.refund.retry` | Requires a new `Idempotency-Key`, a bounded reason and a development-only synthetic outcome. It retries the existing customer payable using a new Payment business ID and intent; it does not create another refund correction. |
| Payout batches | `/api/v1/admin/settlement/batches` | `settlement.read`, `settlement.prepare`, `settlement.approve` | Approval is maker-checker separated; execution revalidates the bank destination and payable claim. |
| Treasury sources and transfers | `/api/v1/admin/treasury/sources`, `/transfers` | `treasury.read`, `treasury.prepare`, `treasury.approve` | Receipts/repayments are development simulation. Commitments are not operating cash until verified receipt evidence posts. |
| Statement import and controls | `/api/v1/admin/reconciliation` | `reconciliation.review` | CSV preview/confirm, XLSX preview, controls and unmatched evidence. Two-column CSV means implicit IRR for compatibility; three-column CSV must specify `Currency=IRR`. |
| Discrepancy investigation | `/statements/{id}/rows/{rowNumber}/investigate`, `/resolve`, `/history`, `/cases` | `reconciliation.resolve` (also inherits group review) | Resolution is auditable metadata only. It never writes a balancing journal or changes source evidence. |
| Active operating-cash holds | `GET /api/v1/admin/finance/cash-holds?page=1` | `finance.reports.read` | Bounded, oldest-first view of unresolved active holds. Only the matching verified journal consumes a hold; age never releases it. |
| Collections desk | `/api/v1/admin/collections/cases` | `collections.read`, `collections.manage` | Includes case/history review and operator updates. It does not directly edit installment due dates or Credit facilities. |

Example synthetic item refund (merchant access token, correct merchant scope and a unique request key):

```http
POST /api/v1/merchant/orders/{orderId}/refunds?merchantId={merchantId}
Idempotency-Key: refund-return-2026-01
Content-Type: application/json

{"reason":"Returned item","items":[{"productReference":"SKU-A","quantity":2}],"simulation":"success"}
```

Example authorized unknown-outcome request (the HTTP transaction persists only this request):

```http
POST /api/v1/admin/payments/{intentId}/resolve
Idempotency-Key: resolve-terminal-outcome-1
Content-Type: application/json

{"outcome":"Succeeded","reason":"Synthetic verified provider inquiry"}
```

The initial response is `status: Requested`; inspect the resolution list and payment intent, then allow the Payments worker to apply the decision. Purchase/repayment/refund workers separately consume the resulting evidence and post their own balanced journal.

## State and recovery rules

### Orders, reservation and payment

- Order cancellation is allowed before a reservation exists. Once reserved, the cancellation transition is coordinated with Credit release and remains idempotent. Reservation expiry is a worker action; an unresolved or unknown provider result protects the reservation until evidence or authorized resolution is available.
- Payment intent statuses are `Pending`, `Succeeded`, `Failed`, `Cancelled`, and `PendingResolution`. Provider attempts are append-only and ordered by per-intent `SequenceNumber`. Evidence is persisted before downstream financial application and is consumed at most once after exact purpose, business ID, party, amount and provider reference verification.
- A permanently unknown outcome is not guessed. A separately authorized operator decision is durably requested with an idempotency key and reason. A worker applies it as a new immutable `RY-OPS` provider attempt and status transition. If real/provider evidence wins before application, the manual request becomes `Superseded`; the worker does not overwrite that evidence.
- Crash recovery: inspect `/api/v1/admin/payments?status=PendingResolution`, `GET /api/v1/admin/payments/resolutions?status=Requested`, and module status endpoints. Restart workers without deleting data. Re-run the owning worker; duplicate execution must be idempotent.

### Refund and cash retry

- Refund correction is distinct from cash disbursement. Item quantities are reserved under the purchase row lock; per-line refund amounts use cumulative integer allocation `floor(lineTotal * cumulativeQuantity / originalQuantity)` so the final unit consumes all remaining line value without over-refund. Amount-only and item-based claims cannot be mixed because a prior amount claim has no safe item allocation.
- Commission reversals use cumulative proportional rounding. Principal restoration, merchant payable reduction/receivable, customer payable, correction journal, notifications and audit are committed in the local transaction. A cash refund creates an immutable payment attempt; a failed/unknown disbursement preserves the customer payable.
- Each cash payment attempt has its own payment business ID and an attempt-scoped Ledger hold reference. A terminal verified failure releases only that attempt's hold. An authorized retry creates a new intent and new hold, preserving prior failure history. A successful result is first persisted as payment evidence, then consumed and posted once; the hold is consumed atomically with the cash journal.
- Active holds can be discovered through `/api/v1/admin/finance/cash-holds`; do not release one based on age. For a failed cash attempt, inspect the merchant-visible attempt history, verify the terminal `Failed` result, and use the authorized retry route only for the existing payable.

### Settlement and treasury

- Payout status stays unresolved until the provider result is verified. Payable claims and cash holds remain reserved while outcome is unknown. A distinct authorized approver is required; the approved bank account ID/version is checked again before dispatch. Late success is applied once; late failure releases only its own hold.
- Treasury sources have effective dates, type, ceiling and approved synthetic agreements. Funding transfer requests require a different approver; commitments do not increase bank-cash balance. Only verified receipts post `1110` against internal capital (`3110`) or partner liability (`2140`). Repayment reduces the matching liability under a cash hold.
- Configured allocation modes are internal-first, external-first, 40/60, and explicit source allocation. Funding allocation and facility/customer locks serialize against concurrent purchases. Insufficient verified funding fails closed.

### Reconciliation and collections

- Statement preview enforces bounded file size and rows, exact headers/references, positive integer IRR amounts, duplicate detection and unsupported currencies. CSV's legacy two-column header is retained and means IRR; explicit three-column files accept only `IRR`. XLSX accepts one visible `Statement` worksheet, bounded expansion and rows, and rejects formulas, links, extra sheets and unsafe structure. Preview is idempotent by digest; confirmation is idempotent and stores matching results.
- Confirmed mismatch, missing evidence, duplicate or unapplied rows remain discrepancies. Investigation and resolution add actor, reason, note and UTC history; they do not mutate a statement, provider evidence or Ledger. An unresolved row remains visible in statement results; open cases are listed by status.
- Existing controls compare six module totals in a repeatable-read snapshot. The same response now adds Credit-owned transaction movement/draw/reservation integrity findings and organization/program facility position totals. These additional totals are read-only and use the public Credit reconciliation contract. They do not yet constitute a transaction-by-transaction mapping of each Credit movement to a Ledger journal; Credit movements are not all cash posting events.
- Collections scan overdue installments in bounded batches, use stable case identity per installment, retain contact and promise/follow-up history, and publish local inbox reminders idempotently. Case closure follows the Lending due-principal query, not an operator-edited due date.

## Ledger mapping and hold invariants

| Event | Debit | Credit |
|---|---|---|
| Purchase confirmation | `1210` customer receivable for financed principal; `1120` PSP clearing for initial payment | `2110` merchant payable for net; `2220` deferred commission |
| PSP bank deposit | `1110` operating cash | `1120` PSP clearing |
| Customer repayment | `1110` operating cash | `1210` customer receivable |
| Verified merchant payout | `2110` merchant payable | `1110` operating cash |
| Refund correction | `2110` payable reduction or `1220` merchant receivable; `2220` proportional fee reversal | `1210` restored customer principal and/or `2120` customer payable |
| Customer refund cash | `2120` customer payable | `1110` operating cash |
| Verified funding receipt | `1110` operating cash | `3110` internal capital or `2140` partner liability |
| Verified funding repayment | `2140` partner liability | `1110` operating cash |

Ledger serializes all operating-cash outflows under its posting lock. If any active hold exists, an unrelated manual posting or payout/refund/funding repayment cannot spend the reserved amount. A matching outbound journal must match its own active hold's amount and source reference; Ledger consumes the hold atomically with the journal. Provider I/O never runs under that financial transaction. Journal facts are immutable; correction is a new event.

## Migration and safe operations

- Current stage migration counts, including the additive 006-008 development work, are asserted by `PostgresTests`: Payments 3, Orders 5, Lending 3, Settlement 2, Treasury 1, Reconciliation 2, Collections 1, Notifications 1, Ledger 2. Other module histories are listed in the same test. The most recent additive changes are Orders `RefundLineItems` and `RefundCashAttempts`, Reconciliation `StatementDiscrepancyCases`, and Payments `ManualPaymentResolution`.
- The refund-attempt migration backfills one attempt for existing in-flight cash refunds; the payment-attempt migration preserves earlier provider attempts as sequence 1. Run reviewed module migrations only against the isolated verification project for tests; never against the original development/live volume.
- Recovery steps: (1) stop dispatching the affected workflow, not the database; (2) inspect persisted intent/evidence, attempt/resolution and active-hold records; (3) preserve provider reference and financial evidence; (4) use the owning module's authorized inquiry/recovery transition; (5) rerun the worker; (6) run Ledger integrity and reconciliation controls. Never make a balancing journal to hide a discrepancy.

## Known limitations and completion gates

- Every provider, deposit, payout and funding result here is synthetic and development-only. No external financial service, webhook destination or messaging service is configured.
- Credit restriction and automatic release policy for Collections remains unresolved: repository docs and Credit public contracts contain no approved delinquency-to-restriction threshold or release rule. Collections does not mutate Credit directly. A Credit-owned public policy/command and tests are required before this item can be called complete; do not invent a customer restriction rule.
- Organization/program exposure snapshots and Credit movement integrity are included in the Reconciliation controls response. An isolated PostgreSQL race verifies the Credit contract against two persisted organization-scoped facilities and synthetic eligibility facts. Organization-scoped purchases are not covered by the integrated HTTP golden path.
- The complete backend regression has not yet been rerun after the new additive migrations and workflows. The latest historical full run passed architecture 7/7, PostgreSQL integration 102/102, unit 152/152 and frontend checks; its 46 Playwright launches failed because pinned Chromium was absent. Focused new PostgreSQL tests have since passed, but they are not the final regression counts.
- Full UI implementation and browser acceptance are explicitly deferred to the next assignment. Preserve existing frontend source, dependencies and browser tests; only run compatibility checks for this assignment.
