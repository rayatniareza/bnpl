# RY-BNPL-AUDIT-001 — Frontend application inventory

## Scope and evidence rules

This inventory covers the four existing browser applications under `frontend/apps/{customer,merchant,gateway,backoffice}`. It records source-level routes and API calls, not successful backend execution. **Linked** means the UI source invokes an API path; it does not assert a matching server handler, deployment availability, or successful runtime behavior. **No** is used where the UI itself explicitly establishes simulation or development-only behavior. No tests, builds, servers, or browsers were run for this inventory. Test files listed below are source evidence only.

The worktree was dirty when inspected. Relevant frontend paths already modified were `frontend/apps/customer/src/Login.tsx`, `frontend/apps/customer/src/api.ts`, `frontend/apps/customer/src/customer.test.tsx`, and `frontend/apps/gateway/src/Payment.tsx`. Their diffs were not examined; findings touching them may describe in-progress work. No source was changed for this audit.

## Customer — `frontend/apps/customer`

**Routes and pages:** `src/main.tsx` provides `/info`, `/installments`, and a wildcard into `Account`. Its bottom navigation links `/`, `/credit`, `/stores`, `/installments`, `/profile`. `src/Account.tsx` routes `/`, `/profile`, `/profile/edit`, `/sessions`, `/kyc`, `/documents`, `/organizations`, `/organizations/:id`, `/credit/*`, `/purchases`, `/purchases/:id`, `/purchases/:id/receipt`, `/stores`, `/notifications`; unknown authenticated paths redirect home. Implementations are principally in `Profile.tsx`, `EditProfile.tsx`, `Kyc.tsx`, `Documents.tsx`, `Organizations.tsx`, `Credit.tsx`, `Purchases.tsx`, `Stores.tsx`, `Notifications.tsx`, `Installments.tsx`, and `HomeFinances.tsx`. The welcome and informational content are local presentation; the signed-out `/credit` screen directs users to login rather than displaying a fabricated balance.

**API linkage and paths:** Source-linked to customer auth and data APIs: `/api/v1/auth/customer/*`; `/api/v1/customers/me` with profile, sessions, KYC/history/follow-ups, documents, organizations/invitations, credit products/applications/facilities/movements/summary, loans/repayments, purchases/receipts, merchant directory, and notifications. Examples: `src/Credit.tsx`, `src/Documents.tsx`, `src/Purchases.tsx`, `src/HomeFinances.tsx`, `src/Installments.tsx`. This is source linkage only.

**Auth/security:** `src/Account.tsx` checks auth status and identity before private routes; handles expiry and session-change broadcasts; and gives each authenticated session a private cache cleared on teardown. `src/api.ts` uses the customer session client. Shared `frontend/packages/api-client/index.ts` sets included credentials for session clients, obtains CSRF tokens for mutations, uses `cache: no-store`, abort/timeouts and limits session paths to that principal's auth and resource roots. Server enforcement is not inferred from client behavior.

**Tests:** `src/customer.test.tsx`, `src/Documents.test.tsx`, `src/KycFollowUps.test.tsx`, and `src/HomeReview.test.tsx`. Shared client tests: `frontend/packages/api-client/index.test.ts`, `session.test.ts`, `upload.test.ts`. App tests mock API calls; none were executed for this audit.

**RTL/mobile/localization:** `index.html` declares `lang="fa-IR" dir="rtl"` and viewport. `src/style.css` shows responsive grids, bounded widths, safe-area-aware bottom navigation, and small-screen layouts. Shared `frontend/packages/localization/index.ts` provides Persian digit and mobile normalization, Rial/Toman formatting, and Jalali/Tehran dates. This is source/CSS evidence, not browser verification.

**Limits/gaps:** Auth/login-related files listed in the dirty worktree are unreviewed changes. Test fixtures can contain synthetic example values; that is test data, not evidence that the application supplies real data. No runtime or backend correspondence was verified.

## Merchant — `frontend/apps/merchant`

**Routes and pages:** `src/Merchant.tsx` implements `/login`, `/password`, `/merchant`, `/`, `/account`, `/sessions` (redirect to account), `/info`, `/profile`, `/branches`, `/branches/:id`, `/terminals`, `/terminals/:id`, `/contracts`, `/bank-accounts`, `/users`, `/orders`, `/orders/:id`, `/transactions`, `/sales`, `/reports`, `/links`, `/settlement`, `/settlement/statements`, `/settlement/statements/:id`, `/notifications`, `/connection`. Page components include `Business.tsx`, `Orders.tsx`, `Operations.tsx`, `Administration.tsx`, `Notifications.tsx`, `ConnectionSettings.tsx`, `SalesOverview.tsx`, and `SettlementStatements.tsx`.

**API linkage and paths:** Source-linked to `/api/v1/auth/merchant/*` and `/api/v1/merchant/*`. `src/api.ts` forms merchant-scoped resources with a `merchantId` query parameter; `Merchant.tsx` calls auth status/me, memberships, sessions and session management. Page files call scoped business, branches, terminals, contracts, bank accounts/users, order/transaction/refund, payable/settlement/statement, notification, and connection endpoints. This documents client request intent, not server authorization or availability. `/sales` and `/reports` both render `SalesOverview` (`Merchant.tsx:376-377`), so they are not evidenced as distinct implementations.

**Auth/security:** `src/Merchant.tsx` gates workspace on session status, enforces forced password change, handles expiry and clears per-session/per-merchant query caches. Memberships are loaded through the API and active membership/permissions inform UI route visibility. Shared session transport supplies credentials, CSRF, no-store, and path restrictions (`frontend/packages/api-client/index.ts`). A selected merchant ID is not a server-side grant; backend checks were not verified here.

**Tests:** `src/merchant.test.tsx`; shared API client tests in `frontend/packages/api-client`. App test calls are mocked and were not run.

**RTL/mobile/localization:** `index.html` declares Persian RTL and viewport. `src/style.css` includes fluid auth sizing, wrapping merchant context, and overflow-safe detail values. Shared localization is `frontend/packages/localization/index.ts`. Page-specific responsive behavior was not exhaustively audited; no browser verification was performed.

**Limits/gaps:** `/sales` and `/reports` share a component. Mocked membership/session tests do not establish live API behavior. UI permission checks do not prove server-side resource authorization.

## Gateway — `frontend/apps/gateway`

**Routes and pages:** `src/main.tsx` defines `/checkout/:sessionId` and a wildcard fallback. `src/Payment.tsx` contains OTP login, checkout details, credit selection and schedule preview, checkout state handling, and pay/cancel controls.

**API linkage and simulation:** Source-linked paths are `/api/v1/auth/customer/status`, `/api/v1/auth/customer/otp/request`, `/api/v1/auth/customer/otp/verify`, and POST `/api/v1/customers/me/checkout` for checkout read/actions. `src/main.tsx` states “درگاه پرداخت آزمایشی · بدون جابه‌جایی وجه واقعی”; `Payment.tsx` labels payment experimental and offers success/failure/delayed/unknown/timeout scenarios. Thus **external/live payment processor linkage: no evidence; UI explicitly describes simulation**. The checkout API itself is source-linked, but not runtime-verified. Legacy link handling probes `/health/live` without transmitting session ID (`main.tsx`).

**Auth/security:** Checkout session ID is format-checked; customer session status precedes checkout read. Customer session client is used for auth and checkout. `index.html` sets `referrer` to `no-referrer`; UI warns users not to enter bank details. These are client-side/source observations, not a penetration or backend security assessment.

**Tests:** `src/Payment.test.tsx`; uses mocked API behavior. Test was not run and does not prove a real payment integration.

**RTL/mobile/localization:** Persian RTL and viewport in `index.html`. `src/checkout.css` uses bounded fluid widths, flexible/wrapping facts, and contained schedule layouts. `Payment.tsx` uses shared money/Jalali formatting. No browser verification.

**Limits/gaps:** Explicitly an experimental checkout without real money transfer. `src/Payment.tsx` is dirty in this worktree and its diff was not examined.

## Backoffice — `frontend/apps/backoffice`

**Routes and pages:** Route definitions and permission mapping live in `src/main.tsx`. Routes cover dashboard `/`, `/health`; customer and KYC `/customers`, `/customers/:id`, `/kyc`, `/kyc/:id`; merchant and organization listings/details plus branches, terminals, contracts, employees; `/users`, `/roles`, `/audit`; credit applications/products/details, facilities, reservations, exposure, integrity; risk policies/assessments and DEV-only `/risk/simulate`; finance routes from `src/finance/pages.ts` and journal detail; operations `/orders`, `/transactions`, `/contracts`, `/installments`, `/refunds`, `/collections`, `/settlement`, `/treasury`, `/reconciliation` with related details. `/modules` and `/design-system` are DEV-only. Implementations span `Customers.tsx`, `Reviews.tsx`, `Management.tsx`, `Audit.tsx`, `Merchants.tsx`, `Organizations.tsx`, `Operations.tsx`, `OrderOperations.tsx`, `RefundOperations.tsx`, `InstallmentRegister.tsx`, `Business.tsx`, `credit/*`, and `finance/*`.

**API linkage and paths:** Source-linked to `/api/v1/auth/admin/*`, `/api/v1/admin/*` (customer/KYC/document, merchant/organization, identity/roles, audit, credit/risk, finance and operations resource families), and shared `/health/*` and system info/modules calls. `src/common.tsx` declares admin API root and client; `src/main.tsx` and feature files show requests. DEV diagnostics and design showcase are not business API evidence. Risk simulation is a simulation endpoint/feature, not proof of production risk decisioning. No endpoint-to-handler matching or runtime check was conducted.

**Auth/security:** `src/Auth.tsx` checks admin status/me, handles expiry, login, logout and forced password rotation. `src/common.tsx` exposes session permissions; route rendering and navigation are permission-gated. Shared session transport uses admin-only auth/resource path roots, credentials, CSRF and no-store (`frontend/packages/api-client/index.ts`). Client checks do not establish server enforcement.

**Tests:** `src/backoffice.test.tsx`, `src/ReviewFollowUps.test.tsx`, `src/OrderOperations.test.tsx`, and `src/finance/finance.test.tsx`; shared tests are under `frontend/packages/api-client`. Tests use mocked API responses; no tests/builds were run for this audit.

**RTL/mobile/localization:** `index.html` declares `fa-IR`, RTL and viewport. `src/admin.css` evidences adaptive fields/metrics, wrapping rows/actions and flexible tabs. `src/common.tsx` and shared localization provide Jalali/Tehran date display and direction-isolated values. No runtime/browser verification.

**Limits/gaps:** The route catalog is not proof every API is implemented or accessible in a deployment. DEV-only diagnostics and simulation are distinct from production workflows. Coverage is selective, mocks dominate the cited UI tests, and permission checks need backend enforcement.

## Commands and documents inspected

Read-only command: `git status --short --branch`. No build, test, lint, E2E, or runtime command was run. Relevant docs/config inspected: `AGENTS.md`, `docs/adr/ADR-005-frontend-workspace.md`, root `package.json`, `pnpm-workspace.yaml`, app package manifests, app entry/routes, auth/API code, representative tests/styles, `frontend/packages/api-client/index.ts`, and `frontend/packages/localization/index.ts`. The source linkage statements above do not reproduce or claim backend discovery.
