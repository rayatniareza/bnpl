# CRM domain model

| Aggregate or concept | Ownership and invariants | Release |
|---|---|---|
| Ticket | One immutable customer subject, public reference, category/subcategory, priority, lifecycle, optional active operator assignment, version and timestamps. Source and actor derived from principal; initial public message is mandatory. Aggregate controls transitions, resolution and changes to assignment/classification. | R1 |
| TicketMessage / InternalNote | Append-only chronological entries; Public and Internal are immutable audience choices, with explicit author and time. InternalNote is a semantic type/view over the message model, not an independent customer-visible entity. Redaction is a restricted audited retention action, not editing or changing visibility. Page history independently; do not hydrate entire thread to mutate ticket. | R1 |
| TicketAttachment | Private object metadata and authorization lineage through message audience; upload lifecycle independent of ticket transitions. Visibility inherits immutable parent. | R1 |
| TicketAssignment / TicketStatusHistory | Append-only changes (previous/new values, actor, reason, time and version); current assignee/status on ticket; history is not a second source of current state. | R1 |
| TicketCategory | Config aggregate for parent/subcategory and active state. Stable keys; inactive categories remain visible on historical tickets and cannot be selected for new classification. Prevent cycles; R1 supports two levels. | R1 |
| SupportQueue / SupportTeam | Routing, team roster and queue membership; active Identity operators only. One queue on ticket plus optional assignee; queue/team scope is not a role or tenant. R1 lists unassigned without queue records. | R2 |
| SupportCase (Investigation / Complaint / Dispute) | Separate aggregate from Ticket to keep restricted evidence, independent custody, outcome and approvals out of the conversation. One shared typed case state model with type-specific intake/validation and confidential evidence, not three competing implementations. Link one or more same-customer tickets; a ticket can link multiple independently reviewed matters. Case doesn't inherit customer visibility or auto-close tickets. | R2 |
| CustomerInteraction | Operator-recorded channel, time, direction, outcome and optional ticket link; no audio, provider secrets or unrestricted transcript. In-app conversation remains in Ticket. | R2 |
| SLAConfiguration / SLAEvent / Escalation | Versioned policy and calendar; persist milestone outcomes and escalation events. Escalation is an independent flag/record, not a ticket state. | R2 |
| KnowledgeArticle / ResponseTemplate | Separately versioned content, drafting/review/publishing/archiving, category and audience; template inserts an editable draft, never sends automatically. | R3 |
| CustomerSatisfactionSurvey | One token/eligibility record per eligible closed ticket, one valid response, no anonymous cross-customer access. Product decides scale and invitation period. | R3 |

Value objects: TicketReference, CategoryKey, Sensitivity/Audience, Priority (`Low`, `Normal`, `High`, `Urgent`), ResolutionCode, RelatedEntityRef (owner/type/opaque ID) and reason code; no new generic kernel types. Narrow persistence ports for mutable tickets, categories and later cases/routing plus purpose-specific read queries (no generic repository). Application policies/services handle operator eligibility, owner reference validation, Customer 360 composition and attachment access; state and classification invariants remain in the domain. Publish no speculative contracts: introduce minimum `SupportTicketSummary` query only for an approved consumer; later publish versioned ticket/case milestone events for reporting when durable delivery is required. Customer/App HTTP DTOs are not module contracts.

```mermaid
classDiagram
  Ticket "1" --> "*" TicketMessage
  TicketMessage "1" --> "*" TicketAttachment
  Ticket "1" --> "*" TicketHistory
  Ticket --> TicketCategory
  Ticket "1" --> "*" RelatedEntityRef
  SupportCase "*" --> "*" Ticket
  SupportCase --> CaseEvidence
  SupportCase --> RelatedEntityRef
  Ticket --> SupportQueue
  SupportQueue --> SupportTeam
```
