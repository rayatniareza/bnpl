# 08 — Domain Map

## Capability taxonomy versus implementation

The 30 `DOM-*` entries are the target business reference model, not claims that 30 modules exist. The 17 registered modules and planned Reporting are the actual repository architecture. See `03-MODULE-INVENTORY.md` and `21-DEPENDENCY-MAP.md` for source/module ownership. Capability records live in `data/capabilities.csv`.

```mermaid
flowchart TB
  IAM[DOM-01 Identity & Access] --> Customer[DOM-02 Customer]
  KYC[DOM-03 KYC/KYB] --> Customer
  Customer --> Credit[DOM-04 Credit]
  Risk[DOM-05 Risk] --> Credit
  Fraud[DOM-06 Fraud] --> Credit
  Products[DOM-07 Products] --> Credit
  Merchant[DOM-08 Merchant] --> Order[DOM-10 Order]
  Organization[DOM-09 Organization] --> Credit
  Order --> Checkout[DOM-11 Checkout]
  Checkout --> Payment[DOM-14 Payment]
  Checkout --> Lending[DOM-12 Lending]
  Lending --> Contract[DOM-13 Contract]
  Payment --> Ledger[DOM-15 Ledger]
  Ledger --> Accounting[DOM-16 Accounting]
  Payment --> Settlement[DOM-17 Settlement]
  Settlement --> Recon[DOM-18 Reconciliation]
  Treasury[DOM-19 Treasury] --> Payment
  Funding[DOM-20 Funding] --> Treasury
  Lending --> Collections[DOM-21 Collections]
  Notification[DOM-22 Notification] -.local delivery today.-> Customer
  CRM[DOM-23 CRM/Support] -.future.-> Customer
  Marketing[DOM-24 Marketing] -.future.-> Customer
  Loyalty[DOM-25 Loyalty] -.future.-> Customer
  Marketplace[DOM-26 Discovery] -.limited directory today.-> Merchant
  BI[DOM-27 BI] -.planned.-> Ledger
  Compliance[DOM-28 GRC] -.cross-cutting.-> IAM
  Integration[DOM-29 Integration] -.local integration today.-> Order
  AI[DOM-30 Intelligence] -.future candidate.-> Risk
```

## Actual module map

| Actual module | Closest business domains | Status note |
|---|---|---|
| Identity | DOM-01 | Development customer/admin/merchant authentication, sessions, permissions |
| Customers | DOM-02, DOM-03 | Profiles, documents, manual KYC and follow-up; production verification absent |
| Merchants | DOM-08 | Onboarding, membership, branches, terminals, contracts, bank details |
| Organizations | DOM-09 | Corporate agreements/programs/employees/imports; credit/funding policy remains partial |
| Products | DOM-07 | Versioned definitions/terms; not proof all products exist |
| Risk | DOM-05, partial DOM-06 | Policies/assessments and simulation; external bureau/fraud intelligence absent |
| Credit | DOM-04 | Applications, facilities, reservations, movements and exposure |
| Orders | DOM-10, DOM-11, partial DOM-29 | Checkout, purchase, refund, recovery; webhook/provider production behavior absent |
| Payments | DOM-14 | Intent/evidence and simulated provider, not a real PSP |
| Lending | DOM-12, DOM-13 | Loan/schedule/repayment lifecycle; contracts/legal signatures absent |
| Ledger | DOM-15, partial DOM-16 | Double-entry journals, balances, periods and reports; production accounting treatment unapproved |
| Settlement | DOM-17 | Payables, batches and simulated payout |
| Reconciliation | DOM-18 | Operator files, controls and cases; transaction-level mapping gaps |
| Treasury | DOM-19, partial DOM-20 | Sources/transfers/allocations, simulated; liquidity/cost-of-funds incomplete |
| Collections | DOM-21 | Overdue cases and follow-up; external communications/restriction policy absent |
| Notifications | DOM-22 | Persisted local inbox; external delivery not established |
| Audit | DOM-28 | Security/operational audit event ownership; full GRC absent |

## Domain boundary rules

- Credit owns limits, utilization and reservation/capture/restoration; Orders coordinates purchase but never mutates Credit persistence directly.
- Payments owns attempts and provider evidence; downstream owners consume evidence through contracts.
- Lending owns contracts, installment schedules and allocations; it consumes Payment and Credit contracts.
- Ledger owns postings and balances; no module or UI writes journal tables or derives production balances independently.
- Settlement owns merchant payable claims and batches; Treasury owns funding sources/transfers/allocations.
- Reconciliation records matching evidence/cases and reports; corrections are performed by source owners through their audited paths.
- Customer/merchant/organization access is explicit relationship authorization, not tenant partitioning.

## Unimplemented or future domains

Fraud, accounting policy/close beyond Ledger functionality, CRM/support case management, marketing campaigns, loyalty, broader marketplace, governed BI/reporting, GRC/compliance and AI/intelligence are not complete independent bounded contexts in the repository. Treat as capabilities and assign ownership only when requirements, data boundaries and value justify it.
