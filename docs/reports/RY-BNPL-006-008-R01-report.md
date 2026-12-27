# RY-BNPL-006–008-R01 engineering report

**Interim report — acceptance incomplete.** Tasks 006–008 remain reopened. Do not start Task 009 based on this report.

## Scope and previous declaration

The original Master Task and backend addendum were recovered from the project conversation archive. The current Phase 006–008 report in the checkout itself says “IN PROGRESS — do not deploy or close,” with unresolved backend scope and deferred UI acceptance. A separate earlier declaration of completion is not supported by this evidence. The separately issued task documents have not yet been located. Traceability, original failure cases and evidence gaps are tracked in the [scope matrix](../audits/RY-BNPL-006-008-scope-matrix.md). The grouped matrix is not yet a requirement-by-requirement denominator; no final completion percentage is asserted.

## Independently verified slices

- Isolated Chrome run (6.9 minutes, 1 passed): Merchant creates a 120,000,000 IRR order; Gateway authenticates through actual development OTP and reserves 90,000,000 IRR; verified simulated payment confirms the purchase. Customer purchase details survive reload and link to the persisted installments. Backoffice order links to the matching payment and contract, and UI PSP deposit requests expose posted journal links. A separate approver authorizes a 114,000,000 IRR payout; three later Customer App repayments settle the loan.
- Subsequent isolated Chrome run (6.7 minutes, 1 passed): adds authenticated Credit → merchant-directory navigation and finds the active synthetic merchant used for that purchase.
- Neither run proves all owner requirements or every failure path. The current test provisions fixtures using supported setup operations; the separate demo command and owner walkthrough have not received a complete standalone acceptance run.

## Remediation and remaining gaps

- Replaced the Customer store placeholder, exposed persisted purchase history/detail, linked the right contract and credit facility, and explained how customers obtain a merchant checkout link.
- Replaced the Backoffice Orders placeholder with permissioned persisted history and links to the owning Payments, Credit, Lending, and Ledger views. Added a read-only PSP deposit status endpoint and preserved server-side provider verification and maker-checker approval.
- Extended that trace with separate permissioned details for Credit reservation/capture, Settlement payable, and Treasury funding allocation. Five focused UI tests for payable/funding passed, and Backoffice TypeScript and scoped lint passed. The updated Chrome assertions for the reservation, payable and allocation total are pending the isolated rebuild and are not part of the earlier passing runs.
- Added Customer and merchant-owner inboxes and Merchant Portal connection settings, confirmed transaction history, and order detail. The most recent inbox run failed during setup after a development OTP command timeout coincided with isolated database readiness errors. It did not reach inbox assertions. Merchant credential lifecycle, full delivery history, and the newly added transaction UI still need R01 acceptance evidence.
- Added the initial-payment receipt under the customer's purchase, backed by verified Payments evidence matched to the same customer, reservation and amount. The updated Chrome test asserts the 30,000,000 IRR receipt and exact availability and principal at each repayment step. TypeScript and scoped lint passed; browser and PostgreSQL evidence are pending. The subsequent financial-trace Chrome attempt failed before financial assertions because Docker stalled during local admin provisioning. Read-only diagnostics reproduced the Docker exec stall; the earlier provisioning outcome is unknown, not assumed rolled back.
- Placeholder disposition, per-route state, and screenshot evidence are in the [UI audit](../audits/RY-BNPL-006-008-ui-audit.md). Full refund operations, collection controls, treasury forecasting, settlement statements, reconciliation corrections and the original recovery register still require implementation and/or independent verification. See the [progress checkpoint](../tasks/RY-BNPL-006-008-R01-progress.md) for precise work items and test outcomes.

## Access, evidence and limitations

The passing runs used Customer `http://localhost:25173`, Merchant `http://localhost:25174`, Gateway `http://localhost:25175`, Backoffice `http://localhost:25176`, and API readiness `http://localhost:28080/health/ready` on `ry-bnpl-r01-verify`. These alternate ports are **verification** ports, not a substitute for the required owner development URLs. The default stack is not yet verified by R01. The [owner walkthrough](../demo/RY-BNPL-owner-walkthrough.md) documents standard and demo URLs, OTP retrieval, and secure individual account provisioning without publishing credentials.

Captured R01 evidence includes `artifacts/screenshots/RY-BNPL-006-008-R01/customer-purchase-detail-390.png`, `customer-purchase-detail-1440.png`, and `backoffice-linked-order-1440.png` in the same folder. The mandatory screenshot set is incomplete. Automatic traces/video remain disabled to avoid recording credentials, OTP or KYC artifacts.

External providers and funding here are development simulations only, not production integrations or claims of actual cash movement. The golden fixture assumes an approved synthetic revolving facility, an effective merchant agreement, a four-installment product, verified synthetic funding and an open accounting period.

## Regression and readiness

Targeted strict TypeScript, lint and whitespace checks have passed for remediated slices; targeted browser pass/fail results are listed above. A focused PostgreSQL test compiled but could not start because the local Docker daemon supports API 1.43 and the Testcontainers client requested 1.44. The complete uninterrupted regression suite, Windows run, restart/failure recovery verification, and final original requirement counts are outstanding. **Not ready for Task 009.**
