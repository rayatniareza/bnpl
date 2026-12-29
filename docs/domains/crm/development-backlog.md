# CRM implementation backlog

Each slice is independently scoped, not pre-authorized. Shared rules: use the [architecture](architecture.md), [permissions](permission-model.md), [API](api-design.md) and workstation [QA](qa-plan.md); add automated tests within each engineering task but keep acceptance execution separate. No cross-schema access, owner financial writes, real providers, or alternate customer master. Preserve exact IRR/Toman and time semantics in any display. Update implementation inventory and record actual checks in slice reports. Relative sizes indicate engineering effort, not staffing estimates.

## RY-CRM-002: Customer 360 Workspace (L)

- **Objective/scope:** Deliver bounded lookup, profile and independently paged owner sections per [field matrix](architecture.md#customer-360-composition), plus authorized Backoffice 360 shell. No ticket mutations, cases, broad browsing or financial projection. Adapt published contracts or add owner-owned queries only after signoff.
- **Modules/dependencies:** Identity, Customers, Organizations, Merchants, Credit, Products, Risk, Orders, Lending, Payments, Collections and Audit; owner field/access contract signoff before each slice. Can start without 003; ticket/note tabs integrate when 003 query seam exists; interaction tab is 010 scope; Settlement is 007 scope.
- **Rules/controls:** Require lookup purpose and object scope before fan-out; separate sensitive grants, mask PII, validate each reference and audit without raw search terms. No owner mutation, balance calculation or local store of source facts.
- **Deliverables/acceptance:** Approved contract inventory, section APIs/adapters, accessible Persian RTL view with correct source values and dates; explicit denied, empty, missing and unavailable states; no seed/mock substitution for missing contracts.
- **Automated tests:** Owner contract/API fixture reconciliation, scope and section redaction, customer lookup normalization, exact amounts through BigInt, bounded paging/failure isolation, component states and browser deep links.

## RY-CRM-003: Ticket Management Engine (L)

- **Objective/scope:** CRM module/persistence, taxonomy, ticket domain/state, messages/history/notes, staged attachments, simple optional assignment, safe related entities and notices. No Backoffice/Customer screens, persisted teams/queues, SLA or formal cases.
- **Modules/dependencies:** Identity, Customers, Notifications, Audit, approved reference owners; review shared schema/contracts with 002 (no dependency on 002 implementation). Needs retention, assignment, reopen and attachment decisions.
- **Rules/controls:** Follow [lifecycle](ticket-state-machine.md); permission/scope per route, append-only audience, server actor, private clean files and version conflict, no refund or credit action from a link.
- **Deliverables/acceptance:** Mappings/migrations for CRM only, tested lifecycle and endpoints, active configurable category hierarchy and safe timeline, atomic create/history and single-winner claim, idempotent public reply/creation.
- **Automated tests:** State matrix units, PostgreSQL persistence/concurrency/idempotency and audit, invalid/cross-customer links, note/attachment authorization, upload validation, architecture and host policy metadata.

## RY-CRM-004: Backoffice Customer Support Workspace (M)

- **Objective/scope:** Build R1 dashboard, ticket worklists and detail, public/internal composers, filters, assignment, attachment UX, category settings, links to 360. Do not duplicate 002's sections or expose future placeholders.
- **Modules/dependencies:** CRM, Identity, Notifications and shared UI; consumes 003 API and 002 linking/lookup surface, can develop compatible slices against agreed contracts.
- **Rules/controls:** Permission-filter routes and actions, preserve user draft on conflicts, separate audiences and use safe display; source entity links never grant access or edit finance.
- **Deliverables/acceptance:** [Backoffice inventory](backoffice-ui.md) R1 screens operational; dashboard scope matches lists, ticket state/assignment reflect server, category deactivation does not erase historical labels.
- **Automated tests:** Component list/filter/paging/empty/error states, permission denial and deep link, draft/conflict and visibility testing, synthetic end-to-end staff flow.

## RY-CRM-005: Customer App Support Integration (M)

- **Objective/scope:** Authenticated mobile support entry, create/list/detail/public conversation and attachment flow. No staff tools, case evidence, provider integration or new app.
- **Modules/dependencies:** CRM, Customers/Identity, Notifications and existing Customer App/shared UI; 003 customer contract and persisted paths needed for acceptance; does not depend on 004.
- **Rules/controls:** `/me` ownership, safe related-entity options only, public-only revisions and permitted transitions; no internal fields, notes, assignment, incidental cached data or implied financial outcomes.
- **Deliverables/acceptance:** [Customer inventory](customer-app-ui.md) screens, responsive fa-IR search/filter and persisted public replies; upload pending/rejected and unavailable states reliable; unauthorized ID indistinguishable from missing.
- **Automated tests:** Frontend route/session, form/revision/failure states, Playwright submit/refresh/reply/reopen and files on mobile, direct API two-customer denial.

## RY-CRM-006: Case & Complaint Management (L)

- **Objective/scope:** Typed restricted case aggregate for investigations and formal complaints, workload/custody, evidence, linked tickets, review, customer-safe update and complaint registrations/outcome reporting substrate. Dispute-specific validation/referrals belong to 007; no formal SLA policy engine.
- **Modules/dependencies:** CRM, Identity, Customers, Audit, Notifications; 003 ticket/ref attachment contracts, legal retention and complaint workflow signoff. May parallel 008; use same-customer links, no queue dependency.
- **Rules/controls:** Registration/type checklist and explicit rationale, review grant, evidence access distinct from ticket read, no automatic case/ticket synchronization or owner record modification.
- **Deliverables/acceptance:** Case/complaint APIs, persisted timeline and Backoffice flows; officers can register, investigate and close with required evidence/review/customer notice; ordinary ticket not counted as complaint.
- **Automated tests:** Case valid/invalid transitions, same-customer linking, evidence grants and withdrawal, version conflicts, independent ticket state, complaint cohort and browser role flow.

## RY-CRM-007: Dispute Resolution (L)

- **Objective/scope:** Typed dispute intake, relation validation, restricted customer-safe updates and tracking of owner referral/status. No direct financial execution, approval or reversal.
- **Modules/dependencies:** 006 plus CRM/Identity/Audit and approving relation/operation owners (Customers, Merchants, Organizations, Credit, Orders, Lending, Payments, Settlement). No automated referral without approved owner contract.
- **Rules/controls:** Allowlist type and ownership chain, scope settlement per purchase, preserve maker-checker, dedup and track pending/rejected/owner-confirmed separately, retain verified receipt ID not raw finance payload.
- **Deliverables/acceptance:** Disputes UI/API and contract mapping/manual handoff; invalid links denied, absent owner operation remains pending/manual, owner-confirmed status correlates to correct reference only.
- **Automated tests:** Relation matrix for all supported reference types, evidence/scope denial, referral retries/replay and ambiguous result, synthetic owner state contract/Playwright flows, no owner write from unauthorized CRM path.

## RY-CRM-008: Agent Assignment & Support Queues (M)

- **Objective/scope:** Extend 003 assignment with persisted teams/queues, roster, eligibility, workload and routing history/admin. No SLA clock or Identity/tenant redesign.
- **Modules/dependencies:** CRM, Identity, Audit and 003 assignment; approve defaults and migration of unassigned work to monitored queue. Can parallel 006.
- **Rules/controls:** Active operator, checked destination scope and current membership, auditable reassign/return-to-triage, independently version changes; no implicit privilege/financial state change.
- **Deliverables/acceptance:** Queue/team endpoints and screens, routing and monitored fallback, concurrency-safe claim, immediate scope revocation on transfer and workload counts matching scope.
- **Automated tests:** PostgreSQL concurrent assignment/transfer, deactivation and revocation, scope-safe lists/aggregates, roster validation, component/browser supervisor and agent views.

## RY-CRM-009: SLA & Escalation Management (L)

- **Objective/scope:** Versioned policies and business calendar, clocks, replayable threshold detection/escalation, supervisor review and ticket indicators. No complaint regulatory deadlines without separate signoff, no external messages.
- **Modules/dependencies:** CRM, Audit, Notifications as appropriate; 003 history and 008 queue scope; approve calendar, thresholds, pause and escalation rules.
- **Rules/controls:** First response/public author semantics, separate resolution cycles, qualifying pause only, dedup notification and override reason, use `TimeProvider` and Tehran; never mutate finance or confuse escalation with state.
- **Deliverables/acceptance:** Policy/worker/API/UI deliver deterministically correct deadlines and audit; overdue recovery does not double-escalate; policy changes do not silently rewrite prior cycles.
- **Automated tests:** Calendar/holiday/UTC-boundary and clock-table units, concurrency/replay/catch-up integration, scoped configuration and browser milestone evidence.

## RY-CRM-010: Interaction & Communication History (M)

- **Objective/scope:** Record authorized phone/SMS/email metadata and safe notes; merge chronology with in-app public conversations by permission, support Customer 360 timeline. No delivery-provider connection, unrestricted transcript or call recording.
- **Modules/dependencies:** CRM, Identity, Customers, Audit, optional Notifications read contract; 003 ticket linking, 002 section composition, approve field/consent/retention policy.
- **Rules/controls:** Record channel/direction/time/outcome, source and author; mask contact data, validate same-customer ticket link, separate internal content; no impersonation, financial mutation or domain-state inference from contact records.
- **Deliverables/acceptance:** Persisted interaction API and Backoffice page/360 section with paging and channel filters; failed/unknown delivery distinct, manual log not proof of verified delivery.
- **Automated tests:** Persistence, filter/ordering, same-customer linkage and access, no logs/leakage, RTL timeline browser path.

## RY-CRM-011: Knowledge Base & Support Analytics (L)

- **Objective/scope:** Versioned KB and templates with audience/review/publish/archive, metric reports and approved CSAT collection. External comms and AI require separate implementation authorization; no live cross-schema BI, automated publication or financial reporting.
- **Modules/dependencies:** CRM, Identity, Audit and optional Reporting via approved durable contracts; 003 base events; 006/008/009/010 milestone dependencies for relevant metrics. Approve privacy/suppression, CSAT and content policy.
- **Rules/controls:** No PII in articles; templates create drafts; constrain metric cohorts and dimensional access; one valid survey per eligible ticket; no owner writes or unverified accounting metrics.
- **Deliverables/acceptance:** Backoffice knowledge/reports, eligible public FAQ/survey, reproducible [metrics](release-scope.md#metric-definitions-r3-basic-count-subset-r1) with denominator/freshness, audience-safe export only if approved.
- **Automated tests:** Article publish/archive and audience, template manual send, snapshot cohort/golden metrics including zero-denominator and late events, CSAT isolation/idempotency, permission revocation and UI flows.
