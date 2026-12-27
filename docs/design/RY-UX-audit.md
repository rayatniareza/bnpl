# RY product and UX audit

Initial source inventory and public browser sampling, not an authenticated acceptance audit. Use the [R01 UI audit](../audits/RY-BNPL-006-008-ui-audit.md) for historical authenticated observations, not proof of Task 009 behavior. The [scope matrix](../audits/RY-BNPL-006-008-scope-matrix.md) remains the original functional backlog.

| Surface | Classification | Initial finding and next action |
|---|---|---|
| Shared | Visual inconsistency | Fonts and core palette are already shared, but controls and shells repeat dimensions, spacing and color literals. Standardize tokens and surface hierarchy without replacing components. |
| Shared | Accessibility issue | Shared focus and reduced-motion rules exist. Contrast, active navigation, keyboard flow, dialog focus and width coverage need actual measurement. |
| Customer | Usability issue | Home shortcuts do not provide a financial overview. Use the current account, credit, loan and purchase reads to guide the next useful action based on the real customer state. |
| Customer | Missing original requirement | Purchase and installment links exist; verify initial payment receipt, payment history and refund status. Merchant directory currently shows eligible operational merchants only in the merchant-readiness sense, not personalized purchase authorization. |
| Merchant | Missing original requirement | Sales and reports still fall through to `Planned`. Confirmed transactions and order detail are present in source. Use scoped persisted reads for sales, refund and settlement views; verify that no branch data leaks. |
| Gateway | Critical functional issue | Current sources and historical tests show the checkout path, but the latest financial-trace run never reached it. Verify the fresh-session flow, actual QR link, provider and exact financial positions during final validation. |
| Gateway | Usability issue | Bare route correctly rejects invalid sessions; the public view is not evidence of valid checkout usability. Audit actionable failure and unresolved states without adding unsafe retry actions. |
| Backoffice | Missing original requirement | Orders and its financial trace are wired; remaining `Planned` entries include installments and refunds. Classify management/configuration placeholders against original requirements rather than hiding them. |
| All | Future enhancement | Real providers and bank integrations, white-label branding and production capacity assessment are not part of this verification. |

## Browser checkpoint

On isolated ports 25173–25176, actual Chrome at 320px and 1440px observed RTL and no horizontal overflow in the sampled Customer and Merchant initial shells and Gateway invalid-session page. Customer/Merchant headings had not rendered when sampled, so this is not evidence about their screens. Backoffice navigation timed out at 12 seconds. All four isolated app HTTP roots and API readiness initially returned 200; default ports 5173–5176 and 8080 refused connections. No accounts were created or credentials collected in this audit run. Authenticated screens, remaining widths, focus and visual evidence stay open.

## Customer home remediation

Approved customers now have a financial overview, purchase and notification previews, and a shortcut to active merchants. The home labels debt figures as covering recent contracts only and does not imply that a listed merchant or order is personally eligible. Component tests cover the data-driven links; authenticated browser evidence is still pending.

Merchant dashboard, Sales and Reports now share a scoped overview of original confirmed sales, commission, net, open orders and recent activity. Refund-adjusted reporting and detailed settlement data remain separate gaps. Backend and authenticated browser checks are pending.

Merchant-wide users can now open a persisted settlement statement from the payable or payout notice and navigate to its source orders. Branch users retain scoped payables, not access to full merchant-wide batches. Statement export, complete refund-adjusted reporting, and browser validation remain open.

Gateway now separates the merchant summary, chosen credit, payment schedule and consent. The simulation disclosure remains visible even on login and invalid-link screens. A focused component test verifies the exact credit preview and disables another payment after an ambiguous response; authenticated Chrome and provider recovery still need verification.
