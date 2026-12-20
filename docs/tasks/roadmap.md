# RY BNPL engineering roadmap

These are sequential delivery boundaries, not release claims. Current scope: [RY-BNPL-003](RY-BNPL-003.md), merchant and organization administration without financial execution. Task 004 requires explicit owner authorization. See the [module catalog](../architecture/module-catalog.md) for ownership. Task 010 remains an independent release gate.

| Task | Deliverable | Boundary |
| --- | --- | --- |
| RY-BNPL-001 Project Foundation & Architecture | One modular API, PostgreSQL persistence foundations, operational endpoints, four Persian RTL shells, shared packages, development infrastructure, tests and CI | No login, financial activity, real checkout or invented business data. |
| RY-BNPL-002 Identity, Access & Customer Management | Identity, session lifecycle, OTP delivery, roles, permissions, customer profiles and security audit trail | Authentication does not establish an organization relationship or credit eligibility. |
| RY-BNPL-003 Merchant & Organization Management | Merchant onboarding, branches, terminals, corporate agreements, employment and delegated access | Relationships grant scoped access, not credit or payment authorization. |
| RY-BNPL-004 Financial Core & Double-Entry Ledger | Accounts, atomic balanced posting, reversals, idempotency and traceability | No underwriting, provider processing or merchant payouts. |
| RY-BNPL-005 Credit, Risk & Product Engine | Product terms, applications, assessment, policy decisions, limits and reservations | No order capture, loan servicing or settlement. |
| RY-BNPL-006 Order, Checkout & Payment Gateway | Online and in-store orders, checkout sessions, provider verification, capture, cancellation and refund flows | Coordinate credit and ledger contracts; do not calculate loan schedules or execute settlement batches. |
| RY-BNPL-007 Loan, Installment & Repayment | Lending agreements, schedules, repayment allocation, delinquency and collections | Use established payment and posting contracts; no treasury operations. |
| RY-BNPL-008 Settlement, Treasury & Reconciliation | Merchant payables, payout batches, internal and partner funding, liquidity, matching and discrepancy resolution | Correct through owners; never edit posted history. |
| RY-BNPL-009 Application Completion & User Experience | Complete four application journeys, reporting projections, operational screens, localization and accessibility | No client-side substitute for server authorization or financial invariants. |
| RY-BNPL-010 Quality Assurance, Security & Release | End-to-end acceptance, security and performance review, recovery drills and release readiness | Resolve release blockers before rollout; no implicit approval to deploy. |
