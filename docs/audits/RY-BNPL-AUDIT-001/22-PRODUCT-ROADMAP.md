# 22 — Product Roadmap

This dependency-driven roadmap supersedes neither the authorized engineering roadmap nor Product Owner approval. Releases are planning boundaries. Do not start implementation or Task 010 based on this audit alone.

| Release | Objective and included backlog | Critical gates | Parallel work | Exit evidence |
|---|---|---|---|---|
| V1.0 Existing MVP baseline | Existing four applications and 17 registered modules; development workflows. | Historical only; not commercial-ready. | None implied. | Re-baseline source and worktree; no release claim from old reports. |
| V1.1 Audit, stabilization, hardening | BL-001..005; review dirty worktree, current tests, secure deploy design, decisions, exact API/data inventory. | BL-001 → BL-002/003; BL-004 blocks policy-bound design. | BL-005 and decision work parallel with verification setup. | Clean accepted baseline; current full suite/report; production profile fails closed; decisions recorded. |
| V1.2 Production readiness and controlled pilot | BL-006..011; identity/KYC assurance, provider sandbox, payout, ledger reconciliation and operational controls. | BL-004/005 → BL-006..010; BL-011 required; pilot separately authorized. | Identity/KYC, provider integration, ops/DR can parallel after contracts approved. | Sandbox cert; recovery and security evidence; approved limited pilot plan; measurable readiness gates satisfied. |
| V1.3 Corporate BNPL and Organization workspace | BL-012; build organization workspace as role-scoped portal/workspace first. | Identity, contract, employer credit, repayment and accounting policy; V1.2 gates. | Organization UX and import validation can parallel with backend contracts. | Approved guarantee/repayment semantics and cross-entity authorization tests. |
| V1.4 Merchant network and POS | BL-013; POS may be focused app/PWA, not automatically a separate deployment. | PSP/payment and settlement recoverability; terminal/cashier authorization. | Merchant acquisition and terminal UX parallel with controlled pilot ops. | Device/cashier security, duplicate prevention, reversals and in-store acceptance. |
| V1.5 Funding and financial operations | BL-014; funding partner workspace may start as scoped Backoffice workspace. | Legal facility, source-of-funds, bank transfer, finance-approved mappings. | Liquidity forecasting and partner reports after data contracts. | Reconciled source-to-purchase-to-repayment obligations and approved treasury controls. |
| V1.6 Operational excellence and BI | BL-015 portions: governed BI/support/GRC, operational resilience and service improvement. | Data governance, privacy and verified operational feeds. | Support workflows and BI projections can parallel after ownership assigned. | KPI definitions, freshness, privacy controls, incident and support SLAs. |
| V2.0 Advanced products, growth and intelligence | BL-015 advanced products/growth/AI candidates; not automatically approved. | Product, risk, legal, fairness, explainability, data governance and measured economics. | Experiments only in approved/sandbox cohorts. | Product-specific approval, monitored outcomes and rollback criteria. |

## Critical path

`BL-001 → BL-002/003/005 → BL-004 → BL-006/007/008/009/010 → BL-011 → separately approved pilot.` Some inventory/test environment work can run concurrently. Corporate/POS/funding expansion depends on validated core and policy/finance approvals. BI depends on stable, governed source semantics.

## Estimate assumptions

Effort uses XS/S/M/L/XL relative sizing. Indicative elapsed engineering ranges for a small cross-functional team (not an overnight schedule): V1.1 **4–8 weeks**, V1.2 **12–24+ weeks** excluding provider/legal lead time, V1.3 **8–16 weeks**, V1.4 **8–16 weeks**, V1.5 **8–20 weeks**, V1.6 **6–14 weeks**, V2.0 **12–28+ weeks**. Ranges assume one experienced team, existing code remains viable, one supported provider per rail, and timely decisions; external integrations, regulation, security findings or architectural remediation can expand duration materially. These are directional estimates, not commitments.

## Readiness gates by stage

Demonstration: synthetic workflows clearly labeled. Engineering MVP: current builds/tests and boundaries pass. Sandbox: provider sandbox certification and adversarial recovery tests. Controlled pilot: written scope/limits, legal/finance approval, operations and rollback. Production: real data/transactions only with all Critical/High gates closed. Commercial scale: demonstrated SLO/capacity, DR, reconciliation and support at observed volume. Full criteria: `19-PRODUCTION-READINESS.md`.
