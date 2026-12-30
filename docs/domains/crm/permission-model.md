# Permission model

## Implemented ticket access

RY-CRM-004 uses ticket read for the dashboard and ticket inbox routes, ticket read plus create for exact verified-customer lookup, and ticket read plus assign for eligible destinations. Neither helper uses the owner-module directory or a financial grant. Customer 360 routes and links remain separately gated. Creating with an explicit priority requires `crm.tickets.priority`; omitting it keeps the engine default.

The operator must be a ready Admin and hold `crm.tickets.read` plus the applicable action grant. CRM's explicit customer allowlist is necessary even for root and supervisors. For a scoped customer, ordinary operators see unassigned or self-assigned tickets; `crm.tickets.supervise` permits scoped oversight of tickets assigned to others. Assignment neither changes that scope nor grants a customer relationship. The destination must be explicitly scoped for that customer and an active ready operator with `crm.tickets.read`, rechecked through Identity. No owner Customer, Lending or other grants are required for ticket-only operations; Customer 360 still independently requires `customers.read` plus `crm.customers.read`.

| Operation | Additional grant(s) |
|---|---|
| Create; public reply | `crm.tickets.create`; `crm.tickets.reply`, respectively |
| Read notes; add note | `crm.tickets.internal_read`; `crm.tickets.internal_write`, independently |
| Claim; assign/reassign/unassign | `crm.tickets.assign_self`; `crm.tickets.assign`, respectively, plus custody |
| Triage/start/internal wait/resume | `crm.tickets.manage` |
| Wait for customer / resolve | `crm.tickets.manage` / `crm.tickets.resolve`, respectively; both require `crm.tickets.reply` for the public message |
| Close; cancel or return to triage | `crm.tickets.close`; `crm.tickets.supervise` and `crm.tickets.manage`, respectively |
| Edit priority/category; history | `crm.tickets.priority`, `crm.tickets.category` as requested; `crm.tickets.history` for status and assignment history |
| Active category options / category config | Ticket read or category manage for options. `crm.categories.manage` for config and inactive options. |

No reopening grant is enabled. No note permissions or operations apply to customer-facing DTOs. Existing Identity grants do not automatically add ticket capabilities to non-root staff roles. This release adds no customer portal, role auto-assignment, or scope administration.

## Broader design

## RY-CRM-005 customer support boundary

Customer access uses the authenticated Customer policy and server-resolved current profile at `/api/v1/customers/me/support`; there are no CRM Admin permission codes or caller-selected customer scope. Every list, create, detail and public-message operation is restricted to that profile's own ticket. Creation is allowed only when the approved server-side Customers verification/eligibility predicate succeeds; this is not a user-provided claim, a new KYC decision, or permission to expose the verification record. Ticket ownership does not grant access to unrelated owner resources.

Only public conversation is readable/writable. Internal notes, staff identity, assignment, internal timestamps/revisions/counters and staff-only fields are excluded. Customer creation/reply uses persisted idempotent commands; a receipt or success response is not emitted before the transaction commits. No unread/read-receipt capability, reopen grant, customer transition command, attachments or notification grant is enabled by RY-CRM-005. Customer API paths and grants are distinct from Admin `crm.tickets.*` grants.

## Broader design

For live RY-CRM-002 routes, apply the [Customer 360 contract](customer-360.md#api): existing owner grants plus explicit CRM grants and per-operator configured customer IDs, no root or support-pool bypass. The broader role and queue proposals below are not provisioned by RY-CRM-002.

Reuse Identity Admin policies (`Admin`, `ready=Admin`, current permission claims) and Customer policy with server-resolved profile. Register only permissions implemented by a release in Identity's `Domain/Permissions.cs`; default deny, no implicit grants via admin login, assignment, role title or selecting customer/queue ID. Below, aliases are spec shorthand; register stable lower-case dotted codes. Role bundles are proposals, not grants; object and field checks apply to every API incl. downloads, counts, search, history and deep links.

Review system-role behavior before registering codes: `IdentityDbContext` grants the root system role the entire catalog dynamically, while the existing `CustomerSupport` role has only Customer/KYC reads. Do not silently seed operational or sensitive CRM grants into existing roles. Root is not an implicit CRM object-scope grant; document break-glass scope and audit separately if approved.

| Aliases | Proposed codes and checks |
|---|---|
| Ticket.Read, Create, Manage, Reply, Resolve | `crm.tickets.read`, `.create`, `.manage`, `.reply`, `.resolve`; operate on authorized customer/work scope; Reply is public only. |
| Ticket.AssignSelf, Assign, Supervise | `crm.tickets.assign_self`, `.assign`, `.supervise`; self-claim unassigned eligible ticket only; enforce destination scope and active operator; supervised overrides reasoned. |
| Ticket.InternalRead / InternalWrite | `crm.tickets.internal_read`, `.internal_write`; grant separately from public read/write; no internal DTO reused in Customer App. |
| CustomerLookup, CustomerRead | `crm.customers.lookup`, `.read`; purpose, scope and minimal masked results. Add separate `crm.customers.pii_read` for approved unmasking. |
| Finance, Kyc, Documents, Risk, OwnerAudit | `crm.customers.financial_read`, `.kyc_read`, `.documents_read`, `.risk_read`, `.audit_read`; each also requires appropriate existing owner authorization where defined (e.g. Customers document view and Audit read); never proxy raw admin data. No `audit.read_sensitive` equivalence. |
| Attachments, Timeline, Dashboard, Categories | `crm.attachments.read`, `.upload`; inherited parent visibility plus ticket scope. `crm.history.read`, `crm.dashboard.read`, `crm.categories.manage` separately. Active category options available to authorized intake without configuration grants. |
| Specialist and configuration | R2 `crm.cases.read/manage/review`, `crm.complaints.read/manage`, `crm.disputes.read/manage/refer`, `crm.cases.evidence_read`, `crm.queues.manage`, `crm.teams.manage`, `crm.sla.manage`, `crm.interactions.read/write` (slash here denotes distinct codes). Typed case read/manage requires both base and typed grant. Settlement evidence needs explicit `crm.disputes.settlement_read` plus owner grant. R3 `crm.knowledge.read/edit/publish`, `crm.reports.read`, `crm.reports.export`. |

| Persona | Default responsibilities (minimum proposed bundle) |
|---|---|
| Customer Support Agent | Scoped lookup/profile and ticket read/create/triage/reply/resolve/self-claim; approved internal note grants independently. |
| Senior Support Agent | Agent plus permitted escalated investigations at R2; financial and evidence grants reviewed explicitly. |
| Support Supervisor | Scoped assignment/supervise, operational history/dashboard and, later, queue/team and case review; no automatic KYC or financial access. |
| Complaint Officer | Typed complaint handling, evidence and governed customer updates via ticket; no automatic dispute approval. |
| Dispute Officer | Typed disputes/evidence and referral only, subject to owner rights; no CRM refund authority. |
| Contact Center Agent | R2 interactions record/view within scope, limited customer lookup and agent-created intake; no impersonation. |
| CRM Administrator | Category and later routing/SLA/config management; no automatic ticket contents, customer PII or Identity administration. |
| Support Auditor | Read-only scoped history, customer audit and approved sensitive grants; no edits or global raw audit access. |
| Customer | Own public messages/status/attachments, create/reply/reopen/withdraw/confirm within lifecycle, no CRM Admin codes. |

**Object scope:** R1 uses a single explicitly provisioned support pool (no org tenancy); for tickets, agents may read eligible unassigned work in the pool and their own assignments; supervisors/support auditors may access assigned work only in granted scope. Eligibility for 360 lookup/read requires explicit support-pool customer scope plus purpose; propose platform-wide support eligibility in that pool for R1 subject to owner approval, not cross-portal access. Audit unassigned preview with masked summary, authorize detail separately. R2 replaces the virtual pool filter with current team/queue and restricted case custody; a transfer immediately invalidates former operator access unless independently granted. Access to another module's resource requires the current actor's approved support projection and validated customer relationship. Authenticated but globally unauthorized → 403; out-of-scope supplied object ID → indistinguishable 404. Caller-provided customer/author IDs do not authorize actions.

**Sensitive handling:** mask national ID, contacts, PAN/account/provider details by default; never expose tokens or full payment instrument credentials. Log sensitive views, downloads, denied access outcomes and lifecycle/config/referral actions with actor, target, reason and correlation, not message content or search terms. Do not mix internal note counts, previews, authors, notification payloads or attachment IDs into public data. Use explicit scheme/origin/CORS metadata, CSRF on mutations (incl. upload), no-store private responses, bounded search/evidence exports, per-principal rate limits and permission-aware query invalidation on logout/session changes. No impersonation token, delegated customer session or unrestricted export.
