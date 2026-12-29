# 09 — Business Process Inventory

## Evidence notation

`Implemented` means a source path exists; `Partial` means the target journey lacks material steps; `Simulated` means local provider behavior; `Not tested` means this audit did not execute acceptance. No process below is declared commercially complete. Detailed financial sequence and recovery evidence is in `10-FINANCIAL-ARCHITECTURE-AUDIT.md`; baseline scope scenarios in `docs/audits/RY-BNPL-006-008-scope-matrix.md`.

## Critical process: checkout, purchase and accounting

```mermaid
sequenceDiagram
  actor Merchant
  actor Customer
  participant Orders
  participant Identity
  participant Credit
  participant Payments
  participant Lending
  participant Treasury
  participant Settlement
  participant Ledger
  Merchant->>Orders: Create invoice/order (scoped membership, idempotency)
  Orders-->>Customer: Opaque expiring checkout session
  Customer->>Identity: Authenticate / OTP (development provider today)
  Customer->>Orders: Load order and request checkout
  Orders->>Credit: Validate eligibility and reserve exact IRR
  Orders->>Payments: Create initial payment intent
  Payments-->>Customer: Local simulated outcome
  Payments->>Payments: Persist evidence; timeout remains unknown
  Orders->>Credit: Capture reservation after verified evidence
  Orders->>Lending: Open loan and immutable schedule
  Orders->>Treasury: Allocate funding
  Orders->>Settlement: Accrue merchant payable
  Orders->>Ledger: Post balanced journal with stable reference
  Orders->>Orders: Commit lifecycle and audit together
  Note over Customer,Ledger: No real PSP/bank is connected; runtime acceptance remains open
```

**Actors:** merchant operator, customer, Identity, Orders, Credit, Payments, Lending, Treasury, Settlement, Ledger, audit. **Preconditions:** active merchant/branch/terminal and agreement; customer identity/session; applicable product; facility/eligibility; exact amount; available funds; valid period/accounts. **Main flow:** scoped merchant order creation; customer auth; order detail/terms; reservation; upfront payment evidence if required; capture; loan/schedule; funding allocation; payable and balanced posting; persist confirmed order. **Alternatives/failures:** invalid/expired order, denied eligibility, insufficient limit/funding, duplicate command, provider fail, timeout/unknown, late success, worker crash, Ledger/DB failure, lost client acknowledgment. Preserve reservation during ambiguity, do not report success until outer transaction commits, and recover using stable idempotency/evidence. **State transitions:** Draft → Open → Checkout/Reserved → Payment Pending/Unknown/Failed → Confirming → Confirmed; cancellation/recovery paths are owner-specific. **Financial impact:** reservation then utilization, initial payment evidence, principal receivable, merchant payable/commission, funding allocation and balanced journal. **Status:** implemented with SIMULATED payment; verification NOT TESTED in this audit; readiness NOT READY.

## Critical process: installment repayment and credit restoration

```mermaid
sequenceDiagram
  actor Customer
  participant Lending
  participant Payments
  participant Credit
  participant Ledger
  Customer->>Lending: Select eligible installment(s), confirm exact quote
  Lending->>Payments: Create repayment intent with stable operation ID
  Payments-->>Customer: Local simulated payment outcome
  Payments->>Payments: Persist and validate exact evidence
  Lending->>Lending: Lock loan; allocate by defined order
  Lending->>Credit: Restore principal only after verified repayment
  Lending->>Ledger: Post repayment journal
  Lending->>Lending: Commit allocation, evidence consumption and status
  Note over Lending,Ledger: Unknown outcomes remain unresolved; no automatic blind retry
```

**Actors:** customer, Lending, Payments, Credit, Ledger, support/collections. **Preconditions:** customer owns loan; installment is open/eligible; exact quote and payment method available. **Main flow:** quote/consent, intent, evidence, loan lock, allocation, Credit restoration, Ledger posting, receipt and updated schedule. **Alternatives:** partial, multiple consecutive installments, early payoff, duplicate request, concurrent attempt, overpayment, failure/unknown, repayment after frozen facility, Ledger failure, lost acknowledgment. **Rules:** no credit restoration without verified consumed payment; principal allocation and rounding deterministic; closed/overdue state server-owned. **Status:** implemented/simulated; target receipt and all concurrency/recovery scenarios remain unverified.

## Critical process: cancellation/refund and merchant settlement

```mermaid
flowchart LR
  Request[Merchant/operator refund request] --> Scope[Authorize current merchant/branch and purchase]
  Scope --> Quote[Lock purchase; quote remaining/item eligibility]
  Quote --> Confirm[Confirm exact amount and idempotency key]
  Confirm --> Adjustment[Orders correction and immutable audit]
  Adjustment --> Lending[Lending principal correction / Credit restoration as applicable]
  Adjustment --> Payable[Settlement payable adjustment or customer cash payable]
  Payable --> Cash{Cash disbursement required?}
  Cash -->|No| Complete[Persist correction; show pending/complete state]
  Cash -->|Yes| Intent[Payment attempt + cash hold]
  Intent --> Evidence{Verified outcome?}
  Evidence -->|Success| Ledger[Ledger posting and consume evidence]
  Evidence -->|Failed| Retry[Authorized new attempt; retain obligation]
  Evidence -->|Unknown| Hold[Keep unresolved; inquire/reconcile, no blind retry]
  Ledger --> Complete
```

Refund adjustments and cash disbursement are separate effects. Merchant commission, already-settled payables, prior repayments and cumulative item allocation require explicit rules; exact eligibility is revalidated under lock. Settlement then claims payable rows, revalidates bank destination, uses distinct maker/checker, verifies payment evidence and posts once. Failed/unknown payout retains claim/hold until verified recovery. Current refund and payout paths are implemented around synthetic provider behavior; complete combinations, bank recovery and UI acceptance remain open.

## Process catalog for the 34 requested flows

| # | Process | Actors and modules | Preconditions / main flow | Failure and transition notes | Status / verification |
|---:|---|---|---|---|---|
| 1 | Individual registration | Customer, Identity, Customers | OTP/account creation → profile | delivery/ownership/replay limits; production provider absent | PARTIAL / NOT TESTED |
| 2 | Customer authentication | Customer, Identity | session, CSRF, customer scheme | throttling, expiry, logout and recovery | SIMULATED / NOT TESTED |
| 3 | Identity verification | Customer, KYC | eligible profile and consent → review | manual/dev decision is not external verification | SIMULATED / NOT TESTED |
| 4 | KYC document submission | Customer, Customers | supported image → private upload → submit | scan/storage/retention/access controls need production gates | PARTIAL / NOT TESTED |
| 5 | KYC review/follow-up | Reviewer, Customers, Audit | authorized queue and assignment → decision/request info | audit trail exists; external verification absent | PARTIAL / NOT TESTED |
| 6 | Credit application | Customer, Credit, Products, Risk | active product/eligibility preview → consent and submit | underwriting source and commercial policy not proven | PARTIAL / NOT TESTED |
| 7 | Credit decision | Risk, Credit, Backoffice | policy assessment → human/system decision | risk simulation and source signals; production model unknown | PARTIAL / NOT TESTED |
| 8 | Credit activation | Credit, Backoffice | approval and configured limit → facility | independent checker/production authority requirements need approval | PARTIAL / NOT TESTED |
| 9 | Merchant onboarding | Merchant, Merchants, Identity | entity, contract, branch, terminal, account review | settlement/payout details and KYC providers absent | PARTIAL / NOT TESTED |
| 10 | Merchant order creation | Merchant, Orders | active membership/branch/terminal → exact invoice/idempotency | duplicate or changed payload conflicts | IMPLEMENTED / NOT TESTED |
| 11 | Customer checkout | Gateway, Orders, Identity, Credit | valid session and customer → quote/consent | expired link, identity, eligibility and uncertainty handling | SIMULATED / NOT TESTED |
| 12 | Credit reservation | Credit, Orders | active facility/product and sufficient capacity | concurrent lock/idempotency source evidence | IMPLEMENTED / BLOCKED (tests not run) |
| 13 | Down payment | Payments, Orders | server exact amount → intent/evidence | local provider only; ambiguous result must stay unknown | SIMULATED / NOT TESTED |
| 14 | Purchase confirmation | Orders, Credit, Lending, Treasury, Settlement, Ledger | verified evidence/zero-upfront allowed path → local transaction | commit ambiguity and provider late success recovery | SIMULATED / NOT TESTED |
| 15 | Loan origination | Lending, Products | confirmed purchase and immutable terms | contract signature/legal form absent | PARTIAL / NOT TESTED |
| 16 | Installment generation | Lending | versioned terms, rounding/date policy | product variety and Jalali edge cases need verification | IMPLEMENTED / NOT TESTED |
| 17 | Merchant settlement | Settlement, Payments, Ledger | accrued payable, destination and approved batch | local payout; unknown payout retains holds | SIMULATED / NOT TESTED |
| 18 | Installment repayment | Lending, Payments, Credit, Ledger | eligible loan/quote | provider simulated; concurrency/recovery tests pending | SIMULATED / NOT TESTED |
| 19 | Credit restoration | Credit, Lending | verified repayment evidence and applied principal | no restoration before evidence/commit | IMPLEMENTED / NOT TESTED |
| 20 | Purchase cancellation | Orders, Credit, Payments | authorized pre-confirmation state | late receipt and consumed reservation cases | PARTIAL / NOT TESTED |
| 21 | Full refund | Orders, Lending, Credit, Settlement, Payments, Ledger | remaining refundable amount | after settlement/repayment variants need acceptance | PARTIAL / NOT TESTED |
| 22 | Partial refund | Same owners as full refund | locked amount/item quote | cumulative rounding and item quantities | PARTIAL / NOT TESTED |
| 23 | Payment failure recovery | Payments, Orders, operators | persisted intent/attempt | unknown vs terminal failure; inquiry/manual resolution; not real provider | SIMULATED / NOT TESTED |
| 24 | Overdue detection | Collections, Lending, Notifications | due schedule and business date | repeated worker, bucket logic and policy need tests | PARTIAL / NOT TESTED |
| 25 | Collection management | Collections, Backoffice | overdue case | case/contact/follow-up exists; no external outreach or restriction policy | PARTIAL / NOT TESTED |
| 26 | Treasury funding allocation | Treasury, Payments, Ledger, Orders | approved source and capacity | local evidence only; cost/liquidity incomplete | SIMULATED / NOT TESTED |
| 27 | Bank reconciliation | Reconciliation, Payments, Settlement, Treasury, Ledger | bounded statement file | operator-driven matching; no bank feed or complete transaction map | PARTIAL / NOT TESTED |
| 28 | Organization onboarding | Organizations, Identity, Audit | organization/contract/program | corporate legal/KYB/guarantee controls unknown | PARTIAL / NOT TESTED |
| 29 | Employee credit allocation | Organizations, Credit, Customers | active employment/program and approved policy | corporate limit allocation and employer settlement rules need design | PARTIAL / NOT TESTED |
| 30 | Corporate guarantee/repayment | Organizations, Lending, Payments | executed agreement and funding | target capability; not implemented/approved | NOT IMPLEMENTED / NOT TESTED |
| 31 | In-store credit purchase | Merchant POS/Gateway, Orders, Credit | cashier auth, terminal and customer | dedicated POS app/workflow not found | NOT IMPLEMENTED / NOT TESTED |
| 32 | Funding partner reporting | Treasury, Reporting | facility/commitment and permissions | external partner workspace and reports absent | NOT IMPLEMENTED / NOT TESTED |
| 33 | Merchant API integration | Orders, Identity/Integration | scoped credentials and signed webhooks | local controlled receiver only; external delivery absent | PARTIAL / NOT TESTED |
| 34 | Support/dispute resolution | CRM/Support, Audit, owners | authenticated case and evidence | dedicated CRM/dispute workflow absent | NOT IMPLEMENTED / NOT TESTED |

## Shared preconditions, state and financial controls

Authenticate first; resolve relationship scope on every operation; check permission and current state; validate exact IRR and a stable idempotency key; use owner locks/constraints; keep audit in the local transaction; create explicit pending/unknown states; never report remote success without evidence; permit correction through source owners; require independent approval where defined; reconcile external evidence before release. Product, KYC, payment, contract, delinquency and accounting rules require owner approval where called out in `23-OPEN-DECISIONS.md`.
