# Organizations

Organizations represents corporate partners and their employee relationships. It owns the `organizations` PostgreSQL schema, migrations, agreement revisions, program configurations, employee memberships and operational history. A record can carry an optional opaque Merchant ID; this does not merge the two aggregates or confer access to either. Neither employment nor a configured ceiling creates a credit line, guarantee, reservation, balance, ledger entry or repayment obligation.

## Backoffice API

All routes start at `/api/v1/admin/organizations`. All require an Admin session and `organizations.read`. Mutations additionally require the permission listed below. Item routes scope child IDs to the organization ID. Unknown or foreign IDs return 404. Collections accept `page`, `pageSize`, `search`, `status`, `sort` and `direction` where applicable; no sensitive identity search is exposed in the URL. Amounts are positive decimal strings in IRR; dates are Gregorian `YYYY-MM-DD` and timestamps are UTC.

| Resource | Operations | Additional permission |
| --- | --- | --- |
| `/`, `/{orgId}` | List/create, read/edit; `submit`, `activate`, `suspend`, `reject` | `organizations.manage` for writes |
| `/{orgId}/contracts` | List/create, read/edit; `approve`, `activate`, `expire`, `versions` | `organizations.contracts.manage` for writes |
| `/{orgId}/programs` | List/create, read/edit; `activate`, `suspend`, `expire` | `organizations.programs.manage` for writes |
| `/{orgId}/employees` | List/create, read/edit, assign program and ceiling; `suspend`, `reactivate`, `terminate`, `history` | `organizations.employees.manage` for writes |
| `/{orgId}/membership-conflicts` | List; `recheck`, `reset`, `dismiss` on an employee ID | `organizations.memberships.review` for all |
| `/{orgId}/imports` | Excel import adapter | `organizations.employees.import` |
| `/metrics`, `/{orgId}/history` | Operational counts and non-sensitive change history | None |

All edits and transitions require `version` from the last read. For agreements, send the response's `concurrencyVersion` as `version`; the response's `version` identifies the historical commercial revision. Stale writes return 409. Contract terms are editable only while a draft. Approval records the approving operator and timestamp, freezes terms, and is required before activation. A new revision has a new ID and preserves the same contract number. Approved/active applicability windows cannot overlap an existing agreement's effective window. Agreement and program periods are half-open (`effectiveFrom` inclusive, `effectiveTo` exclusive); early closure preserves original contract terms and historical applicability. Business dates use Asia/Tehran.

Programs belong to one agreement revision. Their dates and individual and aggregate limits must fit the agreement. An employee assignment needs an active, unexpired program and agreement; a configured ceiling cannot exceed the program maximum. The agreement employee limit is enforced across its assigned non-terminated memberships, including suspended/invited records. Employment end dates are inclusive. Employee and program transitions never update customer records.

## Excel Import

Under `/{orgId}/imports`, use `GET /template`, then `POST /preview` with multipart field `file`. Use the template's `Employees` tab. Keep employee numbers, mobiles and national IDs as text, use exact integer IRR, and use Gregorian `YYYY-MM-DD` for dates. Preview reports row and column errors without creating memberships. One invalid row rejects the entire batch. `POST /{previewId}/confirm` revalidates the preview under the same organization lock as manual writes and commits the batch atomically. Repeated confirmation of the same committed preview returns its recorded result. `GET /{previewId}/result` downloads the result workbook. Preview, history and results are scoped to the requesting operator and organization. Valid previews use encrypted temporary snapshots; reports do not retain full employee records or source workbooks.

`Organizations:Excel` defaults: `MaxBytes=5242880`, `MaxRows=5000`, `MaxExpandedBytes=20971520`, `PreviewMinutes=30`.

## Customer Linking

`GET /api/v1/customers/me/organizations` returns the verified caller's confirmed relationships, including ended ones; `/organization-invitations` lists only invitations for the verified caller. Each has a `/{membershipId}` detail. Invitations support `POST /{membershipId}/confirm`, `/dispute`, and `/decline` with the observed `version`. An invitation is visible only to an active, KYC-approved customer with both the exact canonical mobile and verified national ID, and only for an active organization. Pending records can be created before the customer exists; no registration callback or duplicated customer record is needed. The invitation DTO omits program and employment details; neither customer DTO exposes any ceiling, national ID, or mobile.

Creating or editing an employee detects conflicting verified evidence and flags that employee for review. A dispute moves the invitation to the review queue; declining ends the invitation without changing the customer account. Review is audited; it can recheck authoritative evidence, reset an exact match for customer reconfirmation, or dismiss it. Operators cannot force-link a customer by changing a Customer ID or bypassing KYC and customer confirmation. The customer identity evidence is obtained exclusively via Customers' `IVerifiedCustomerLookup`; that contract is not an HTTP API.

## Concurrency and Queries

Private writes use the host's read-committed ambient transaction. An organization-scoped PostgreSQL advisory lock serializes manual edits, contract/program changes, import confirmation and customer linking. A separate lock and a unique index protect registration identifiers. Sequence-generated business numbers are unique, not necessarily gapless. Concurrency tokens and unique indexes protect against stale writes and duplicate live employee numbers, mobiles, national IDs, or linked customer IDs per organization. Terminated rows remain available as history and do not block rehire. During confirmation, Customers holds a row-level share lock on the approved identity until completion, closing the race with a concurrent KYC/profile update. No cross-schema foreign keys are used; all module calls are sequential within the transaction. An audit failure rolls back the mutation. Audits and operational history contain IDs, actions and safe reason codes, never free-text reasons or personal identity values.

`RY.Organizations.Contracts.IOrganizationQueries` returns immutable snapshots of organization status, known customer memberships, an agreement applicable on an explicit date, and eligible assigned program configurations. Agreement lookup preserves historical contract terms; program eligibility checks current operational statuses plus explicit effective/employment dates. These are configuration queries, not a Credit decision or a historical replay of operational status.
