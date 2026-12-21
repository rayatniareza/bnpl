# RY-BNPL-005: Engineering Report

## Delivery

Products, Risk and Credit are implemented as independent modules. The development stack exposes the Customer credit flow and Backoffice catalog, risk, application and facility operations. The isolated backend and targeted Chrome runs verify the core workflows. A clean uninterrupted regression result is required for acceptance; the last completed attempt did not reach the browser suite.

Products stores versioned eligibility and purchase terms. The seeded Individual and Corporate four-installment products use a 25% upfront payment; Pay Later and Pay in Two start in Draft. Preview is illustrative. Risk applies typed, ordered rules to persisted versioned facts; missing critical evidence is not favorable. Simulations do not allocate credit. Applications pin accepted terms, persist assessment and review outcomes, and revalidate eligibility before approval. Activation is unique per application. Material limit adjustments require a second identity. Capacity uses integer IRR and a separate movement journal.

## Data And Consistency

| Schema | Migration |
|---|---|
| `products` | `20261220195000_InitialProducts` |
| `risk` | `20261220195000_InitialRisk` |
| `credit` | `20261220203837_InitialCredit` |

The migrations applied on the existing local database and were reapplied. Each schema has one history row. No volume was reset. Credit serializes affected customer, organization and facility resources with PostgreSQL transaction-scoped locks rather than using the Ledger lock. Program exposure counts reserved plus utilized principal; employee and customer allocation ceilings constrain commitments separately. Projection, movement, audit and retry outcome commit together. Operation fingerprints check replays, and unique business references prevent deduplication bypass through different request keys. See [Credit](../modules/credit.md) and [Exposure](../architecture/credit-exposure.md).

## Measured Outcomes

Isolated PostgreSQL assertions covered a 200,000,000 IRR facility, reservation of 60,000,000 IRR, capture moving that amount from reserved to utilized, restoration of 20,000,000 IRR, and a 30,000,000 IRR block. At freeze, raw capacity remained 130,000,000 IRR and spendable capacity was zero. In the non-revolving case, a 100,000,000 IRR facility drew 60,000,000 IRR and repaid 30,000,000 IRR, leaving 30,000,000 IRR utilized and 40,000,000 IRR of original draw capacity. An insufficient-capacity request did not change the stored projection or movement history.

The integration run tested fifty identical requests, independent reservations against insufficient capacity, concurrent terminal operations, repeated principal restoration, restart expiry, rollback and lost-acknowledgement replay. Routine credit capacity operations left the isolated Ledger snapshot unchanged. The last stored development Ledger integrity result was valid; that database query does not substitute for a fresh integrity run. No new credit-based accounting posting policy was introduced.

## Validation Evidence

- An uninterrupted attempt passed locked restore, neutral generator compilation, Release build with zero warnings and errors, 146 backend unit tests, 7 architecture tests and 74 PostgreSQL integration tests, with no failures or skips in those suites. TypeScript and ESLint passed in the same attempt. The shell's 20-minute limit interrupted Vitest before the full gate completed. An earlier attempt failed during Testcontainers image parsing under host contention; the later run passed initialization without bypassing those checks.
- The targeted credit browser suite passed the KYC blocker, rejection confidentiality and versioning cases on one run. After correcting the combined fixture and Persian reason handling, the remaining combined individual, corporate, dual-control, freeze and reactivation case passed on a focused rerun. These are separate runs, not a clean full regression result.
- The adjustment defect was reproduced against the live stack: localized explanations were first rejected as ASCII identifiers, then rejected by Audit when passed as codes. Credit now stores the explanation and sends a stable machine code to Audit. The passing combined Chrome run covered both authorized operators and the audit records.
- A separate Backoffice build and 35 Backoffice unit tests passed. A standalone four-app build attempt was interrupted by host wall time. The final gate must verify all four production builds together.

Representative Chrome evidence is under [RY-BNPL-005 screenshots](../../artifacts/screenshots/RY-BNPL-005/), including `a-individual-credit-390.png`, `a-risk-review-1440.png`, `b-corporate-credit-390.png`, `e-adjusted-limit-1440.png`, `f-frozen-credit-390.png` and `g-product-versions-1440.png`.

## Running Applications

| Surface | Verified URL |
|---|---|
| Customer credit | http://localhost:5173/credit |
| Merchant | http://localhost:5174/login |
| Gateway | http://localhost:5175/checkout/invalid |
| Backoffice applications | http://localhost:5176/applications |
| Swagger | http://localhost:8080/swagger/index.html |
| API readiness | http://localhost:8080/health/ready |

All six responded HTTP 200 after deployment. Docker's initial frontend replacement failed; `docker compose up -d --wait` recovered without removing persistent volumes. The existing services remain running.

## Owner Walkthrough

1. If roles or a local administrator need provisioning, run `./scripts/create-dev-admin.sh ry.owner` and use the hidden password prompt. Sign in to Backoffice. Create a CreditOfficer and a separate CreditApprover, each with a unique temporary password. Change passwords at first login.
2. Sign in to Customer with a synthetic development-verified profile. On Credit, choose the Individual four-installment product, enter a valid IRR request and accept the development terms. For corporate credit choose a confirmed membership under an eligible program.
3. In Backoffice open Applications, assign the case and inspect its assessment. As CreditApprover approve within limits and activate. Return to Customer to inspect the separate facility and its actual spendable amount.
4. As CreditOfficer request a limit adjustment and enter a reason. Approve with the second identity. Freeze and reactivate using the appropriate permission, and compare raw versus spendable capacity.
5. In Products or Risk, prepare a replacement version and use a distinct approver. Close the prior version's approval window or retire it before activating an overlapping successor. Historical assessments preserve their original references.

## Outstanding Acceptance And Phase 006

Do not treat this as production underwriting or as Phase 006 readiness. The complete uninterrupted regression outcome, isolated 450,000,000-to-490,000,000 IRR corporate program contention case, and independent-scope, freeze and limit-decrease race coverage must be verified before closing acceptance. Product eligibility is rechecked on mutations, but concurrent product and policy changes still need explicit race coverage and a verified transaction guard strategy across module boundaries. Payment and repayment evidence adapters deliberately fail closed in the running stack. Tasks 006 and 007 must supply authoritative, deduplicated evidence and explicit transaction or recovery orchestration before enabling commercial capture or restoration. No real payment, credit bureau, lending schedule, collection or payout is implemented. Phase 006 has not started.
