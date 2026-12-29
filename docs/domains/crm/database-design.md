# Logical database design

Proposed `crm` schema, module-owned EF context, histories/migrations and privilege boundary, following [persistence conventions](../../architecture/overview.md#persistence-conventions). UUID `id`, lower snake_case plural tables, UTC `timestamptz`, explicit versions on mutable records. Only within-schema FK. Source references are opaque IDs verified through owner contracts; no replicated customer master, raw evidence, balance or journal tables.

```mermaid
erDiagram
  TICKET_CATEGORIES o|--o{ TICKET_CATEGORIES : parent
  TICKET_CATEGORIES ||--o{ TICKETS : classifies
  TICKETS ||--|{ TICKET_MESSAGES : contains
  TICKET_MESSAGES ||--o{ TICKET_ATTACHMENTS : protects
  TICKETS ||--|{ TICKET_HISTORY : records
  TICKETS ||--o{ TICKET_RELATED_ENTITIES : refers
  TICKETS ||--o{ CASE_TICKETS : links
  SUPPORT_CASES ||--o{ CASE_TICKETS : links
  SUPPORT_CASES ||--o{ CASE_EVIDENCE : restricts
  SUPPORT_QUEUES o|--o{ TICKETS : routes
  SUPPORT_TEAMS ||--o{ SUPPORT_QUEUES : owns
  TICKETS ||--o{ SLA_EVENTS : measures
```

| R1 storage | Key fields and access paths |
|---|---|
| `tickets` | `customer_id`, `reference`, category/subcategory, state, priority, source, current `assignee_id`, aggregate version, separate public revision and last-public-update time, creation/update/resolution/closure times and current outcome code. DB unique `uq_tickets_reference`; use generated fixed prefix + non-recycled sequence, gaps allowed, never an auth token. Index `(customer_id, created_at, id)`, `(assignee_id, status, updated_at, id)`, partial unassigned active `(priority, created_at, id)`, `(status, updated_at, id)` and filtered category lists as measured. |
| `ticket_categories` | Stable unique key, parent, Persian label, active/order; reject cycles and deeper nesting, deactivate instead of delete; serializable validation or row locking for hierarchy edits. |
| `ticket_messages`, `ticket_history` | `ticket_id`, author/actor and audience for messages, body or approved redaction marker; immutable typed event/outcome for history and aggregate version. Index `(ticket_id, audience, created_at, id)` on messages, `(ticket_id, version, id)` on history. Constrain parent visibility; audit metadata and business history serve different purposes. |
| `ticket_related_entities` | Unique per `(ticket_id, owner_module, entity_type, entity_id)`, link actor/time and validation lineage; reauthorize on use. Allowlisted owner/type pairs, not arbitrary URLs. |
| `ticket_attachments` | Upload principal/customer scope, optional message link until bound, opaque unique object key, display basename, verified media/signature, byte count, hash for integrity, scan status and timestamps. Index message and pending-expiry. One binding only; no exposure of storage key or pending files to other actors. |
| `operation_receipts` / delivery intents if needed | Unique `(actor_id, command_scope, idempotency_key)`, minimal normalized request digest, result ref, bounded retention; intent key also unique with retry/due status index. |

R2 adds team roster, queues, typed cases, case-ticket links, restricted case history/evidence, referrals, customer interactions, SLA policies/cycles/events. Index queues by state/priority/time, cases by customer/type/status/custodian, unique case-ticket pair and owner correlation per operation; SLA unique `(ticket_id, cycle, milestone)` and index deadlines for unresolved metrics. R3 adds versioned articles/templates, surveys and privacy-reviewed analytics rollups; don't create speculative R2/R3 tables in R1.

**Concurrency:** ReadCommitted CRM local transactions with configured optimistic version check; atomically update ticket, append message/history, bind verified attachments and write receipt/audit/notice intent as applicable. A claim requires both expected version and no assignee; losing writer gets `409`, clean rollback and fresh read. Receipt lookup after authorization precedes version check on exact replay; digest mismatch is `409`. Use server-owned version/ordering keys and bounded pagination. Storage upload is separately staged: quarantine, validate signature/size/count, fail closed on scanner outage, bind only clean object scoped to author and intended ticket/draft. Orphan cleanup and retention delete bytes with retries and audited tombstones. Downloads reauthorize every request, force safe attachment disposition, prohibit executable/archive content and never offer public URLs. Reuse an infrastructure pattern, not Customers' document table or private port.

**Retention:** Obtain approved per-kind schedules for public text, internal notes, attachments, incomplete uploads, cases, notices, audit and deduplication receipts; legal hold suspends purge. Define independently limited retention for audit metadata. Purge/redact through privileged scheduled and reviewable jobs with dry-run counts, audit and recoverable failure; consider backup expiry and prevent restore from re-exposing purged objects. No routine operator hard delete, no indefinite default, no foreign-owner retention changes.
