# Ticket state machine

Assignment (none or active eligible operator) and escalation (R2) are orthogonal; `Assigned`, `Escalated` and `Reopened` are not stored statuses. Reopen is an audited transition to `Open`. Queue moves never silently resolve a ticket. `New` is persisted intake, `Open` is triaged, `InProgress` is active work. A public reply is not itself a resolution.

```mermaid
stateDiagram-v2
  [*] --> New
  New --> Open: Triage
  Open --> InProgress: Start
  InProgress --> WaitingForCustomer: Public clarification
  WaitingForCustomer --> InProgress: Reply or resume
  InProgress --> WaitingForInternal: Handoff
  WaitingForInternal --> InProgress: Resume
  InProgress --> Open: Supervisor returns to triage
  WaitingForCustomer --> Open: Supervisor returns to triage
  WaitingForInternal --> Open: Supervisor returns to triage
  InProgress --> Resolved: Record outcome
  Resolved --> Open: Reopen
  Resolved --> Closed: Confirm or expire
  New --> Cancelled: Withdraw or invalidate
  Open --> Cancelled: Withdraw or invalidate
  InProgress --> Cancelled: Supervisor invalidation
  WaitingForCustomer --> Cancelled: Supervisor invalidation
  WaitingForInternal --> Cancelled: Supervisor invalidation
```

All operator actions require object scope plus the listed [permission](permission-model.md); customers act on their own requests only. Commands append history with actor/server role, previous/new state, version, UTC timestamp, reason and correlation; public history only exposes approved customer-safe milestones, never internal actor IDs/reasons. Notifications below are in-app and deduplicated; no external delivery in R1.

| From → To | Actor, guard and required data | Notice / R2 clock |
|---|---|---|
| Create → New | Owner customer or scoped `Ticket.Create` operator; active category, initial public body, valid customer and vetted references. Operator records source; priority defaults Normal; customers do not set it. | Receipt to customer (avoid duplicate toast/notice copy); start first-response and resolution cycles. |
| New → Open | `Ticket.Manage`; confirm category/priority and recorded triage. Can remain unassigned. | No customer notice required; clock continues. |
| Open → InProgress | `Ticket.Manage`; must be assigned to acting agent unless scoped supervisor acting explicitly. | No required notice; clock continues. |
| InProgress → WaitingForCustomer | `Ticket.Manage` plus `Ticket.Reply`; require a new public request for clarification in the same mutation. | Notify for new reply; pause resolution if policy permits, never pause first response. |
| WaitingForCustomer → InProgress | Customer public reply atomically resumes; scoped `Ticket.Manage` may resume with internal reason. | Route customer reply to assigned work view; resume paused clock once. |
| InProgress → WaitingForInternal → InProgress | `Ticket.Manage`; require destination/reason at handoff and outcome reason at resumption. No auto-resolve. | No customer notice for internal handoff; clocks continue. |
| InProgress → Resolved | `Ticket.Resolve`; require resolution code and customer-safe outcome (public message) in same mutation. If referencing an owner outcome, verify it; no assertion of money movement from CRM status. | Notify; stop current resolution cycle. An explicit public operator reply or resolution message qualifies for first response; acknowledgments, notes and system notices do not. |
| Resolved → Open | Owner or `Ticket.Manage` within approved window, explicit reason and customer-facing reopen reason when customer initiated. Clear current resolution fields but retain history; keep eligible assignee only. Reply to Resolved uses explicit reopen, not an ordinary reply. | Notify customer when operator reopens; alert assigned work view for customer reopen. Start new resolution cycle; preserve original first response. |
| Resolved → Closed | Owner confirms or scoped `Ticket.Manage` with reason; later a system command may close at approved window expiry using version guard and system actor. | Record final closure, notify for operator/system action; no new SLA cycle. |
| Active → Cancelled | Owner may withdraw only `New`/`Open` with reason; `Ticket.Supervise` may invalidate `New`/`Open`/`InProgress`/either Waiting with reason, and optional duplicate ticket link restricted to same customer. | Customer notice for operator cancellation; stop and report separately from resolved. |

`Closed`/`Cancelled` are terminal: create a linked new request if follow-up is needed and the relationship is authorized. Public replies accepted in New/Open/InProgress and either Waiting state (only customer reply in `WaitingForCustomer` changes state); neither notes nor attachments alone change state. Internal notes on active or Resolved tickets require `Ticket.InternalWrite`; no ordinary conversation mutation on terminal tickets. Only `Ticket.AssignSelf` can claim an unassigned eligible ticket; `Ticket.Assign` can reassign/unassign with reason. Do not leave active-work or waiting tickets unassigned: reassign atomically or return to triage via supervisor `InProgress`/waiting → `Open` with audited reason (clocks continue or resume). A deactivated agent cannot act; supervisors see stale assignments and repair via that rule. Invalid transition, stale version or occupied claim returns conflict, not a silent overwrite. Default window, expiry automation and SLA durations require approval before use.
