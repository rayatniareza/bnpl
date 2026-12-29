# Ticket state machine

CRM-003 retains `New` as intake, distinct from triaged `Open`. Creation uses Normal priority and no assignee. Assignment and priority are not states. No API accepts arbitrary status values. No automated closure, reopening, notifications, or SLA automation.

```mermaid
stateDiagram-v2
  [*] --> New
  New --> Open: triage
  Open --> InProgress: start
  InProgress --> WaitingForCustomer: wait_customer
  InProgress --> WaitingForInternal: wait_internal
  WaitingForCustomer --> InProgress: resume
  WaitingForInternal --> InProgress: resume
  InProgress --> Resolved: resolve
  Resolved --> Closed: close
  InProgress --> Open: return_to_open
  WaitingForCustomer --> Open: return_to_open
  WaitingForInternal --> Open: return_to_open
  New --> Cancelled: cancel
  Open --> Cancelled: cancel
  InProgress --> Cancelled: cancel
  WaitingForCustomer --> Cancelled: cancel
  WaitingForInternal --> Cancelled: cancel
```

| Action | Required business data |
|---|---|
| Create, triage | An authorized customer with approved Customers verification, active category, subject and initial public body; optional intake reason. Operator uses the explicit triage command to move to `Open`. |
| Start | Ticket has an assignee. Ordinary actors must be that assignee; a scoped supervisor may operate on assigned work. |
| Wait for customer / internal team | Public clarification body for customer waiting; internal handoff reason for internal waiting. |
| Resume | Explicit reason for an operator-issued resume. |
| Resolve | Resolution code and public outcome in the same mutation. A support resolution does not confirm a financial operation. |
| Close | Only `Resolved` can close, explicitly, with a reason. |
| Cancel / return to `Open` | Scoped supervisor and reason. `return_to_open` allows an operator to resolve stale assignment without leaving in-progress or waiting work unassigned. |

`Closed` and `Cancelled` are terminal. Public replies are independent of transitions and internal notes cannot transition the ticket. `Resolved` is not open for ordinary public replies; notes can still document work until closure. Unassignment is rejected for in-progress or waiting work. The server persists successful history events with the actor, version, UTC timestamp and applicable state, assignment and reason. See [ticket permissions](permission-model.md#implemented-ticket-access) for action grants, and [ticket management](ticket-management.md) for retry behavior.

**Product Owner decisions outstanding:** confirm whether intake should ever skip `New`; approve the eligible actors, reason and window for reopening `Resolved` requests; approve whether and when customers without approved verification can submit account/KYC complaints. No deadline, exception, or customer transition is enabled by CRM-003.
