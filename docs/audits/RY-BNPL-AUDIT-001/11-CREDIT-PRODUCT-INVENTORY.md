# RY-BNPL-AUDIT-001: Credit and Product Inventory

## Status convention

This is a candidate mapping of nine product/credit requirement groupings, not an authoritative product requirements document. No authored PRD-01–09 source was identified in the inspected audit material. Candidate statuses describe source evidence only and do not establish an approved product, pricing decision, eligibility policy, or release acceptance.

| Status dimension | Meaning |
|---|---|
| Operational | These financial product and credit workflows are development-only; no running local Compose services were observed. |
| Implementation | Product, Risk, Credit and checkout-related source exists as detailed below. |
| Verification | Financial test execution was blocked before test startup because required .NET SDK 10.0.405 was unavailable. |
| Readiness | Not production-ready; product/business/finance approval and real integration are not evidenced. |

## PRD-01..09 candidate inventory

| Candidate | Candidate requirement area | Candidate status | Evidence and scope boundary |
|---|---|---|---|
| PRD-01 | Money, product terms and installment arithmetic | **PARTIALLY_IMPLEMENTED / NOT_VERIFIED** | Shared Money contract uses signed checked Rial; product terms and schedule calculation exist. No production fee/rounding policy approval is evidenced. `docs/architecture/financial-foundations.md:5-17`; `backend/src/Modules/Products/RY.Products/Contracts/ProductCatalog.cs`; `backend/src/Modules/Lending/RY.Lending/Application/Schedule.cs:7-29`. |
| PRD-02 | Product catalog/version lifecycle | **IMPLEMENTED_CANDIDATE / NOT_VERIFIED** | Products owns definitions, versions, terms and restrictions; catalog is contract-based. This does not imply a customer-facing product is active or approved. `docs/architecture/module-catalog.md:15`; `backend/src/Modules/Products/RY.Products/Presentation/ProductEndpoints.cs`; `backend/src/Modules/Products/RY.Products/Application/ProductCatalog.cs`. |
| PRD-03 | Risk policy and assessment evidence | **DEVELOPMENT_ONLY / NOT_VERIFIED** | Risk evaluates versioned rules and stores assessment evidence; simulation path is development-gated and takes derived facts. No external bureau or real underwriting integration is evidenced. `backend/src/Modules/Risk/RY.Risk/Domain/RiskEngine.cs`; `backend/src/Modules/Risk/RY.Risk/Application/RiskAssessments.cs`; `backend/src/Modules/Risk/RY.Risk/Contracts/RiskAssessment.cs:51-52`. |
| PRD-04 | Facility activation and eligibility | **DEVELOPMENT_ONLY / NOT_VERIFIED** | Credit activation/eligibility uses customer, organization, merchant and product contracts. Authentication or organization membership is not itself eligibility. No portfolio/risk approval beyond implemented development rules should be inferred. `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityEngine.cs:20-27,36-47`; `docs/architecture/module-catalog.md:11-17`. |
| PRD-05 | Limit, utilization and reservation capacity | **IMPLEMENTED_CANDIDATE / NOT_VERIFIED** | Credit tracks limit, utilized, reserved, blocked, consumed and movement history; operation locks and persisted idempotency outcome exist. `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityEngine.cs:74-132`; `CapacityReservations.cs:31-61`; `backend/tests/RY.IntegrationTests/CreditConcurrency.cs`. |
| PRD-06 | Purchase draw/capture and payment confirmation | **DEVELOPMENT_ONLY / NOT_VERIFIED** | Checkout coordinates reservation, local payment evidence, capture, loan opening and posting. Positive upfront payment requires matching evidence; unknown protects reservation. `backend/src/Modules/Orders/RY.Orders/Infrastructure/Checkout.cs:48-94`; `backend/src/Modules/Orders/RY.Orders/Infrastructure/PurchaseConfirmation.cs:40-86`; `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacitySettlement.cs:9-65`. |
| PRD-07 | Organization/program facilities and exposure | **PARTIALLY_IMPLEMENTED / NOT_VERIFIED** | Credit public queries and reconciliation snapshot include organization/program positions; relationship and scoped facility controls exist. Integrated organization purchase golden path is documented as not covered. `backend/src/Modules/Credit/RY.Credit/Infrastructure/CapacityEngine.cs:65-72`; `docs/architecture/financial-workflows-006-008.md:103`. |
| PRD-08 | Repayment, allocation and restoration of principal | **DEVELOPMENT_ONLY / NOT_VERIFIED** | Repayment modes and schedule allocation exist; a worker consumes local evidence, restores Credit and posts Ledger. No real payment integration, interest/pricing approval or executed verification is claimed. `backend/src/Modules/Lending/RY.Lending/Infrastructure/Repayments.cs:30-54,64-80,86-116`; `backend/src/Modules/Lending/RY.Lending/Infrastructure/LoanBook.cs:30-47`. |
| PRD-09 | Refund correction, principal reduction and collection lifecycle | **PARTIALLY_IMPLEMENTED / NOT_VERIFIED** | Refund corrections restore/reverse principal and preserve separate cash obligation; Collections tracks overdue cases and local notices. Delinquency restriction/release policy is unresolved, so no restriction behavior is authorized by this evidence. `backend/src/Modules/Orders/RY.Orders/Infrastructure/Refunds.cs:255-349`; `backend/src/Modules/Collections/RY.Collections/Infrastructure/CollectionDesk.cs:54-87`; `docs/architecture/financial-workflows-006-008.md:99-104`. |

PRD candidate IDs and their grouping above are audit conveniences only; they are not sourced requirements IDs and must not be used to approve or change product behavior.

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
| P0 | Locate and reconcile the authoritative PRD-01–09 texts before accepting this provisional mapping. Do not use these candidate labels to decide scope. |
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
