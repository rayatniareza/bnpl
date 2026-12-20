# RY-BNPL-003: Merchant and organization management

Extend the RY modular monolith with separate merchant and employer contexts. Backoffice manages onboarding, review, branch and terminal configuration, versioned agreements, payout destinations, corporate programs, employees and imports. The Merchant Portal uses a third Identity session context. Customer organization invitations require verified identity matching and customer action before confirming a membership.

Keep production payment credentials, orders, financial balances, credit allocation, payroll deductions and payout execution out of scope. Contract and program amounts are configured limits, not financial postings or available credit. Use synthetic records, IBANs and documents for development review.

Acceptance includes a fresh and repeated migration, tenant-free resource isolation, three simultaneous cookie contexts, tested spreadsheet preview/confirmation, preservation across restart and browser workflows A–G. See the [delivery report](../reports/RY-BNPL-003-report.md) for actual execution evidence.
