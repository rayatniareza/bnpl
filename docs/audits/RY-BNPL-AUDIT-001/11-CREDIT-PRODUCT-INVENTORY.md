# RY-BNPL-AUDIT-001: Credit and Product Inventory

## Status convention

The audit task supplies the nine product IDs and names below. No detailed authored acceptance criteria for those products were found in repository documentation. Candidate statuses describe source evidence only and do not establish an approved product, pricing decision, eligibility policy, or release acceptance.

| Status dimension | Meaning |
|---|---|
| Operational | These financial product and credit workflows are development-only; no running local Compose services were observed. |
| Implementation | Product, Risk, Credit and checkout-related source exists as detailed below. |
| Verification | Financial test execution was blocked before test startup because required .NET SDK 10.0.405 was unavailable. |
| Readiness | Not production-ready; product/business/finance approval and real integration are not evidenced. |

## Product inventory

The following IDs and names are the Product Owner's candidate product list from the audit task. They are preserved exactly; they are not approvals to build or launch.

| ID | Product | Candidate status | Key evidence and missing requirements |
|---|---|---|---|
| PRD-01 | Pay in 4 | **PARTIALLY_IMPLEMENTED / NOT_VERIFIED** | Product terms, schedule arithmetic and loan servicing source exist, but no authoritative evidence ties an approved Pay in 4 product version to end-to-end purchase eligibility and accounting. Verify down payment, exact four dates/rounding, fees, funding, contract and refund treatment. |
| PRD-02 | Corporate Pay in 4 | **PARTIALLY_IMPLEMENTED / NOT_VERIFIED** | Organization/program and employee links exist, but corporate facility, guarantee, eligibility, employer repayment and integrated journey are not complete/evidenced. |
| PRD-03 | Monthly Credit | **UNKNOWN / NOT VERIFIED** | The product model is versioned, but no requirement-to-source mapping establishes this distinct product's revolving/non-revolving semantics, monthly minimum, limit restoration, pricing or collections. |
| PRD-04 | Corporate Welfare Credit | **PARTIALLY_IMPLEMENTED / NOT VERIFIED** | Corporate programs and organization records exist. Employer subsidy, employee entitlement, funding, expiry, payroll and accounting treatment require approved design. |
| PRD-05 | Pay in 2 | **PARTIALLY_IMPLEMENTED / NOT VERIFIED** | Shared schedule engine may represent a two-installment term; there is no verified product-specific configuration, contract and purchase acceptance evidence. |
| PRD-06 | Payroll Deduction Credit | **NOT IMPLEMENTED / NOT VERIFIED** | Employee import is not payroll integration. No verified payroll authorization, deduction instruction, employer reconciliation, job-change/termination, failed deduction or dispute lifecycle was found. |
| PRD-07 | Long-Term Installment Financing | **NOT IMPLEMENTED / NOT VERIFIED** | No approved long-term pricing, disclosures, affordability, contract, schedule, servicing, funding or accounting treatment is evidenced. |
| PRD-08 | Secured Credit | **NOT IMPLEMENTED / NOT VERIFIED** | No collateral/pledge, valuation, perfection, custody, release, enforcement or secured exposure lifecycle was found. |
| PRD-09 | Revolving Credit | **PARTIALLY_IMPLEMENTED / NOT VERIFIED** | Credit limits/utilization and principal restoration exist, but restoration is not proof of approved revolving terms. Need approved replenishment triggers, fees, delinquency, expiry and accounting behavior. |

These product IDs and labels are provided by the audit requester. Their mapping to current source remains provisional. They must not be used to approve or change product behavior.

## Cross-product configuration and lifecycle assessment

| Dimension | Current source evidence | Commercial gap / acceptance requirement |
|---|---|---|
| Eligibility rules | Products owns versioned terms/restrictions; Credit and Risk expose eligibility/application paths. | Product-specific approved rules, data source, reason codes, adverse/fairness controls and re-evaluation behavior are not established. |
| Credit limits | Credit facilities, reservations, utilization, movement and adjustment source exists. | Per-product/person/organization limits and aggregate exposure ceilings require approved policy and concurrency acceptance. |
| Installments | Lending has schedule generation and repayment allocation; product terms are consumed by workflow. | Exact schedules/counts, due-date anchors, holiday/business-calendar rules, rounding and fees for each target product need acceptance. |
| Down payment | Checkout computes immediate payment and financed principal; payment is simulated. | Per-product minimum/maximum/zero-down policy and provider-settlement treatment are unapproved. |
| Repayment schedule | Loan and installment lifecycle exists. | Monthly, payroll, long-term and corporate schedule semantics are not proven by a shared short-term schedule. |
| Funding source | Treasury records funding sources and allocations. | Product-to-funding compatibility, facility restrictions, cost-of-funds and liquidity treatment are not defined. |
| Risk ownership | Risk policy and assessment evidence exist. | Who bears credit loss for operator-funded, partner-funded, employer-guaranteed or secured products is a Product/Finance decision. |
| Merchant eligibility | Merchant operational directory and checkout eligibility checks exist. | Product/merchant/category/terminal eligibility rules and exclusion process need approval and test. |
| Credit restoration | Lending repayment/refund paths call Credit restoration under verified local evidence. | Revolving restoration, payroll failure, refund after settlement, write-off and secured recovery semantics must be product-specific and tested. |
| Delinquency | Collections detects due/overdue cases and tracks follow-up. | Buckets, grace, restrict/release, fees/penalties, contact and write-off policy are explicitly unresolved. |
| Refund behavior | Orders refund correction, item allocation and cash obligation exist. | Product-specific refund before/after repayment/settlement, partial refunds and non-revolving/revolving restoration need scenarios. |
| Accounting | Ledger supports immutable balanced postings and reversal. | Product/accounting owner has not approved journal mapping, revenue recognition, commission, funding cost or corporate guarantee accounting. |
| Contract | Lending stores loan terms/schedule; merchant agreements exist. | Customer contract form, disclosures, evidence/consent and signature enforceability require counsel and product review. |

### Product-specific disposition

| Product | Eligibility / limit | Installment / down payment / repayment | Funding / risk ownership / merchant scope | Restoration / delinquency / refund | Accounting / contract | Shared core reuse assessment |
|---|---|---|---|---|---|---|
| PRD-01 Pay in 4 | Generic source; product-specific rules unverified | Short schedule likely reusable; exact 4-count and down payment unverified | Not approved | Common correction paths exist; Pay in 4 recovery unverified | Not approved | Candidate for shared engine; no end-to-end product acceptance |
| PRD-02 Corporate Pay in 4 | Organization links exist; employee eligibility and aggregate limits incomplete | Short schedule may be reusable; employer repayment unknown | Guarantee/funding and merchant policy unknown | Employer default/termination/refunds undefined | Corporate contract and entries unapproved | Reuse only after organization liability and scope design |
| PRD-03 Monthly Credit | Monthly eligibility/limit semantics unknown | Schedule/revolving/statement cycle unknown | Funding and risk ownership unknown | Restoration and delinquency rules unknown | Fees/contract unknown | Do not assume fit; requires product model review |
| PRD-04 Corporate Welfare Credit | Program records exist; subsidy/employee limit unverified | Payroll/monthly schedule unknown | Employer contribution and source unknown | Expiry, return-to-work and refund rules unknown | Subsidy accounting/contract unknown | Shared facility primitives may apply; lifecycle needs design |
| PRD-05 Pay in 2 | Generic eligibility/limit possible, unverified | Generic schedule may represent two installments; down payment unknown | Unknown | Not tested | Not approved | Candidate config-only variation if acceptance validates no duplicated engine |
| PRD-06 Payroll Deduction Credit | Employee import only; no payroll eligibility | Deduction cycle/instruction absent | Employer role and risk bearer unknown | Failed/partial deduction and employment change absent | Payroll mandate/contract/accounting unknown | Requires payroll integration; not a schedule-only variation |
| PRD-07 Long-Term Installment Financing | Affordability/limit policy absent | Long-term pricing/amortization and down payment absent | Funding tenor/risk allocation unknown | Collections, early settlement, default recovery absent | Disclosures, pricing and signed contract absent | Material lending engine/product design required |
| PRD-08 Secured Credit | Collateral valuation/limit absent | Term and repayment model absent | Custody/ownership/security interest absent | Perfection, release and enforcement absent | Legal and accounting treatment absent | New collateral lifecycle; do not model as a generic flag |
| PRD-09 Revolving Credit | Facility capacity exists; revolving eligibility unknown | Draw/statement/minimum payment cycle unknown | Funding/risk and merchant scope unknown | Restoration exists for verified principal, but revolving terms and delinquency unknown | Fee/revenue/contract treatment unapproved | Reuse capacity engine only after lifecycle/statement design |

Source reuse does not mean all product variants can be switched on by configuration. Product 01 and 05 may prove the closest schedule variations; products involving corporate liability, payroll, collateral, long tenor or revolving statement cycles require explicit domain design before claiming one shared engine is sufficient.

## Credit and product model notes

- `docs/architecture/module-catalog.md:15-17` assigns versioned product definitions to Products, application/limits/reservations/utilization to Credit, and immutable recommendation evidence to Risk. Credit must not post journals or read Orders tables.
- Credit reservation checks current facility/product facts, computes upfront amount and financed principal using integer arithmetic, and rejects insufficient headroom. It persists a movement and concurrency version with its operation outcome: `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityReservations.cs:31-61`; `CapacityEngine.cs:74-132`.
- Capture transitions reserved principal to utilized and consumed amounts and demands verified payment where upfront amount is positive. Unknown payment stays pending rather than capturing/releasing: `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacitySettlement.cs:9-65`.
- Draw restoration/reversal is separately verified by Lending and bounded by remaining draw principal/utilization: `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacitySettlement.cs:91-117`.
- Product eligibility and risk simulation are development workflows. Do not equate development approval or an eligible recommendation with external verification or credit eligibility: `docs/architecture/module-catalog.md:15-17`; `backend/src/Modules/Risk/RY.Risk/Contracts/RiskAssessment.cs:51-52`.
- No product pricing approval, customer credit policy sign-off, real bureau connection, or production eligibility policy is established by this inventory.

## Remediation priorities

| Priority | Candidate remediation / evidence gate |
|---|---|
| P0 | Define detailed acceptance criteria and reconcile product decisions for the requester-supplied PRD-01–09 names before implementation. Do not treat candidate status as approval. |
| P0 | Run Product/Risk/Credit integration and unit suites on the required .NET 10.0.405 SDK with isolated PostgreSQL. Audit execution was blocked before tests started; source tests remain unverified. |
| P0 | Obtain accountable product, risk and finance approval for product terms, fee allocation, eligibility, exposure, repayment and refund treatment before production. Existing development mappings are not approval: `docs/architecture/financial-posting.md:26-39`. |
| P1 | Close the documented organization/program integrated HTTP golden-path gap and prove server-side scope on all facility operations: `docs/architecture/financial-workflows-006-008.md:103`. |
| P1 | Define delinquency-to-Credit restriction/release policy through Credit-owned published contracts and tests; Collections currently does not change facilities: `docs/architecture/financial-workflows-006-008.md:99-104`. |
| P1 | Verify product schedule edge cases, exact remainder handling, refund/repayment races and retry behavior with isolated PostgreSQL assertions; do not infer completion from candidate source or test names. |
| P2 | Connect customer/operator displays only to owner-scoped persisted facts and add acceptance evidence; avoid displaying simulated outcomes as real eligibility or payment completion. |

## Evidence and blockers

- Evidence here is repository documentation/source, not a live product environment or independently executed test result.
- The audit’s focused financial integration test command could not load SDK 10.0.405; installed SDKs were 8.0.121 and 9.0.306.
- No services were running (`docker compose ps --format json` returned `[]`); no migrations or data were changed.
- Source evidence for schedule shape is `backend/src/Modules/Lending/RY.Lending/Application/Schedule.cs:7-29`; this does not establish a finance-approved pricing or allocation policy. Runtime edge-case verification remains blocked by the SDK issue above.
