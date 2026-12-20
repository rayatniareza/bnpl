# Customer lifecycle

## Registration and consistency

After mobile verification, Identity calls its published `ICustomerProvisioner` port. Customers resolves the immutable identity link, returning the same customer ID for subsequent logins. First creation acquires a transaction-scoped PostgreSQL advisory lock for the identity and rechecks the link before creating it. Unique indexes protect identity ID, projected mobile and customer number. A new customer has an independent GUID. A database sequence supplies human-readable `RY-C-00000001` style numbers. Gaps after rollback are expected; numbers are not secrets.

The host holds a read-committed local transaction across sequential Identity, Customers and Audit calls, including session creation. The modules share the database through the ambient transaction, not through shared EF entities or parallel open connections. An exception aborts the transaction; a retry checks for an existing link. Expected validation failures must precede persistence because ordinary error results may commit security counters. Existing links are read without a customer write lock during login to avoid lock inversion with administrative suspension.

Identity owns the canonical mobile. Customers stores an immutable projection for display and indexed exact search. There is no mobile edit operation. A mismatch fails closed; future verified number changes need a coordinated projection update and session policy in the same consistency boundary.

## Account states

| Event | Account effect | Verification effect |
| --- | --- | --- |
| First successful authentication | `PendingOnboarding` | `NotStarted` |
| Profile or draft saved, submitted, rejected or returned | Remains pending | Independent [KYC transitions](kyc-workflow.md) |
| Development review approved | `Active` | `Approved`, verified timestamp recorded |
| Material identity edit after approval | `PendingOnboarding` | New `UnderReview` revision, previous evidence preserved |
| Suspend pending or active account | `Suspended`, Identity blocks login and revokes sessions | Preserved |
| Activate suspended account | `Active` if still approved, otherwise `PendingOnboarding` | Preserved; old sessions remain revoked |

Repeated suspension or activation and ordinary edits while suspended are rejected. Status management requires a reason. Activity stores the previous and new state, staff identity, reason, UTC time and correlation ID. The separate Audit event excludes free text. Access to activity reasons requires sensitive access. No closure or ordinary deletion is offered until financial obligation checks and retention rules exist.

## Profile completeness

Each of verified mobile, first name, last name, national ID and birth date contributes 20%. At registration only mobile is complete. Optional contact and address data never affect the score. The next action is `CompleteProfile`, `StartKyc`, `UploadDocuments`, `Submit`, `WaitForReview`, `Revise` or `Completed`. A complete profile is not KYC approval. Neither account activation nor development approval grants credit or permits real financial operations.

Validation normalizes Persian and Arabic digits and Arabic yeh/kaf, retaining Persian half-spaces. A national ID is ten digits stored as text, including leading zeros. Repeated digits, zero serials and invalid modulus-11 check digits fail. A checksum says nothing about ownership. Unverified IDs do not reserve ownership. On approval a transaction lock serializes competing claims and a unique nullable verified-ID index is the final safeguard. A conflict requires operator resolution, never an automatic merge.

`PersianCalendar` converts Jalali input. Storage uses Gregorian `date`, not a UTC instant. Future dates use the Tehran business date from `TimeProvider`. There is no assumed minimum age. Optional email, postal code, province, city and address receive server-side syntax and length checks. See [Customers API](../modules/customers.md).
