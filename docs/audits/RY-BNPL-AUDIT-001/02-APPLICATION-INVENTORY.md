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

## Proposed future applications (APP-05..APP-10)

These are product recommendations, not current apps or approved implementation scope. Prefer a permissioned workspace inside an existing app unless distinct user journeys, credential boundaries, release cadence or device constraints justify another deployable. All private workspaces must authenticate first and resolve current relationship/permissions server-side; business IDs selected in the UI are never grants.

| ID / application | Business justification, users and roles | MVP workspace/page scope | Full commercial scope and dependencies | Reuse / security | Acceptance criteria and priority |
|---|---|---|---|---|---|
| APP-05 Organization Portal | Corporate program administration; organization admin, HR/payroll operator, employee. | Start as Customer organization membership plus Backoffice organization workspace: profile/agreement/program, employee roster/import preview, invitations and scoped status. | Employee eligibility/limits, employer contribution/guarantee, statements, repayment and disputes after OD-006; Organizations, Customers, Credit, Lending, Ledger, Identity. | Reuse Customer/Backoffice shells, localization and organization contracts; explicit org membership and employee minimization. | Cannot access unlinked organization; import preview and duplicate/conflict controls; effective access revocation; exact employer liability and financial treatment approved. V1.3, P1. |
| APP-06 Merchant POS | In-store purchase and cashier flow where online merchant checkout is insufficient; cashier, branch manager, merchant owner. | Focused responsive/PWA workspace within Merchant: cashier sign-in, terminal selection, customer checkout session/QR, status/receipt and cancel flow. | Device enrollment, offline recovery, inventory/receipt integrations, reversals, shift reconciliation and terminal fleet; Orders, Merchants, Credit, Payments, Settlement. | Reuse Gateway checkout and Merchant shell initially; device-specific authentication and branch-scoped permissions. | Cashier bound to active branch/terminal; no duplicate order on retry; exact quote/consent and clear pending/unknown; terminal revocation blocks use. V1.4, P1. |
| APP-07 Funding Partner Portal | Partner transparency for approved facilities and obligations; partner finance/operations users. | Start as partner-scoped Backoffice workspace: facility, commitments versus cash receipts, allocation statement and exports. | Partner onboarding/contract, covenants, portfolio, cost-of-funds, repayment, forecast and disputes; Treasury, Ledger, Reconciliation, Reporting. | Reuse Backoffice components; separate partner role and data projection, no direct schema exposure. | Every row belongs to authorized facility; source-to-allocation trace; commitments are not shown as cash; no unrelated partner/customer data. V1.5, P2. |
| APP-08 Developer Portal | Lower merchant integration friction and safely support API onboarding; merchant developer/admin. | Documentation/sandbox workspace in Merchant: credential list/revoke, API guides, webhook event catalog and test credentials only. | App registration, scoped keys, rotation, webhook signing/history/replay controls, versioned schemas, usage/health and certification; Orders, Identity, Audit, integration adapters. | Reuse Merchant settings and API client; secret-once display, never cache/log credentials, server-side current membership. | Key scoped to merchant and revocable; secret displayed once; webhook signature/replay/attempt test passes in sandbox; docs match OpenAPI. V1.2/1.4, P1. |
| APP-09 Management Dashboard | Trusted executive performance and risk oversight; executives, finance and business owners by role. | Backoffice BI workspace: governed exact financial balances, freshness time, mismatch/reconciliation links and approved KPI definitions. | Portfolio performance, cohort, risk, merchant, funding/liquidity and growth reports, exports and alerting; Reporting (planned), Ledger, Credit, Orders, Settlement, Treasury. | Reuse Backoffice workspace; Reporting projections only, least privilege and privacy masking. | Each KPI has owner/formula/source/freshness; reconciliation matches source; roles restrict sensitive data; no cross-schema live joins. V1.6, P1. |
| APP-10 Public Website | Explain product, acquire customers/merchants and provide support information; prospective customers/merchants. | Public static site: product explanation, eligibility caveat, merchant acquisition, FAQs, contact/privacy/terms links. | Campaign landing, acquisition analytics, localized content/CMS and consent-managed lead handoff; no sensitive financial APIs required. | Separate static deployable only when acquisition/content requirements justify; public-only APIs and strict analytics privacy. | Persian RTL/mobile accessible; terms and claims owner-approved; no fabricated eligibility or customer balance; leads submitted safely. V1.6/P2, conditional approval. |

Reusable foundations: `frontend/packages/ui`, `shell`, `design-tokens`, `localization`, and `api-client`. Reusable APIs are only the published module endpoint families listed in `12-API-INVENTORY.md`; matching source contracts and permissions must be verified before wiring a proposed page.

## Backoffice target workspaces

| Workspace | Current source evidence | Gap and permission boundary |
|---|---|---|
| Customer Operations | Customer and KYC queue/detail routes | Separate profile servicing, verified identity state, consent and follow-up assignment need operational acceptance; customer read/update permission. |
| Merchant Operations | Merchant, branches, terminals, contracts and bank details | KYB decision, lifecycle, destination approval and full history; merchant admin/finance separation. |
| Organization Operations | Organizations, agreements, programs, employees/imports | Corporate eligibility/liability and delegated role lifecycle incomplete; organization-specific permission. |
| Credit Operations | Applications, products, facilities, reservations, exposure/integrity | Decision/activation rules and complete movement drilldown need owner approval; distinct decision vs adjustment permission. |
| Risk Management | Policies, versions, assessments and simulation | Simulation is not live underwriting; policy maker/checker and decision evidence controls. |
| Fraud Investigation | No dedicated fraud workspace/module found | New capability after policy/provider decisions; restricted evidence access and case audit. |
| Financial Operations | Finance, payment, refund and transaction routes | Provider is simulated; source-linked transaction view and verified external evidence remain. |
| Accounting | Ledger accounts, journals, periods and reports | Finance-approved chart/close/reconciliation mapping absent; maker/checker and immutable journals. |
| Treasury Operations | Sources, transfers, allocation | Synthetic receipts, no liquidity forecast/bank integration; treasury maker/checker and cash visibility. |
| Settlement | Payables, payout batches and statements | Bank payout/recovery simulated; independent approval and reconciliation controls. |
| Reconciliation | Import, controls, cases and investigation | Manual imports and aggregate controls; transaction-level mapping incomplete; source owner performs correction. |
| Collections | Cases, contacts, follow-up | Delinquency policy/outreach/restriction unresolved; operator roles cannot change Credit directly. |
| CRM and Customer Support | No dedicated case module; customer activity/audit are not CRM | Dispute, SLA, contact preference and case timeline need product scope; strict PII access. |
| Compliance | Audit records and manual KYC review | No GRC/obligations/evidence workflow; counsel determines obligations; restricted compliance roles. |
| Marketing and Growth | No campaign module | Consent, targeting, opt-out and campaign outcomes absent; avoid reusing sensitive credit data without approval. |
| Business Intelligence | Limited financial/control views; Reporting planned | Governed projections/KPI ownership/freshness and data lineage missing; role-filtered aggregates. |
| System Administration | Users/roles/permissions and health diagnostics | Production MFA, provisioning, protected diagnostics, secrets and environment lifecycle not established. |

Workspace readiness is not a route-count assertion. Current Backoffice has broad operational route coverage, but routes and UI permission gates do not prove process completion or backend authorization.
