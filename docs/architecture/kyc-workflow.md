# Development KYC workflow

**محیط آزمایشی است. لطفاً از مدارک واقعی استفاده نکنید.**

The only verification mode is `DevelopmentManualReview`. Approval means **احراز هویت آزمایشی تأیید شده است**. It is not government verification, evidence of mobile ownership beyond the login flow, a credit decision or eligibility for production finance. The host does not register these private routes outside explicitly enabled development.

| From | Action | Result |
| --- | --- | --- |
| `NotStarted`, `ChangesRequested`, `Rejected` | Customer opens application | New `Draft` revision |
| `Draft` | Customer saves fields or uploads a side | Updated draft, incremented version |
| `Draft` | Submit complete identity and both usable sides | `Submitted` with frozen snapshot |
| `Submitted` | Authorized reviewer assigns to self | `UnderReview` |
| `UnderReview` | Assigned reviewer approves both current sides and approves application | `Approved`, subject to unique verified identity |
| `UnderReview` | Assigned reviewer gives reason for rejection or corrections | `Rejected` or `ChangesRequested` |
| `Approved` | Material identity edit | New unassigned `UnderReview` revision; self-assignment required |

Submitting freezes first name, last name, national ID and birth date. Contact edits do not rewrite evidence. Changes to identity during submitted or ongoing review are blocked. Rejection allows a fresh submission. Evidence references can carry forward; rejected or replacement-requested sides must be replaced, and previous approvals require fresh review. Every replacement increments the side's version and keeps older rows. Each revision has a distinct ID and ordinal, assignment and decision timestamps, reviewer, decision code, customer message and separate internal notes. Customer serialization excludes staff notes and reviewer IDs.

Writes serialize on the customer identity before loading current state. A filtered unique index permits at most one draft, submitted or under-review application per customer. EF concurrency tokens protect customer and application writes. A provided version must match; reassignments, old application IDs, stale side IDs, duplicate decisions and final decisions by a different actor fail. Document approval alone cannot approve the application. Expiration, reassignment, appeal policy and real provider integration are deferred.

## Private images

The multipart upload accepts one synthetic JPEG or PNG and `NationalCardFront` or `NationalCardBack`. `Documents:MaxBytes` defaults to 5 MiB. The host's overall request limit also applies, including multipart overhead. The adapter validates name, extension, MIME, signature, dimensions and decoding. It generates an object key and records content type, size and SHA-256 integrity metadata, not a path derived from the supplied name. No public static directory exists.

`IDocumentStorage` stages PostgreSQL `bytea` content with metadata in the same EF context. A restricted foreign key protects referenced objects. The database volume persists across API restarts. Failed validation does not stage an object; transaction rollback discards staged metadata and bytes together. Historical objects are deliberate records, not orphans. A future external store will need staging expiry and reconciliation before adoption. Retrieval is authenticated, scoped to the owner or authorized administrative review of submitted evidence, audited and non-cacheable.

`IDocumentScanner` is an extension point, not active production malware scanning. Internal ports reserve mobile ownership (including Shahkar-type checks), national identity, document verification, liveness and OCR integration. No providers, biometric processing, external calls or synthetic provider results are registered.

## Before production

Require approved retention and erasure rules for originals, versions, snapshots, activity and backups. Establish encryption at rest, managed key custody and rotation, protected restore-tested backups, least-privilege database roles and monitored operational access. Review privacy, consent, real provider assurance, malware scanning and incident response before accepting real data. These are requirements, not claims of compliance. See [customer lifecycle](customer-lifecycle.md) and [API](../modules/customers.md).
