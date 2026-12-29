# 12 — API inventory

## Count and qualification

Search of module source found **283 API mapping declarations** for `MapGet`, `MapPost`, `MapPut`, `MapPatch`, and `MapDelete`. **This is the exact count of matching source mapping declarations, not the expanded route count.** Dynamic action loops, composed path strings, route-group prefixes, conditional mappings, and nested groups mean concrete route/method enumeration must be generated or verified from the running endpoint data source/OpenAPI. Expanded route count is **pending**. This document does not claim that 283 distinct concrete routes exist.

The list below reports route families/base paths and the source files that register them. It is not a full expanded route list. Query strings, constraints, route-group inherited prefixes, and exact action variants are omitted where registration is composed programmatically. `GET`/`POST`/`PUT`/`DELETE` examples are representative; consult the endpoint source for exact methods and authorization metadata.

## Module route families

| Module | Route families (base path → representative operations) | Registration source |
|---|---|---|
| Identity | `/api/v1/auth/customer`, `/admin`, `/merchant` → OTP request/resend/verify, login, password change, status/me, sessions and logout; `/api/v1/admin` → permissions, roles and users/session administration. | `backend/src/Modules/Identity/RY.Identity/Presentation/Endpoints.cs` |
| Customers | `/api/v1/customers/me` → profile, KYC draft/submit/follow-ups and documents; `/api/v1/admin/customers`, `/api/v1/admin/kyc/applications`, `/api/v1/admin/documents` → lists/details, activity, review/lifecycle and document operations. | `backend/src/Modules/Customers/RY.Customers/Presentation/CustomerEndpoints.cs` |
| Merchants | `/api/v1/customers/me/merchant-directory`; `/api/v1/admin/merchants`, `/api/v1/admin/merchant-categories`; `/api/v1/merchant` → memberships/profile and branch, terminal, contract, bank-account, document, user families. | `backend/src/Modules/Merchants/RY.Merchants/Presentation/MerchantEndpoints.cs` |
| Organizations | `/api/v1/admin/organizations` → organization, contract, program, employee, conflict and history families; `/api/v1/customers/me` → membership/invitation families; `/api/v1/admin/organizations/{organizationId}/imports` → import list/template/preview/confirm/result. | `backend/src/Modules/Organizations/RY.Organizations/Presentation/OrganizationEndpoints.cs`; `ExcelImportEndpoints.cs` |
| Products | `/api/v1/admin/products` → list/detail/create, versions/lifecycle, preview. | `backend/src/Modules/Products/RY.Products/Presentation/ProductEndpoints.cs` |
| Risk | `/api/v1/admin/risk` → assessment list/detail/simulation and policy/version management. | `backend/src/Modules/Risk/RY.Risk/Presentation/RiskEndpoints.cs` |
| Credit | `/api/v1/admin/credit` → facilities, movements, adjustments, reservations, exposure, integrity and application review; `/api/v1/customers/me/credit` → facilities/summary/movements, product/application lifecycle. | `backend/src/Modules/Credit/RY.Credit/Presentation/CapacityEndpoints.cs`; `CreditApplicationEndpoints.cs` |
| Orders | `/api/v1/admin/orders`, `/api/v1/admin/orders/refunds`, `/api/v1/admin/orders/late-receipts`; `/api/v1/customers/me/checkout`, `/api/v1/customers/me/purchases`; `/api/v1/merchant/orders`; `/api/v1/merchant/clients`; `/api/v1/integration` → order, refund, recovery, client and webhook families. | `backend/src/Modules/Orders/RY.Orders/Presentation/OrderEndpoints.cs`; `IntegrationEndpoints.cs` |
| Payments | `/api/v1/admin/payments` → payment list/detail, inquire, deposit, resolution and resolution list. | `backend/src/Modules/Payments/RY.Payments/Presentation/PaymentEndpoints.cs` |
| Lending | `/api/v1/admin/loans`, `/api/v1/admin/installments`; `/api/v1/customers/me/loans/{loanId}/repayments` → repayment create/list. | `backend/src/Modules/Lending/RY.Lending/Presentation/LoanEndpoints.cs` |
| Ledger | `/api/v1/admin/finance` → accounts, parties, periods, journals, cash holds, dashboard, balances/integrity and reports/exports. | `backend/src/Modules/Ledger/RY.Ledger/Presentation/ManualLedgerEndpoints.cs`; `Reports/ReportEndpoints.cs` |
| Settlement | `/api/v1/merchant/payables`, `/api/v1/merchant/settlement-statements`, `/api/v1/admin/payables`, `/api/v1/admin/settlement/payables/{orderId}`, `/api/v1/admin/settlement/batches` → payable/statement/batch operations. | `backend/src/Modules/Settlement/RY.Settlement/Presentation/PayableEndpoints.cs` |
| Treasury | `/api/v1/admin/treasury` → allocations, sources, transfers and approvals. | `backend/src/Modules/Treasury/RY.Treasury/Presentation/TreasuryEndpoints.cs` |
| Reconciliation | `/api/v1/admin/reconciliation` → statement/workbook preview, confirm/read/export, unapplied evidence, controls, discrepancy cases, investigate/resolve/history. | `backend/src/Modules/Reconciliation/RY.Reconciliation/Presentation/StatementEndpoints.cs` |
| Collections | `/api/v1/admin/collections/cases` → cases, installment history and review. | `backend/src/Modules/Collections/RY.Collections/Presentation/CollectionEndpoints.cs` |
| Notifications | `/api/v1/customers/me/notifications`, `/api/v1/merchant/notifications` → inbox list/read. | `backend/src/Modules/Notifications/RY.Notifications/Presentation/InboxEndpoints.cs` |
| Audit | `/api/v1/admin/audit-events` → event search/detail. | `backend/src/Modules/Audit/RY.Audit/Presentation/AuditEndpoints.cs` |

## Host-owned routes

`backend/src/Host/RY.Api/Endpoints/SystemEndpoints.cs` registers `GET /api/v1/system/info`, `GET /api/v1/system/version`, a diagnostics-conditional `GET /api/v1/system/modules`, `GET /health/live`, and `GET /health/ready`. `backend/src/Host/RY.Api/Program.cs` declares an auth-scheme CSRF `GET` route. Host mappings are separate from the 283 **module** mapping declaration count above.

## Application-to-API family map

| Application | API families called in frontend source | Caveat |
|---|---|---|
| APP-01 Customer | `/api/v1/auth/customer/*`, `/api/v1/customers/me/*` including profile/KYC/documents/credit/loans/purchases/directory/notifications | Client source linkage only; see `02-APPLICATION-INVENTORY.md`. |
| APP-02 Merchant | `/api/v1/auth/merchant/*`, `/api/v1/merchant/*` including merchant-scoped resources/orders/transactions/payables/statements/notifications/integration settings | `merchantId` query is context, not authorization. |
| APP-03 Gateway | `/api/v1/auth/customer/*`, `/api/v1/customers/me/checkout` | Checkout API is linked, but PSP is explicitly simulated. |
| APP-04 Backoffice | `/api/v1/auth/admin/*`, `/api/v1/admin/*`, `/health/*`, `/api/v1/system/*` | Permission-filtered pages do not prove endpoint policy/runtime behavior. |
| APP-05..10 | No current complete API map | Proposed applications/workspaces; source contracts and permissions must be approved before wiring. |

## Route-family CSV semantics

`data/api-endpoints.csv` has 27 records: 21 module route families plus 6 host route declarations. These are **route-family records**, not concrete routes. The file preserves auth, scope, contract, idempotency, transaction, frontend and test evidence at family level where route-specific expansion was unavailable. It does not claim exhaustive endpoint detail. Exact route-by-route request/response, authorization and test mapping is BL-005.

## Authentication and environment qualifications

Endpoint sources visibly apply authorization policies/roles to many route groups and operations, but this inventory does not audit every authorization expression or prove runtime enforcement. The module catalog labels relevant provider/workflow endpoints development-only or synthetic; route existence does not establish external provider integration. Identity OTP/SMS changes and related host configuration were dirty at kickoff and later appeared in HEAD `4f1b8fa`; they are not verified behavior.

## Evidence / next verification

- Source routes: `backend/src/Modules/<Module>/RY.<Module>/Presentation/*Endpoints.cs`; Ledger report source is under `Reports/ReportEndpoints.cs`.
- Host routes: `backend/src/Host/RY.Api/Endpoints/SystemEndpoints.cs`, `backend/src/Host/RY.Api/Program.cs`.
- Module status/contract cautions: `docs/architecture/module-catalog.md`.
- Next needed for exact expanded route count/list: inspect the built/running ASP.NET endpoint data source or generated OpenAPI after a successful build/startup, and record conditional environment configuration. Neither was done here.
