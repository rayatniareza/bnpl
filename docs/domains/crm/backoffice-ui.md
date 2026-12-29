# CRM Backoffice UI

RY-CRM-002 implements Customer Search and the limited Customer 360 profile; see [live scope and permissions](customer-360.md). RY-CRM-004 defines the ticket support workspace; its routes are live only when its reviewed candidate is integrated and verified. Other CRM pages below remain future design.

This document distinguishes live UI from future design. The current backoffice registers page routes from a permission registry, groups authorized links in the admin portal, and uses shared `Resource`/`Listing`/confirmation patterns. CRM routes must follow those patterns and keep server-side object and field authorization authoritative. Use `fa-IR` RTL, isolate identifiers with `<bdi>`, preserve keyboard focus, and make list controls usable on narrow screens.

Source seams: `frontend/apps/backoffice/src/main.tsx` (page registry, permission-filtered navigation and detail guards), `common.tsx` (session client, Resource, Listing and confirmation), and `Customers.tsx` (current customer/KYC views). Reuse public `@ry/ui`, `@ry/shell`, localization and design tokens, with React Hook Form/Zod for forms. Add a CRM group only for completed routes and preserve existing customer/KYC navigation. Desktop proposes list plus detail layout, narrow screens use separate full-width detail routes; check visible keyboard focus and status conveyed by text, not color alone.

## Shared behavior and API boundary

- Reuse the admin shell, shared UI/tokens, session client and private query behavior. A page is visible and routable only for its explicit permission; a hidden link is not authorization. Render denied, out-of-scope and missing results without leaking object details.
- Lists use the API's paged items/total contract, stable sort and visible-scope counts. Provide search/filter submit, reset-to-first-page behavior and previous/next paging. Normalize Persian digits and allowlist identifier formats. Do not search message bodies indiscriminately.
- Show a shared spinner while loading; show a purpose-specific empty state (not an error) when no authorized results exist; on errors use sanitized Problem Details mapping, retry for safe reads, and preserve form input on mutation errors. Do not blindly retry mutations. Private data is no-store and cache is session-scoped/cleared on logout.
- Use only the proposed routes in `api-design.md` below. Those endpoints are not implemented. Treat 400/401/403/404/409/413/415/429/503 and sanitized `code`/`traceId` as defined there; no UI may invent a successful state. Mutations use expected version where applicable and scoped idempotency as specified by the API owner.

## Live pages

### Customer 360

The live Customer Search and limited Customer 360 scope is defined by [Customer 360](customer-360.md). Ticket summary there is a read-only section and does not imply access to ticket workspace routes.

## RY-CRM-004 ticket workspace

The following are the RY-CRM-004 contract, not evidence that an uncommitted candidate is deployed or accepted. Every route has its own independent UI grant; all ticket operations additionally require `crm.tickets.read` and server-side effective customer scope/custody. No ticket-only route requires or grants an owner Customer permission. Dashboard counts use exactly the same ticket visibility predicate as ticket reads; do not aggregate hidden tickets or show them as zero.

### Dashboard (`/crm`)
- **Persona/permission:** Operator with independent `crm.dashboard.read` and `crm.tickets.read`; each route grant is checked independently. Counts are limited to the exact tickets the caller can read.
- **Data/modules:** CRM ticket projection only; dashboard counts must use the same effective visibility predicate as ticket list/detail reads. No counts of inaccessible tickets and no owner-module reads.
- **Filters/search:** Date window and permitted status/priority/category/assignment filters; no free-text search. Tiles and counts reflect the same effective filters and scope.
- **Actions:** Open the corresponding filtered ticket list; no inline state changes.
- **States:** Shared loading/error states; empty state explains that no tickets match the selected scope/period; partial or unauthorized metrics are omitted rather than shown as zero.
- **API:** Admin `GET /api/v1/admin/crm/dashboard`; links carry only allowlisted filters. Dashboard permission does not imply ticket route permission.

### Customer 360 (`/crm/customers`, `/crm/customers/:id`)
- **Persona/permission:** Customer Support Agent or approved investigator; `crm.customers.read` plus `crm.customers.lookup` for lookup. Each section additionally requires its own grant (`crm.customers.financial_read`, `.kyc_read`, `.documents_read`, `.risk_read`, `.audit_read`) and relevant owner authorization. PII unmasking separately requires `crm.customers.pii_read`.
- **Data/modules:** CRM summary plus owner-approved support projections from customer, identity/KYC, finance, risk and document domains. Mask national ID, contacts and financial identifiers by default. Never proxy raw module data or inline document bytes.
- **Filters/search:** Bounded, purpose-controlled lookup by approved customer identifiers; normalize Persian digits; do not put search terms in logs or URLs. Section tabs are permission-filtered.
- **Actions:** Open a ticket for this customer if ticket create permission is granted; navigate to authorized sections. No customer status, KYC, finance or risk mutation from CRM.
- **States:** Loading/error per resource; missing/out-of-scope customer indistinguishable; sections with no records show section-specific empty state. A section failure must not imply the profile failed.
- **API:** `POST /api/v1/admin/crm/customer-lookup`, `GET /api/v1/admin/crm/customers/{id}`, `GET /api/v1/admin/crm/customers/{id}/sections/{section}`. Document access uses separately approved owner route/contract.

### Tickets (`/crm/tickets`, `/crm/tickets/mine`, `/crm/tickets/unassigned`, `/crm/tickets/new`, `/crm/tickets/:id`)
- **Persona/permission:** Each route is independently granted: inbox, mine, unassigned, intake and detail each require their own route permission in addition to `crm.tickets.read`. Action grants are separate: create `crm.tickets.create`; public reply `crm.tickets.reply`; internal notes/read `crm.tickets.internal_write` / `crm.tickets.internal_read`; claim/assign/unassign `crm.tickets.assign_self` / `.assign`; supervise overrides require `crm.tickets.supervise` with reason; classification and priority require their respective grants; transitions use applicable manage/resolve/close/supervise grants; history requires `crm.tickets.history`. Ticket and related customer scope are checked server-side.
- **Data/modules:** Ticket state, category, priority, assignee, public conversation, separately authorized internal notes, attachments and safe related-entity labels. CRM owns ticket data; linked owner resources are shown only through validated support projections.
- **Filters/search:** State, assigned-to-me/unassigned, category, priority, date and authorized customer/reference. Search only permitted ticket/customer/reference fields; no unrestricted message full-text. Detail timeline orders by timestamp and stable ID.
- **Actions:** Ticket-only intake performs an approved, verified exact-customer lookup through `POST /api/v1/admin/crm/tickets/customer-lookup`; it does not depend on or grant customer lookup/read permission. Assignee options are limited to eligible operators in ticket custody and do not grant owner access. Create, public reply, separately gated internal note, transition, classification, claim/assign/unassign and history are independently authorized. Do not imply attachment or related-entity support unless separately implemented.
- **States:** List loading/empty/error; detail resource loading/error and scope-safe missing; distinct empty conversation/notes/attachments. Mutation pending disables duplicate submit; 409 prompts refresh and preserves unsent text; 202 upload remains pending scan, not attached/available.
- **API:** Admin ticket routes are under `/api/v1/admin/crm`; UI routes listed above map to ticket reads and actions. Intake lookup is `POST /api/v1/admin/crm/tickets/customer-lookup`. Customer-safe routes are not used by backoffice. See the owner-maintained API documentation for exact contracts.

### My Tickets (`/crm/tickets/mine`)
- **Persona/permission:** Support Agent; independent mine route grant plus `crm.tickets.read`. Results are scoped to current authenticated operator and eligible ticket custody.
- **Data/modules:** Ticket list projection owned by CRM, with safe customer/reference labels.
- **Filters/search:** Permitted state, category, priority, date and bounded customer/reference search; assigned-to-me is fixed by server scope. No arbitrary assignee filter.
- **Actions:** Open an assigned ticket and continue permitted work. Claiming is available from the Unassigned view, not from already assigned rows.
- **States:** Shared list loading/empty/error and paging; no results has a distinct “no assigned tickets” message.
- **API:** Admin `GET /api/v1/admin/crm/tickets` with server-derived assigned-to-me scope and ticket detail/actions as above.

### Unassigned (`/crm/tickets/unassigned`)
- **Persona/permission:** Eligible Support Agent/Supervisor; independent unassigned route grant plus `crm.tickets.read`; claim requires `crm.tickets.assign_self`; supervisor override requires `crm.tickets.supervise` with reason.
- **Data/modules:** Unassigned ticket queue in the explicitly provisioned R1 support pool; preview summaries are masked. Detail access is separately authorized.
- **Filters/search:** Category, priority, date and permitted bounded customer/reference search. No global or cross-pool query.
- **Actions:** Open authorized detail; self-claim eligible ticket; supervised assignment only with explicit permission/reason.
- **States:** Shared list loading/empty/error; empty says no unassigned tickets in this scope. Do not expose counts for inaccessible tickets.
- **API:** Admin `GET /api/v1/admin/crm/tickets` with unassigned filter; assignment route as above. Backend validates eligibility and scope.

### Settings — Categories (`/crm/settings/categories`)
- **Persona/permission:** CRM Administrator; `crm.categories.manage`. Active category options for intake are available only to otherwise authorized actors and do not grant config access.
- **Data/modules:** CRM category configuration, active flags and versions; category references are validated by CRM.
- **Filters/search:** Search by bounded category name/code and filter active/inactive. Stable paged results where configuration list is paged.
- **Actions:** Create/edit/activate/deactivate with validation and expected version. Never delete a category used by tickets; show conflict and preserve edits.
- **States:** Loading/error, empty configuration state, mutation pending/success/error; 409 explains concurrent change and offers reload, not automatic overwrite.
- **API:** Admin `GET /api/v1/admin/crm/category-config`, `POST .../category-config`, `PATCH .../category-config/{id}`; intake options `GET /api/v1/admin/crm/categories`.

## Future pages (not live routes)

Each page below is a future release proposal; do not register or link it before its API, permission codes and behavior are implemented.

| Page and persona/permission | Data/module; filters/search | Actions | States | API |
|---|---|---|---|---|
| **Queues** (`/crm/queues`; R2; Supervisor; `crm.queues.manage`, worklist also `crm.tickets.read`) | CRM routing data; search queue name, active status and team; worklist uses scoped ticket filters. | Configure and move work within authorized roster/destination. | Skeleton, no-queue/no-work empty states, independent worklist errors and version conflict. | Admin queue list/detail/create/patch and ticket routing routes. |
| **Support Teams** (`/crm/teams`; R2; Supervisor/CRM Administrator; `crm.teams.manage`) | CRM roster, verified active operator IDs from Identity; search team/name and status inside scope. | Add/remove eligible operator and manage teams; no account or credential changes. | Loading/empty/error and stale version; unavailable roster not shown as empty. | Admin team list/detail/create/patch; eligible operators from assignee options. |
| **Cases** (R2; specialist; `crm.cases.read` plus typed case grant; manage/review as action-specific) | CRM case and validated owner projections; typed state, custodian, date, linked customer/reference search. | Create, transition, review, add evidence/referral only with corresponding grants. | Permission-safe detail; evidence has independent loading/authorization; referral receipt is not execution. | Admin `/cases`, `/cases/{id}`, transitions, evidence and referrals. |
| **Complaints** (R2; Complaint Officer; `crm.cases.read` + `crm.complaints.read/manage`) | Complaint case records and customer-safe updates; state, date, custodian, authorized reference search. | Manage complaint lifecycle and governed customer update via ticket; no dispute approval. | Loading/empty/error and stale-version conflict; out-of-scope is indistinguishable missing. | Typed case routes; exact complaint route/contract remains owner-defined. |
| **Disputes** (R2; Dispute Officer; `crm.cases.read` + `crm.disputes.read/manage`; settlement evidence separately `crm.disputes.settlement_read` plus owner grant) | Dispute records, restricted evidence and referrals; state, date, custodian and authorized reference filters. | Manage/refer; no CRM refund authority or implied settlement decision. | Evidence access independently fails closed; referral shows receipt only. | Typed case/evidence/referral routes in API design; no distinct dispute routes specified yet. |
| **SLA policies** (R2; CRM Administrator; `crm.sla.manage`) | Versioned CRM policy; active state and bounded name search. | Create/update with expected version; no retroactive promise about existing tickets unless API explicitly defines it. | Loading/empty/error; stale version requires reload. | Admin `GET/POST /sla-policies`, `PATCH /sla-policies/{id}`. |
| **Interactions** (R2; Contact Center Agent; `crm.interactions.read/write`) | Append-only CRM interaction records within operator scope; date/type/customer filters with bounded authorized lookup. | Record bounded/redacted interaction; no impersonation or arbitrary customer association. | Loading/empty/error; mutation errors preserve entered data; no duplicate retry. | Admin `GET/POST /interactions`. |
| **Knowledge** (R3; support reader `crm.knowledge.read`; editor/publisher `crm.knowledge.edit/publish`) | CRM articles/templates, version and audience; search title/tags and publication state. | Draft/edit/publish/archive only with explicit rights; no unpublished content in customer app. | Loading/empty/error; version conflict and explicit audience state. | Admin knowledge article/template routes. |
| **Reports** (R3; Support Supervisor/Support Auditor; `crm.reports.read`, export separately `crm.reports.export`) | Allowlisted aggregate metrics in authorized scope; bounded dates and typed filters. | View and, only if explicitly granted, controlled export; never default raw export. | Loading/empty/error; disclose effective scope and date range. | Admin `GET /reports/{metric}`; export contract not specified. |
