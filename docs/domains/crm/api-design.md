# CRM HTTP API

## Implemented ticket API

RY-CRM-004 adds three workspace reads below. It does not replace the ticket command API or require a new migration.

| Workspace route relative to Admin CRM | Contract |
|---|---|
| `GET /dashboard` | `crm.tickets.read`; returns `counts` keyed by canonical status (including zero counts), `mine`, `unassigned`, and up to ten `recent` tickets. Counts and activity use the same scope and custody predicate as the inbox. |
| `POST /tickets/customer-lookup` | `crm.tickets.read` + `crm.tickets.create`; exact `{customerId}` UUID in the body, returning only `{id,customerNumber,maskedMobile}`. Valid but missing, unverified or out-of-scope targets share 404. Uses Admin CSRF; this read does not require `Idempotency-Key`. No owner grant is added. |
| `GET /tickets/{id}/assignee-options` | `crm.tickets.read` + `crm.tickets.assign`; ticket custody and scope, and destination checks through Identity and CRM. Returns bounded `{id,label}` options with UUID labels. Assignment still revalidates the destination on write. |

Intake optionally accepts `priority` with `crm.tickets.priority`; omission retains `Normal`. `GET /tickets/{id}/history?kind=classification` exposes already persisted before/after category and priority under the existing history grant. The category write and classification routes remain PUT. Both POST and PUT command calls carry the stable operation key.

CRM-003 uses `/api/v1/admin/crm` with the existing Admin origin, session and CSRF controls. There are no Customer routes. Application errors return sanitized Problem Details. Scope and custody are required; inaccessible ticket objects and missing IDs are indistinguishable as 404. See [ticket grants](permission-model.md#implemented-ticket-access).

| Route (relative) | Contract |
|---|---|
| `GET /tickets` | Filter by exact `reference`, `customerId`, `status`, `priority`, `category`, `assigneeId`, `assignment`, `mine`, `createdFrom/To`, `activityFrom/To`; bounded `page`/`pageSize`. Scope and custody precede pagination. |
| `POST /tickets` | `customerId`, `categoryCode`, `subject`, `body`, `reason`; server assigns author, source, status and priority. |
| `GET /tickets/{id}` | Ticket summary plus operational fields; no embedded conversation or notes. |
| `GET/POST /tickets/{id}/messages` | Paged public conversation; append takes `body`, `version`. |
| `GET/POST /tickets/{id}/internal-notes` | Separate paged internal feed; append takes `body`, `version`. |
| `POST /tickets/{id}/assignment` | `operation` (`claim`, `assign`, `unassign`), `assigneeId` and `reason` where applicable, `version`. |
| `POST /tickets/{id}/transitions` | `action`, `reason`, `body`, `resolutionCode` as applicable and `version`; [state machine](ticket-state-machine.md). |
| `PUT /tickets/{id}/classification` | Optional `priority` and `categoryCode` (at least one), `version`. PUT follows the host's supported browser CORS methods. |
| `GET /tickets/{id}/history` | Page status and assignment history; use `kind=status` or `kind=assignment` independently. |
| `GET/POST /categories`, `PUT /categories/{code}` | Active categories by default; `includeInactive` is restricted. Create: `code`, `label`, `sortOrder`; editing: `label`, `isActive`, `sortOrder`, `version`. No deletion. |
| `GET /customers/{id}/sections/tickets` | Up to five visible recent ticket summaries. Independent ticket grant, profile grants, scope and custody apply. |

Every write requires one canonical UUID `Idempotency-Key` header. The saved receipt carries `id`, `reference` (category code for categories), and resulting `version`. Page results use `items`, `page`, `pageSize`, `hasMore` for tickets and histories rather than scanning all visible rows for counts. Content is plain text; clients must escape it and must not render it as HTML. No JSON sender ID, general status update, notification, deletion, related finance ID or attachment command is accepted as authority.

## RY-CRM-005 Customer support

Customer routes below are a scoped RY-CRM-005 candidate contract, not an assertion of deployment or accepted implementation. Root: `/api/v1/customers/me/support`. The authenticated Customer principal and profile are resolved server-side; caller-supplied customer or author identity, visibility, staff metadata, internal notes, or assignment fields are never accepted. Scope checks apply to every request; inaccessible IDs are indistinguishable from missing IDs. Private responses are no-store.

| Route | Implemented contract |
|---|---|
| `GET /categories` | Active customer-appropriate CRM topics as `{code,label}`. |
| `GET /conversations` | Own summaries by descending public activity, using `page` (1–1,000) and `pageSize` (1–50). |
| `POST /conversations` | `{body,categoryCode?}`; missing topic uses active `other`. Returns the saved conversation summary. |
| `GET /conversations/{id}` | Own summary: `id`, `reference`, `title`, `status`, `canReply`, `updatedAt`. |
| `GET /conversations/{id}/messages` | Public messages only, newest page first and chronological within that page. `before` accepts the previous page's `nextCursor`, an opaque public message UUID. Response: `{items,hasMore,nextCursor}`. |
| `POST /conversations/{id}/messages` | `{body}`; returns the persisted `{id,sender,body,createdAt}`. No customer status command. |

POST requires the existing Admin-independent Customer CSRF flow and a canonical UUID `Idempotency-Key`. No version crosses the wire: the server locks the ticket, reads current eligibility and lifecycle, and rejects new writes to resolved or terminal conversations with 409. Same-key reply replay returns the original public message; same-key creation replay returns the same conversation's current safe projection. Changed payload conflicts. Only public messages and customer-visible status changes advance customer activity. Active account and approved Customers verification are required. No file, notification, read-state or reopen route is enabled.

## Design proposals

See [Customer 360](customer-360.md#api), the [live ticket API](#implemented-ticket-api), and the [RY-CRM-005 customer API](#ry-crm-005-customer-support) above. The remaining matrix is historical design intent and does not expand the implementation.

| Family | Proposed routes (relative to group) | Rules and release |
|---|---|---|
| Customer 360 | A `POST /customer-lookup`, `GET /customers/{id}`, `GET /customers/{id}/sections/{section}` | R1. Bounded lookup body for sensitive terms (CSRF, no log); section enum, explicit permission and source scope; page lists separately. Document metadata/error separate from access; use owner-approved document route/contract with owner policy, not inline bytes. |
| Tickets | A and C `GET/POST /tickets`, `GET /tickets/{id}`, `POST /tickets/{id}/transitions` | R1. Create returns 201 + location/ref; admin creates for bound customer; customer `/me` only. Role-specific transition allowlists and expected version. A `PATCH /tickets/{id}` for authorized priority/classification only. |
| Conversations and history | A and C `GET/POST /tickets/{id}/messages`; A `GET/POST /tickets/{id}/internal-notes`, `GET /tickets/{id}/history` | R1. A messages returns public conversation; internal notes separate permission/path. C never accepts visibility/agent metadata or exposes internal timestamps/versions/counters. C detail can include separately generated customer-safe milestones. |
| Assignment and references | A `POST /tickets/{id}/assignment` (claim/assign/unassign), `GET /assignee-options`, `GET/POST /tickets/{id}/related-entities`, `DELETE /tickets/{id}/related-entities/{linkId}` | R1. Minimal eligible operator options, no admin directory grant. Owner-approved link types and validation; customer create can supply only customer-safe types. Customer response shows only authorized safe labels. |
| Attachments | A and C `POST /attachment-uploads`, `GET /attachment-uploads/{uploadId}`, `GET /tickets/{id}/attachments/{attachmentId}` | R1. Staged multipart quarantine and scan pending response (202); bind upload tokens to initial message/reply/note on write only when clean; authorized download of bound file. |
| Categories and dashboard | A and C `GET /categories` active options; A `GET /category-config`, `POST /category-config`, `PATCH /category-config/{id}`, `GET /dashboard` | R1. Config grants and optimistic version; never delete used category. Dashboard only scoped counts/age/priority and links over effective filters. |
| Queues and teams | A `GET/POST /queues`, `GET/PATCH /queues/{id}`, `GET/POST /teams`, `GET/PATCH /teams/{id}`, `POST /tickets/{id}/routing` | R2. Current roster and team scope. Queue detail worklist reuses scoped ticket search. |
| Case, complaint, dispute | A `GET/POST /cases`, `GET /cases/{id}`, `POST /cases/{id}/transitions`, `GET/POST /cases/{id}/evidence`, `GET /cases/{id}/evidence/{evidenceId}`, `GET/POST /cases/{id}/referrals` | R2. Typed case filters drive distinct pages and permission policies; evidence independently restricted; referral success means receipt, not execution. |
| SLA and interactions | A `GET/POST /sla-policies`, `PATCH /sla-policies/{id}`, `GET /tickets/{id}/sla`, `GET/POST /interactions` | R2. Versioned policies; append recorded interaction with bounded/redacted fields. |
| Knowledge and reporting | A `GET/POST /knowledge/articles`, `GET/PATCH /knowledge/articles/{id}`, `POST /knowledge/articles/{id}/transitions`, `GET/POST /knowledge/templates`, `GET /reports/{metric}`; C `GET /articles`, `GET /articles/{id}`, `POST /tickets/{id}/survey` | R3. Explicit publish/archival rights, audience-safe releases, metric/filter allowlists, no default raw export. |

Lists use the repository's `page`/`pageSize` and paged items/total pattern where applicable; cap (proposed 100), stable sort with UUID tie break and visible-scope counts only. Tickets filter by permitted state, assigned-to-me/unassigned, category, priority, date and authorized customer/reference; no indiscriminate full-text searching of messages. Case/queue filters add typed/custodian/queue scope. Normalize Persian digits and allowlisted identifiers; validate maximum lengths, enum combinations and date bounds. For evidence and conversation timelines use deterministic timestamp/ID ordering and documented refresh behavior on writes; owners' paging mappings must not invent a total they do not supply.

Expected version on Admin aggregate mutations; for Customer actions use an audience-specific opaque public revision that advances only on public changes, not on internal notes/assignment. The server still locks/checks the actual aggregate version in its transaction and may retry a compatible customer operation internally against latest state without exposing internal activity. Scope idempotency keys to authenticated actor and command; duplicates return original result only if still authorized. Data shape/invalid input 400, unauthenticated 401, permission denied 403, missing/out-of-scope 404, stale or invalid transition 409, upload too large/unsupported 413/415, throttled 429, dependency unavailable 503; sanitized RFC 9457 `code`, `traceId` and field errors. CORS/origin errors and CSRF follow host semantics; log no payload. Verify paging/query names and all codes against owner implementation before publishing OpenAPI.

## Proposed DTO boundaries

| DTO | Included | Never included |
|---|---|---|
| Customer create / public ticket | Create: category/subcategory, plain-text initial body, clean upload IDs, optional approved related refs. Result/detail: opaque ID, reference, customer-safe status/category, created/public-update times, public revision and allowed customer actions. | Customer/Staff IDs, queue/assignee, private reason, overall version, internal-change timestamps/counts or notes. |
| Admin ticket / command | Detail: reference and sanitized scoped subject/assignment, state, category/priority, version and supported actions; command: action, expected version, reason code and action-specific fields (e.g. resolution reply). | Raw source-owner payload, private notes on default public messages endpoint, unbounded history. |
| Public message page | Stable ID, sender kind (`Customer`/`Support`), plain-text body, authorized attachment metadata and timestamp. | Operator's identity/profile, hidden message sequence/counters, unbound upload IDs, object keys. |
| Customer 360 section | Explicit section name, owner and `asOfUtc`; allowlisted data or paged `items`/`total` if owner contract supports it; money shapes use decimal string `amountRial` plus `currency: IRR`. | Other-customer or owner-visible-but-not-CRM fields, cached finance fallback, cross-module total not defined by source. |

Use the shared `Idempotency-Key` transport for retry-sensitive POST writes (ticket create, reply, assignment/referral as applicable). Constrain plain-text length and normalize a stable payload before computing the receipt digest; do not accept executable markup or arbitrary URL fields. Category labels are localizable; status and error codes are stable identifiers, not localized control data.
