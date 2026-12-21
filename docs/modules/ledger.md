# Ledger

`RY.Ledger` owns the `ledger` schema and migration history. Only Ledger changes journals or their projections. The API host composes its services, and Audit records operational evidence through its public writer. The module does not dereference Customer, Merchant or Organization entities. Register parties by stable source and opaque ID, never by duplicating personal profiles.

## Use cases

- Manage accounts, party registrations, periods and manual vouchers in Backoffice at `/finance`. Routes use `/api/v1/admin/finance` with Admin cookies, origin, antiforgery and capability checks. See [roles and periods](../architecture/financial-periods.md).
- Use `IFinancialPostingService`, `IJournalReversalService`, `IFinancialPartyResolver`, `ILedgerAccountQueryService`, `IFinancialPeriodQueryService`, `IFinancialBalanceQueryService` and `ILedgerIntegrityService` in trusted integrations. Posting and reversal are not HTTP command proxies. Trusted posting rejects an active HTTP context; future web workflows need a trusted application handoff, not a bypass of this check.
- [Posting examples](../architecture/financial-posting.md), [idempotency](../architecture/financial-idempotency.md), [locking](../architecture/financial-concurrency.md) and [chart](../architecture/chart-of-accounts.md) specify the accounting boundary. The primary evidence is immutable posted lines, not the balance cache or administrative audit.

## Queries and operations

Use `/journals` for lifecycle search and `/reports/journals` for the posted register. `/reports/general-ledger`, `/reports/party-statement` and `/reports/trial-balance` accept canonical date filters. Report `from` and `to` are inclusive, unlike exclusive period ends. Use `/export` for XLSX. Amounts use exact IRR strings and labeled Toman strings, not binary spreadsheet numbers. Requests beyond the export cap of 10,000 rows must narrow their filters. Signed positions are debit less credit, reversed only for credit-normal presentation. Never add party and account totals together.

`POST /integrity/verify` checks the books and records the result without correcting them. Inspect `/integrity`. On discrepancies, preserve evidence and stop affected posting, review journals and audit events, and involve the financial owner. A separately authorized `POST /balances/rebuild` with `{"confirm":true}` reconstructs only projections from posted lines and returns before and after results. It cannot correct invalid journals. Restrict database function grants separately from browser permissions.
