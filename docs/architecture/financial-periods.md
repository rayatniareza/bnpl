# Financial periods and operator permissions

## Accounting dates

Ledger assigns each posting to one open period using `startDate <= accountingDate < endDateExclusive`. Dates are Gregorian `YYYY-MM-DD` on the wire and PostgreSQL `date` in storage. The UI displays Jalali dates. Derive a local business date in `Asia/Tehran`, not by truncating a UTC instant. Opening and closing instants are recorded separately in UTC with the authenticated operator IDs.

Periods cannot overlap, including closed periods. Adjacent ranges can share a boundary: a journal dated `2027-02-01` does not belong to a January period ending exclusively on that date. A gap does not imply permission to post. There is no automatic rollover, year-end transfer, opening balance or reopening operation.

## Development workflow

Use the development admin provisioning command described in [Identity](../modules/identity.md) to seed the system roles. Assign `FinanceManager` to a development operator. Complete the password change and use Backoffice financial periods. For API calls, use the [Admin session, origin and antiforgery rules](authorization.md). Paths below are relative to `/api/v1/admin/finance`.

1. Check `GET /periods?page=1&pageSize=20` and subsequent pages for an existing range. Use `GET /periods/{id}` for current status and version.
2. To create a first period in an unused range, `POST /periods` with e.g. `{"code":"JAN2027","displayName":"January 2027","startDate":"2027-01-01","endDateExclusive":"2027-02-01"}`. Adapt dates to the intended business interval. This opens a period without creating entries or balances.
3. Before closing, review the register, unposted work and integrity results. Send `POST /periods/{id}/close` with the current version, e.g. `{"version":1}`. Closure runs integrity verification under the same transaction-scoped advisory lock as posting. A failed integrity check prevents closure. Investigate discrepancies before another attempt.
4. On timeout or conflict, read the period again. If already closed, verify the recorded operator and audit event. Otherwise resolve the conflict and obtain fresh confirmation before resubmitting. Period creation uses unique codes and non-overlapping ranges, not a replay token.

The host uses a read-committed transaction. A posting serialized before closure is visible to the close check; a posting serialized after closure cannot use that period, even if its draft or submission predates closure. Closing does not post pending work. Ledger and Audit writes commit together. Preserve posted lines: request a linked reversal or create a linked correction in a suitable **open** period, never backdate into the closed one.

## Default permission matrix

All codes below have the `finance.` prefix. Every finance role receives the FinancialViewer baseline; the additional grants are independent, not cumulative down the table.

| Administrative role | Grants |
| --- | --- |
| FinancialViewer | `accounts.read`, `parties.read`, `periods.read`, `journals.read`, `reports.read` |
| Accountant | Baseline plus `journals.create`, `journals.submit`, `reversals.request` |
| FinancialApprover | Baseline plus `journals.approve`, `journals.reject`, `reversals.approve` |
| FinanceManager | Baseline plus `accounts.manage`, `parties.manage`, `periods.manage`, `periods.close`, `reports.export`, `integrity.read`, `integrity.execute` |
| FinancialAuditor | Baseline plus `reports.export`, `integrity.read` |
| SuperAdmin | All finance permissions, including `balances.rebuild` |
| Other built-in admin roles | No finance grants |

Customer and Merchant sessions are not Admin sessions. Custom roles require explicit grants. Each manual resource requires its own `.read` grant, including for mutations. `accounts.manage` permits creation and controlled edits; `parties.manage` permits registration. `periods.manage` opens a period and `periods.close` closes it. Neither grants the other. Account and journal history use their respective read grants. Report exports require report read and export. Integrity execution requires both integrity grants; rebuilding also requires `balances.rebuild`.

`journals.create` covers draft creation, editing and cancellation, not deletion. Submit, approve and reject each require their own journal grant. Requesting a reversal requires `reversals.request`; approving it requires **both** `journals.approve` and `reversals.approve`. A separate person must check the maker's work, even for SuperAdmin or combined roles. The authenticated operator and server-assigned Backoffice source cannot be selected by the request body. Trusted system posting contracts are not HTTP endpoints.

Send `Idempotency-Key` for `POST /journals/{id}/approve` and `POST /journals/{id}/request-reversal`; it is optional for draft creation. Retain the same key and payload for recovery of the same operation. Inspect current state after an uncertain result; never generate a new key just to retry. Use a fresh version after reviewing concurrent edits. Amounts are exact integer Rial strings with `currency: "IRR"`.
