# CRM Customer App UI

This is a proposed support experience, not a claim that CRM customer routes or APIs exist. Fit support entry points into the existing profile/account navigation and suggested `/support` paths. Do not add a bottom-navigation slot: the current customer shell already uses its fixed home, credit, stores, installments and profile dock. Keep copy natural `fa-IR`, RTL, keyboard accessible and mobile-first; identifiers use isolated LTR presentation.

Reuse the authenticated `frontend/apps/customer/src/Account.tsx` pattern, the dock/shell in `main.tsx`, `@ry/ui` and the shared localization/API client. Prefer a single-column form with persistent labels, full-width tap targets and composer controls above the dock and on-screen keyboard. Record draft only in current in-memory view; do not persist text, files or query state between sessions.

## Shared rules

- Only authenticated customer self-service is available under `/api/v1/customers/me/support`. Resolve the principal/profile server-side; never accept customer or author IDs, internal visibility, agent metadata or staff-only fields from the client.
- Customers can see only public messages, attachments bound to those messages on their own requests and customer-safe lifecycle milestones. Never expose internal notes, internal timestamps/versions/counters, assignment, staff identity or other customers' data.
- Use the existing customer session-scoped private query lifecycle, no-store responses and no mutation retries. A loading spinner, actionable safe-read retry on error, explicit empty state, and preserved form text on failed submission are required. A 401 returns to login; 403/404 are presented without confirming another customer's object exists; 409 asks the customer to refresh/review current public state; 413/415/429 and service-unavailable errors are actionable without fabricated success.

## R1 pages

### Help and Support (`/support`)
- **Persona/permission:** Authenticated Customer with own-profile scope; existing sign-in flow for unauthenticated deep links.
- **Data/modules:** CRM entry point with short help copy, no fabricated FAQ or service metrics. No filter/search on this landing page.
- **Actions:** Go to Create Request or My Requests; later link only published FAQs when available.
- **States/API:** Shell/session loading, safe session error/retry; empty help recommendations do not hide create/list actions. No distinct data endpoint in R1.

### My Requests (`/support/requests`)
- **Persona/permission:** Authenticated Customer; server Customer policy and own-profile support scope. No CRM Admin permission.
- **Data/modules:** Customer-visible ticket summaries and safe status/category/updated date from CRM. No staff queue or internal metadata.
- **Filters/search:** Filter by permitted public lifecycle state and date; bounded search over own ticket reference only. No cross-customer search.
- **Actions:** Open ticket, create support request, reopen/withdraw only when lifecycle allows. Each operation is validated server-side.
- **States:** Loading/error for list; empty state offers create request; no matches invites adjusting filters. If unauthenticated, use existing login flow.
- **API:** `GET /api/v1/customers/me/support/tickets` and `POST` to the same collection; list paging follows the API design. Customer ticket routes remain `/me` scoped.

### Create Request (`/support/requests/new`)
- **Persona/permission:** Authenticated Customer; server resolves profile, category eligibility and safe related resource links.
- **Data/modules:** CRM active categories/subcategories and optional related record selected from customer's existing authorized owner screen, not pasted arbitrary foreign IDs. No content search; category picker filters active options.
- **Actions:** Choose category, enter initial plain-text message, optionally stage files, submit once with idempotency key and open the server-confirmed reference.
- **States:** Categories loading/unavailable keep submit unavailable; empty active options show explicit unavailable intake message. Pending scan or submit keeps draft and marks progress; invalid field, conflict or throttling preserves draft without reporting success.
- **API:** `GET /categories`, `POST /attachment-uploads` (optional), `POST /tickets` under the Customer support API root.

### Request Details and Conversation (`/support/requests/:id`, conversation region)
- **Persona/permission:** Authenticated owning Customer; own-ticket authorization enforced for every read/write.
- **Data/modules:** Public ticket status and milestones, customer-visible messages, own authorized attachments and safe related labels. CRM owns ticket/conversation; related module data appears only as approved customer-safe labels.
- **Filters/search:** No global search; conversation may be locally navigated but not queried as unrestricted full text. Deterministic timeline ordering.
- **Actions:** Reply, attach file, lifecycle transition (reopen/withdraw/confirm where allowed), and submit optional survey only when enabled. Upload must be bound to a successful public write after clean scan; pending scan is not a usable attachment.
- **States:** Loading/error and scope-safe not-found; distinct empty conversation; mutation pending prevents duplicate submit. Stale public state prompts refresh without exposing internal revisions; attachment 202 shows scan pending.
- **API:** `GET /api/v1/customers/me/support/tickets/{id}`, `GET/POST /tickets/{id}/messages`, `POST /tickets/{id}/transitions`, customer attachment-upload/download routes and `POST /tickets/{id}/survey` (survey is R3 and must not be shown in R1).

### Attachment Upload (embedded in Create Request and Conversation)
- **Persona/permission:** Same current Customer and draft/ticket scope; customer can download authorized public attachments regardless of whether Customer or Support uploaded them.
- **Data/modules:** CRM metadata and clean/scan status only; no search, other attachments browse or direct object URL.
- **Actions/states:** Add/remove staged file, show no-files or progress state, report invalid size/type or rejected/unavailable scan, preserve message draft, and retry staging only by deliberate user action. Clean status alone does not publish; binding occurs with accepted create/reply. Download via authorized fetch in Customer context.
- **API:** Customer `POST /attachment-uploads`, `GET /attachment-uploads/{uploadId}`, `GET /tickets/{id}/attachments/{attachmentId}`; errors and caps per API/storage policies.

## R2 / R3 pages (not R1 routes)

| Page and persona/permission | Data/module; filters/search | Actions | States | API |
|---|---|---|---|---|
| **Knowledge articles** (`/support/articles`, `/support/articles/:id`; R3; authenticated Customer, no admin code) | Published customer-audience articles only; search title/content within published set and filter approved category. | Open article; content feedback/survey only if separately specified. | Loading/empty/error; unpublished or inaccessible article is not disclosed. | Customer `GET /api/v1/customers/me/support/articles` and `/articles/{id}`. |
| **Service request extensions** (R2; authenticated Customer, no admin code) | Customer's own case/complaint status and customer-safe milestones only; type/status/date filters and own reference search. No evidence by default. | Create or provide requested customer-safe information only when a distinct approved customer contract exists; no staff referral/decision action. | Loading/empty/error; 409 refresh; missing/out-of-scope indistinguishable. | No customer case/complaint route is defined in current API design; keep page unavailable until owner defines one. |
