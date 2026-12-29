# Khane Etebar — Product Blueprint V2.0

**Status:** authoritative audit baseline proposal, not implementation authorization. See [Open Decisions](23-OPEN-DECISIONS.md) and [Final Audit Report](24-FINAL-AUDIT-REPORT.md).

## Product Vision

Khane Etebar (خانه اعتبار) is one trusted Iranian operator that enables individuals and corporate programs to buy from an expanding merchant network using transparent, responsible credit. The platform should make credit decisions explicit, preserve accurate customer and counterparty relationships, and account for every Rial through traceable financial records. The public experience is Persian-first, RTL, mobile-accessible, and clear about what is real, pending, simulated, or unavailable.

## Established Decisions

| Dimension | Approved decision |
|---|---|
| Operator/business model | One independent BNPL operator; B2C and B2B2C |
| Market and language | Iran; Persian-first |
| Segments | Individual and Corporate |
| Funding | Hybrid funding model |
| Brand and project | Khane Etebar public brand; RY BNPL engineering project |
| Currency/time | Store signed checked integer IRR; show Toman; business calendar Jalali; time zone Asia/Tehran |
| UI | RTL |
| White label / SaaS tenancy | Not required |
| Entity interpretation | Organizations, merchants and funding partners are counterparties/business entities, not independent tenants |

## Business Model and Actors

The operator manages customer lifecycle, underwriting, credit facilities, products, purchase coordination, lending/repayment, financial records, settlement, funding, collections and support. Merchants accept transactions and receive payable settlements; organizations sponsor/allocate employee programs; funding partners provide facilities or capital under contracts. These relationships are explicit, server-authorized and auditable. Selected features may be operated by internal teams under least-privilege permissions and maker-checker controls.

Actors include consumer customers; organization administrators, HR/payroll contacts and employees; merchant owners, managers, branch staff and cashiers; funding partner users; support, KYC, risk, fraud, credit, finance, treasury, reconciliation, settlement, collections, compliance and platform administrators; plus external PSP, bank, identity, SMS and accounting providers.

## Product Portfolio

The source model supports versioned BNPL product definitions, eligibility parameters and terms, and current workflow paths include a short-installment purchase. That does not establish support for all proposed products. PRD-01 Pay in 4 is a candidate with partial/source-level evidence; PRD-02 Corporate Pay in 4, PRD-03 Monthly Credit, PRD-04 Corporate Welfare, PRD-05 Pay in 2, PRD-06 Payroll Deduction, PRD-07 Long-Term Financing, PRD-08 Secured Credit and PRD-09 Revolving Credit remain candidates pending product, risk, legal and accounting design. Full assessment is canonical in `11-CREDIT-PRODUCT-INVENTORY.md`.

## Application Ecosystem

```mermaid
flowchart TB
  Public[APP-10 Public Website
  acquisition and education]
  Customer[APP-01 Customer App
  credit, purchases, repayment]
  Merchant[APP-02 Merchant Portal
  onboarding, orders, settlement]
  Gateway[APP-03 Checkout Gateway
  customer-authorized purchase]
  Admin[APP-04 Backoffice
  operational workspaces]
  Org[APP-05 Organization workspace
  programs and employee credit]
  POS[APP-06 Merchant POS
  cashier and in-store checkout]
  Partner[APP-07 Funding Partner workspace
  facilities and statements]
  Dev[APP-08 Developer workspace
  integration and sandbox]
  BI[APP-09 Management BI
  governed executive analytics]
  API[RY API / Modular Monolith]
  DB[(PostgreSQL: module-owned schemas)]
  Public --> Customer
  Merchant --> Gateway
  POS --> Gateway
  Customer --> API
  Merchant --> API
  Gateway --> API
  Admin --> API
  Org --> API
  Partner --> API
  Dev --> API
  BI --> API
  API --> DB
```

APP-01–04 exist as separate workspace applications. APP-05, APP-07 and APP-09 should first be considered permissioned Backoffice workspaces or scoped portals; APP-06 may be a focused merchant/PWA workspace; APP-08 can start as documentation and sandbox workspace within Merchant; APP-10 is a separate public-facing website only when acquisition scope warrants. Do not create a deployment per business entity or tenant. Details: `02-APPLICATION-INVENTORY.md`.

## Capabilities and Domain Architecture

Business capabilities span identity, customer/KYC, credit/risk/fraud/products, merchant/organization, order/checkout, lending/contracts/payments, Ledger/accounting, settlement/reconciliation/treasury/funding, collections, notifications/CRM, marketing/loyalty/marketplace, BI, compliance/GRC, integration management and intelligence. The repository has 17 registered modules; it does not have one module per target domain. Several target domains remain unimplemented or cross-cutting. Ledger is the only journal/balance owner. Preserve the Modular Monolith, module-owned schemas and public contracts; do not introduce microservices without measured scaling or isolation need. See `03-MODULE-INVENTORY.md`, `08-DOMAIN-MAP.md`, and `21-DEPENDENCY-MAP.md`.

## Financial Architecture

Current source includes exact integer-IRR primitives, Credit capacity and reservations, purchase coordination, lending schedules/repayment allocation, immutable double-entry postings, payable batches, synthetic Treasury and payment operations, reconciliation controls/cases and collection follow-up. Module transactions and locks coordinate sensitive operations; evidence and financial application are separated, and Ledger owns posting. This is a development workflow architecture: no live PSP/bank rails or production accounting approval is evidenced. Reconciliation is aggregate and does not provide complete transaction-level Credit movement-to-journal mapping. See `10-FINANCIAL-ARCHITECTURE-AUDIT.md`.

## Integrations

Provider ports/adapters must isolate SMS/OTP, identity and bank verification, credit bureau, PSP payment/refund/inquiry, bank payouts/statements, digital signature, document scanning, notification delivery, funding partners, HR/payroll, commerce and accounting systems. Today the financial provider is local/synthetic; KYC is manual development behavior; statement intake is operator-file based; SMS.ir adapter code was added in audit-time commit `4f1b8fa` and still requires authorized provider/handset verification. Never infer REAL or SANDBOX from an interface or configuration option. Integration inventory: `14-INTEGRATION-INVENTORY.md`; simulations: `15-SIMULATION-REGISTER.md`.

## AS-IS Summary and Major Gaps

Four Persian RTL apps and 17 backend modules exist. Core source implementation is broad but full commercial journeys are not verified. Missing production foundations include trusted identity assurance, KYC/KYB integrations and controls, real payment and banking integrations, legally/financially approved product and accounting treatment, production-safe deploy topology, operational recovery, complete reconciliation, observability and compliance decisions. Dirty worktree changes are not a clean-branch release baseline. A detailed status map is in `05-FEATURE-COVERAGE-MATRIX.md` and `24-FINAL-AUDIT-REPORT.md`.

## Target Commercial Platform

Retain an ASP.NET Core/.NET modular monolith with ASP.NET DI, FluentValidation, EF Core/Npgsql, Serilog and OpenTelemetry; React/Vite/pnpm workspaces and shared UI/tokens; PostgreSQL module-owned schemas; authenticated application/API boundaries; explicit customer/merchant/branch/organization resource relationships; audited financial operations; and external providers behind ports. Add durable event/outbox delivery only when a reviewed use case requires it. Analytics should consume governed projections/exports, not live cross-schema joins. Deploy immutable web artifacts and API separately behind a trusted TLS edge; isolate secrets, databases, migrations, background workers and diagnostics; instrument and restore-test before pilot.

## Production Readiness Strategy

Progress through Demonstration, Engineering MVP, Sandbox, Controlled Pilot, Production, and Commercial Scale gates. Current judgment: development demonstration functionality exists; engineering/source coverage is broad but current full verification is absent; sandbox and pilot readiness are not established; production and scale are not ready. Gate definitions and measurable evidence are in `19-PRODUCTION-READINESS.md`.

## Roadmap

1. V1.1: audit baseline, stabilize dirty changes, current regression, production security/deployment hardening, product and financial approvals.
2. V1.2: sandbox integrations, secure KYC/identity, tested payment/refund/payout recovery, operational controls and a bounded controlled-pilot proposal.
3. V1.3: corporate programs and organization workspace after organization eligibility, guarantees, funding and repayment rules are approved.
4. V1.4: merchant network scale and POS after checkout, cashier access and transaction controls are validated.
5. V1.5: funding partner and financial operations after bank interfaces, reconciliations, liquidity and accounting controls are approved.
6. V1.6: operations, BI, support, compliance evidence, service reliability and capacity.
7. V2.0: approved product expansion, growth/loyalty and intelligence only after data governance, fair risk controls and measured value.

Dependency-driven plan and effort assumptions: `22-PRODUCT-ROADMAP.md`; actionable work: `20-MASTER-BACKLOG.md`.

## Development Principles

- Preserve single-operator/single-brand boundaries; never treat selected entity IDs as authorization.
- Keep module ownership and published-contract boundaries; only Ledger owns journals and balances.
- Use checked integer IRR; wire amount strings with `currency: IRR`; BigInt on web; display Toman distinctly.
- Document transaction isolation, concurrency, retries, idempotency, reversal and recovery for every financial change.
- Do not mark posting committed before the outer transaction commits; keep immutable posting history and audit.
- Use Asia/Tehran business dates, UTC instants and Jalali display.
- Distinguish source implementation, simulation, verification and production readiness. No fabricated success or balances.
- Build natural Persian RTL interfaces with keyboard accessibility and mobile support.
- Isolate synthetic development data and disable development auth/routes in any production profile.
- Do not start implementation tasks without explicit Product Owner authorization and phase scope.

## Recommendations, Assumptions and Open Decisions

Recommendations in this blueprint are not prior approvals: prioritize security, current verification, real provider boundaries, and measured readiness before adding applications/products. Estimates assume one modular-monolith engineering team with product, finance, legal/compliance, security and operations counterparts; ranges exclude external provider procurement/approval. Decisions requiring PO approval are canonical in `23-OPEN-DECISIONS.md`; established decisions above are not reopened.
