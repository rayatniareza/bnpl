# RY-BNPL-005: Engineering Report

## Delivery

Products, Risk and Credit are implemented as independent modules. The development stack exposes the Customer credit flow and Backoffice catalog, risk, application and facility operations. On 2026-12-21 the full Windows regression gate passed in one uninterrupted execution with 356 tests and no failures or skips.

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

Against a 500,000,000 IRR program ceiling with 450,000,000 already reserved, exactly one of two concurrent 40,000,000 IRR requests succeeded. Final exposure was 490,000,000 IRR. Corporate suspension left personal capacity usable for the same customer. Freeze and limit-decrease races preserved valid positions, and an unrelated customer could reserve while a different customer lock was held.

Fifty identical requests committed once. Twenty independent requests of 10,000,000 IRR against 50,000,000 IRR yielded five reservations. Tests covered competing terminal operations, duplicate principal restoration, restart expiry, rollback and lost-acknowledgement replay. Routine credit operations left the isolated Ledger journal, line and balance snapshots unchanged. Chrome ran the Ledger integrity check before and after an API restart; the latest persisted result was valid. No new accounting policy was introduced.

## Validation Evidence

`PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` ran through Git Bash on Windows with .NET SDK 10.0.405, Node 24.18.1, pnpm 10.28.2 and Docker Engine 29.6.2. Only the final run is counted. Locked restore, neutral generator, Release build (0 warnings and errors), strict TypeScript, ESLint and all four production builds passed. Chrome completed 45 cases in 9.8 minutes, including workflows A-G and prior regressions.

| Suite | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Backend unit | 146 | 0 | 0 |
| Architecture | 7 | 0 | 0 |
| PostgreSQL and API | 79 | 0 | 0 |
| Frontend unit | 79 | 0 | 0 |
| Playwright | 45 | 0 | 0 |
| Total | 356 | 0 | 0 |

TRX evidence is under `backend/tests/*/TestResults/` (11:11:06, 11:11:11 and 11:12:22 local time). Windows changes enforce LF for Bash, launch the CLI through Git Bash, and make unmatched production build filters fail. Tests distinguish authenticated and anonymous navigation, wait for refreshed membership data and isolate the Excel operator without changing rate limits.

Earlier fixes:
- The adjustment defect was reproduced against the live stack: localized explanations were first rejected as ASCII identifiers, then rejected by Audit when passed as codes. Credit now stores the explanation and sends a stable machine code to Audit. The passing combined Chrome run covered both authorized operators and the audit records.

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

All six responded HTTP 200 after the regression restart checks. All six required containers remain healthy. PostgreSQL is bound to `127.0.0.1:5432` on this Windows machine. The Windows environment initialized its own named volume, not a copy of the Mac database. The pinned PostgreSQL and Node digests resolved through the configured registry mirror.

## Owner Walkthrough

1. If roles or a local administrator need provisioning, run `./scripts/create-dev-admin.sh ry.owner` and use the hidden password prompt. Sign in to Backoffice. Create a CreditOfficer and a separate CreditApprover, each with a unique temporary password. Change passwords at first login.
2. Sign in to Customer with a synthetic development-verified profile. On Credit, choose the Individual four-installment product, enter a valid IRR request and accept the development terms. For corporate credit choose a confirmed membership under an eligible program.
3. In Backoffice open Applications, assign the case and inspect its assessment. As CreditApprover approve within limits and activate. Return to Customer to inspect the separate facility and its actual spendable amount.
4. As CreditOfficer request a limit adjustment and enter a reason. Approve with the second identity. Freeze and reactivate using the appropriate permission, and compare raw versus spendable capacity.
5. In Products or Risk, prepare a replacement version and use a distinct approver. Close the prior version's approval window or retire it before activating an overlapping successor. Historical assessments preserve their original references.

## Outstanding Acceptance And Phase 006

Ready for development review, not production underwriting. Transactional version reads use shared PostgreSQL locks. Dedicated races for simultaneous policy edits and duplicate customer applications are not separately evidenced by this run. Payment and repayment adapters deliberately fail closed. Tasks 006 and 007 must supply authoritative, deduplicated evidence and explicit transaction or recovery orchestration before commercial capture or restoration. No real payment, credit bureau, lending schedule, collection or payout is implemented. Phase 006 has not started.
