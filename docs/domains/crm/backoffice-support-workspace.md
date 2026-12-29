# Backoffice Support Workspace

RY-CRM-004 workspace comprises `/crm` dashboard, `/crm/tickets` inbox, `/crm/tickets/mine`, `/crm/tickets/unassigned`, `/crm/tickets/new` intake and `/crm/tickets/:id` detail. A route is independently granted: permission to one page does not authorize another. Ticket visibility and every action are enforced by the server, not by navigation or supplied IDs.

## Access and data boundaries

- Ticket routes require `crm.tickets.read` and the route-specific grant. Mutations additionally require the applicable action permission (`crm.tickets.create`, `.reply`, `.internal_read`, `.internal_write`, `.assign_self`, `.assign`, `.manage`, `.resolve`, `.close`, `.priority`, `.category`, `.supervise`, `.history`). Category administration uses the distinct `crm.categories.manage` grant.
- Effective ticket access is resolved from the authenticated operator, explicit customer scope and ticket custody. Supervisory access is explicit and reasoned where required. No ticket-only operation requires, grants or changes owner Customer privileges.
- Dashboard counts must be computed with the same effective visibility predicate as ticket reads. Inaccessible rows must not affect totals, badges, empty states or filtered links.
- Intake permits only approved, verified, exact-customer lookup through `POST /api/v1/admin/crm/tickets/customer-lookup`; the lookup is ticket-purpose-specific and does not widen Customer 360 lookup or owner access. Do not expose a customer directory or free-text cross-customer search.
- Assignee options are limited to active eligible operators that can receive the ticket under current custody rules. An option is not a grant to read customer-owned resources; validate eligibility and scope again on assignment.
- Customer labels and verification status come from approved owner contracts. Do not read owner schemas directly, fabricate successful lookup, or treat CRM ticket scope as an owner authorization.

## Page contract

| Route | Responsibility | Required behavior |
|---|---|---|
| `/crm` | Scoped dashboard | Only visible-ticket counts; links preserve allowlisted filters and require the destination route grant. |
| `/crm/tickets` | Main ticket inbox | Paged ticket search/filter; stable server visibility; no unauthorized counts or unrestricted message search. |
| `/crm/tickets/mine` | Current operator's work | Server derives current-operator assignment; ignore caller attempts to widen assignee scope. |
| `/crm/tickets/unassigned` | Eligible claim queue | Only unassigned tickets in effective custody; claim requires its own grant and current eligibility. |
| `/crm/tickets/new` | Ticket intake | Exact approved/verified ticket-only lookup, then create with create grant; no fabricated customer or ticket success. |
| `/crm/tickets/:id` | Authorized ticket detail | Scope-safe read; public conversation and internal notes use separate grants and payloads; actions enforce their own permission, expected version and idempotency. |

Use the common shell and shared UI, fa-IR RTL, text-visible status, isolated Latin identifiers, keyboard focus, responsive layouts and no-store private responses. On a conflict preserve unsent form data and require refresh; never blindly retry a mutation. Denied, missing and out-of-scope responses must not disclose object existence. The current candidate is uncommitted; this contract is not evidence of deployment, acceptance or completed QA.
