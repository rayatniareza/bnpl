# CRM architecture

**Implemented in RY-CRM-003:** `RY.Crm` owns ticket persistence in `crm` and is a `Foundation` module. Admin ticket handlers use the same local transaction as Audit and publish success only after commit. Identity contributes a minimal staff eligibility contract, and Customers validates approved verification at intake. No financial operation is needed for ticket management. See [ticket management](ticket-management.md).

**Customer 360 (RY-CRM-002):** read-only owner projections with server-provisioned scope. See [Customer 360](customer-360.md) and its [field matrix](customer-360-field-contracts.md). The rest of this document describes the intended CRM architecture, not current integration edges.

Proposed `backend/src/Modules/Crm/RY.Crm` in the .NET 10 modular monolith, composed by `RY.Api`; generate from the neutral template when authorized. One assembly with internal implementation and public contracts/registration. `Presentation` maps authenticated Admin/Customer HTTP to use cases; `Application` owns orchestration, validation and narrow ports; `Domain` owns support invariants without dependencies on the other modules or EF; `Infrastructure` owns `CrmDbContext`, attachment adapter and owner-contract adapters; `Contracts` exposes only approved DTOs/queries or durable events. Two React apps retain their own routes and use shared packages. No direct SQL against owners, no internal handler references, no loopback through privileged HTTP, no cyclic edges, shared EF entities or cross-schema FK. Update the [module catalog](../../architecture/module-catalog.md) and architecture tests in implementation, not as an assertion of current capabilities.

```mermaid
flowchart LR
  B[Backoffice Admin scheme] --> P[CRM presentation]
  C[Customer App Customer scheme] --> P
  H[RY.Api composition] --> P
  P --> A[CRM application]
  A --> D[CRM domain]
  A --> I[CRM infrastructure adapters]
  I --> DB[(crm schema)]
  I --> Blob[Private support objects]
  I --> Id[Identity contracts]
  I --> People[Customers / Merchants / Organizations contracts]
  I --> Financial[Credit / Products / Risk / Orders / Lending / Payments / Settlement / Collections contracts]
  I --> Ops[Audit / Notifications contracts]
```

Arrows are runtime call directions, not application-to-infrastructure source dependencies. The host binds ports; published contracts are the only inter-module source edges. Source owners do not import CRM; a source can expose an operation state or publish an owner event. No Ledger integration is required and no financial write path is introduced. Use existing owner workflow and maker-checker for any actual financial action; CRM's case outcome is never proof an operation committed.

## Customer 360 composition

1. Operator enters a CRM purpose and uses Customers-owned bounded lookup (exact opaque ID/reference or authorized exact identifier; name/contact lookup only by explicit policy, no browse-all). Return minimal masked candidates; audit lookup/access without storing raw search terms. Resolve authorized customer scope before looking up any downstream records; protect against enumeration.
2. Load summary from Customers; resolve sections lazily via independent bounded owner calls, not an all-module fan-out for every list row. Application applies field allowlists in addition to the documented scope and owner relationship; contracts verify customer linkage for supplied IDs. UI only renders allowed sections. For tickets, CRM scope also constrains which internal CRM records are visible.
3. Use independently paged tabs with owner-provided ordering and validated filters. Return `asOfUtc` per successful section; no claim of cross-owner snapshot consistency. Missing/unavailable/denied are distinct: a source failure is not an empty list or zero, a successful empty response is, and denied sections omit all records and counts. Fail closed if Customers cannot establish the base relationship. Bound call duration and page size; retry reads only per existing policy, never fall back to another customer's data. Private responses are not stored in persistent browser caches or CRM projections in R1.

| Section | Responsibility and display |
|---|---|
| Profile and KYC | Customers: lifecycle, personal/contact data, KYC summary and separately gated review timeline. Document metadata and access separately authorized; no raw identity docs copied into CRM. |
| Organizations | Organizations: current/historical membership, status and applicable customer credit relationship; no organization roster or corporate balances. |
| Credit | Credit: applications and decision status, facilities and restrictions, available/reserved/utilized amounts and movements. Products supplies bounded product/version labels; Risk only authorized assessment status, not scores, models or evidence. |
| Purchases and refunds | Orders: purchases, cancellations and refund milestones; Merchants supplies identity/display labels. Requested, approved, executed and failed are distinct owner states. |
| Contracts and obligations | Lending: contracts, schedule, installments, next upcoming due, outstanding/overdue obligations and repayments. Owner defines as-of business date and totals; CRM never derives balances from lists or adds unlike amounts. Collections supplies customer-linked cases, not repayment schedules. |
| Payment evidence | Payments: customer-scoped intent/transaction outcomes and redacted evidence; Lending repayment allocation is a different fact. Pending and unknown are not success. Settlement is limited to role-authorized purchase-linked disputes in R2; never show merchant-wide financial data in Customer 360. |
| Support and audit | CRM: tickets, public conversations and separately authorized notes; richer interaction log in R2. Audit: allowlisted subject-filtered operational history under audit grant, not general Audit search or raw payloads. |

Display IRR source values as decimal-string `amountRial` and `currency: IRR`; parse with BigInt, present exact Toman including tenths through shared formatting. Render Persian/Jalali; persist UTC instants via `TimeProvider` and evaluate due dates/business-day rules in Asia/Tehran. Use minimum necessary data; [owner contract gaps](capability-map.md) are release dependencies, not promises that current admin HTTP can be called or reused as an internal contract.

## Delivery and failure boundaries

Versioned writes run in one local transaction per aggregate; append support history and Audit metadata on security/workflow actions using the established sequential transactional pattern. At implementation, review `backend/src/Host/RY.Api/BrowserSecurity.cs`: the route prefixes select the right schemes, but its atomic-command allowlist does not include CRM. Explicitly ensure all CRM business mutations roll back on non-success and do not send success before commit; test buffered output and expected denial audit separately. Download buffering requires a bounded byte cap. Object staging and scanning are separate steps; no external scanner/storage calls inside an enlisted business write. Use correlation and sanitized Serilog/OpenTelemetry metadata, never free text or PII dimensions.

For notices prefer the local Notifications contract in the same transaction. `Notifications/RY.Notifications/Infrastructure/Inbox.cs` requires an ambient transaction and deduplicates `(audience, recipient, kind, reference)`; using ticket ID alone would suppress legitimate repeated replies. Specify an additive notice event ID/dedup key and a separately authorized ticket navigation reference. If shared atomicity cannot be verified, persist a CRM delivery intent with stable event ID in the same write and use a bounded, idempotent relay after commit (opening a local transaction for the Notifications call). Never expose internal text in notices; delivery failure and controlled replay are separate from ticket status.
