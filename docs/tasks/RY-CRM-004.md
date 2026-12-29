# RY-CRM-004: Backoffice Ticket Support Workspace

**Phase:** CRM Release 1. **Predecessor:** RY-CRM-003 ticket engine. **Candidate:** uncommitted; do not treat as deployed or accepted. The owner maintains backend API documentation and implementation report separately.

Deliver the Backoffice support workspace for ticket operations: dashboard, inbox, my tickets, unassigned queue, ticket-only intake and ticket detail. UI routes are `/crm`, `/crm/tickets`, `/crm/tickets/mine`, `/crm/tickets/unassigned`, `/crm/tickets/new` and `/crm/tickets/:id`. Each route has an independent permission grant; route visibility never replaces API authorization. All ticket routes require ticket-read authorization and server-side effective visibility/custody. Do not increase owner Customer grants for ticket-only flows.

Dashboard totals must use the exact same visibility predicate as ticket reads, not broader status counts. Intake uses an approved, verified exact-ticket customer lookup via `POST /api/v1/admin/crm/tickets/customer-lookup`. Assignee options are limited to operators eligible for ticket custody; presenting an option does not grant owner-resource access. Respect independent action grants for create, public reply, internal note read/write, assignment/claim, transitions, classification/priority and history. Internal notes never enter public conversation data.

Keep workspace behavior within CRM-owned ticket projections and published owner contracts. Preserve scope-safe missing responses, masked labels, safe errors, no-store private data, expected-version/idempotent mutation behavior and keyboard/mobile RTL usability. Do not add attachments, related entities, queue/team management or customer-facing ticket behavior unless separately authorized and implemented.

Deliverables: [Backoffice UI contract](../domains/crm/backoffice-ui.md), [support workspace contract](../domains/crm/backoffice-support-workspace.md), and deferred [workstation QA](qa/RY-QA-CRM-004.md). No QA execution is claimed by this task document.
