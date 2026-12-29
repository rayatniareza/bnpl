# 23 — Open Decisions

Decisions below are not blockers to preserving the established business model, brand, market, currency, language, RTL, time zone or single-operator architecture. They require Product Owner and accountable domain approval before corresponding implementation or real data/transactions.

| ID | Decision required | Recommended owner(s) | Needed before | Evidence / options to evaluate |
|---|---|---|---|---|
| OD-001 | Confirm which credit products are approved for initial commercial offering and exact pricing, eligibility, down payment, term, rounding and disclosure rules. | Product, Risk, Finance, Counsel | Product configuration and pilot | `11-CREDIT-PRODUCT-INVENTORY.md`; candidate PRD-01..09 are not approvals. |
| OD-002 | Approve accounting chart and journal treatment for principal, fees/commission, clearing, refunds, receivables, payables, funding and revenue recognition. | Finance/accounting, Counsel | Any real posting | `docs/architecture/financial-posting.md` explicitly says mappings are development examples. |
| OD-003 | Define delinquency buckets, grace, contact strategy, restriction/release, repayment arrangements and write-off policy. | Product, Risk, Collections, Counsel | Automated collections/restriction | Current Collections tracks cases; no credit restriction policy should be inferred. |
| OD-004 | Determine whether unknown payment resolution requires independent checker and which operator roles may inquire/resolve/retry. | Finance, Security, Operations | Real payment operations | Manual resolution is audited but not maker-checker today. |
| OD-005 | Approve provider(s), integration modes, transaction ownership and limits for PSP, payout bank, SMS, KYC/KYB, identity, bank verification, bureau and signatures. | Product, Procurement, Security, Legal/Compliance | Sandbox/production adapters | Provider is not selected by this audit; no credentials accessed. |
| OD-006 | Approve organization credit model: employer guarantee, employee allocation, payroll deduction, termination/revocation, disputes and repayment responsibility. | Product, Risk, Finance, Counsel | V1.3 corporate scope | Existing organization records do not decide financial liability. |
| OD-007 | Determine applicable Iranian licensing, consumer credit, KYC/AML, privacy, residency, retention, e-signature, tax, SMS and complaints obligations. | Iranian counsel, Compliance | Any real customer data or transactions | No legal status asserted; formal written advice required. |
| OD-008 | Set pilot customer/merchant/product scope, exposure caps, monitoring, support and stop/rollback criteria. | Product Owner, Risk, Finance, Operations | Controlled pilot | Establish only after V1.2 evidence; not assumed by this roadmap. |
| OD-009 | Decide which future portals are distinct app deployments versus Backoffice/Merchant workspaces. | Product, Architecture, Security | APP-05..10 development | Default recommendation: workspaces first; no white-label or tenant deployments. |
| OD-010 | Set measurable service objectives, data retention, RPO/RTO, incident and financial recovery SLAs. | Operations, Security, Finance, Product | Production/pilot | Must be based on business and provider obligations, not invented by audit. |

## Established decisions preserved

Independent Iranian BNPL operator; B2C/B2B2C; individual and corporate customers; hybrid funding; Khane Etebar brand / RY BNPL project; no white-label or multi-tenant SaaS; Persian RTL; IRR storage, Toman display; Jalali calendar; Asia/Tehran business timezone; merchants, organizations and funding partners remain platform counterparties, not tenants. No open decision above reopens these.
