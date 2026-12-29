# 03 — Module inventory

## Scope and evidence standard

This inventory records backend module source present in `backend/src/Modules`, host registration in `backend/src/Host/RY.Api/ModuleRegistry.cs`, and the documented boundary catalog in `docs/architecture/module-catalog.md`. It is a source inventory, not a feature-completeness or operational-readiness assessment. No build, test, migration, or deployment verification is implied.

The host registers **17 modules**. `Reporting` appears only in the registry's planned list and catalog; it has no module project in the inspected source inventory and is **planned, not registered/implemented**. Registry status `Foundation` is a diagnostic registry label; it does not assert production readiness. Catalog status separately identifies development workflows.

## Registered modules

| Module | Schema | Source responsibility (catalog) | Context/persistence evidence | API surface evidence |
|---|---|---|---|---|
| Identity | `identity` | Authenticate principals; credentials, sessions, roles, permissions. | `Identity/RY.Identity/Infrastructure/IdentityDbContext.cs`; migrations under `Infrastructure/Migrations/`. | `Identity/RY.Identity/Presentation/Endpoints.cs`: customer/admin/merchant authentication, OTP, sessions, administration. |
| Customers | `customers` | Consumer lifecycle, documents, KYC. | `Customers/RY.Customers/Infrastructure/CustomersDbContext.cs`; follow-up and storage mappings also in `FollowUpStore.cs` and `Storage/PostgresDocumentStorage.cs`. | `Customers/RY.Customers/Presentation/CustomerEndpoints.cs`: customer self-service and admin/customer-KYC/document operations. |
| Audit | `audit` | Security and operational action records, actor, subject and outcome. | `Audit/RY.Audit/Infrastructure/AuditDbContext.cs`. | `Audit/RY.Audit/Presentation/AuditEndpoints.cs`: admin audit search/detail. |
| Merchants | `merchants` | Merchant onboarding, agreements, branches, terminals. | `Merchants/RY.Merchants/Infrastructure/MerchantsDbContext.cs`. | `Merchants/RY.Merchants/Presentation/MerchantEndpoints.cs`: directory, admin management and merchant portal. |
| Organizations | `organizations` | Corporate accounts, agreements and employment links. | `Organizations/RY.Organizations/Infrastructure/OrganizationsDbContext.cs`; `ExcelImportStore.cs` adds import persistence. | `Organizations/RY.Organizations/Presentation/OrganizationEndpoints.cs`, `ExcelImportEndpoints.cs`. |
| Ledger | `ledger` | Accounts, parties, journals, projections and accounting periods. | `Ledger/RY.Ledger/Infrastructure/LedgerDbContext.cs`; reporting and manual ledger endpoint sources. | `/api/v1/admin/finance` families in `Ledger/RY.Ledger/Presentation/ManualLedgerEndpoints.cs` and `Reports/ReportEndpoints.cs`. |
| Products | `products` | Version BNPL product definitions, eligibility parameters and terms. | `Products/RY.Products/Infrastructure/ProductsDbContext.cs`. | `Products/RY.Products/Presentation/ProductEndpoints.cs`: admin product catalog, versions and preview. |
| Risk | `risk` | Assess applicants; policies and immutable recommendation evidence. | `Risk/RY.Risk/Infrastructure/RiskDbContext.cs`. | `Risk/RY.Risk/Presentation/RiskEndpoints.cs`: admin policies, versions, assessments and simulation. |
| Credit | `credit` | Applications, limits, reservations and utilization. | `Credit/RY.Credit/Infrastructure/CreditDbContext.cs`; application mapping in `CreditApplicationPersistence.cs`. | `Credit/RY.Credit/Presentation/CapacityEndpoints.cs`, `CreditApplicationEndpoints.cs`: customer and admin credit/application families. |
| Payments | `payments` | Intents, append-only provider attempts/evidence, consumption, synthetic PSP deposits, authorized unknown-outcome decisions. | `Payments/RY.Payments/Infrastructure/PaymentsDbContext.cs`. | `Payments/RY.Payments/Presentation/PaymentEndpoints.cs`: development admin payment operations. |
| Orders | `orders` | Purchases, checkout, cancellation, refund correction and late-receipt recovery. | `Orders/RY.Orders/Infrastructure/OrdersDbContext.cs`. | `Orders/RY.Orders/Presentation/OrderEndpoints.cs`, `IntegrationEndpoints.cs`: admin/customer/merchant/integration families. |
| Lending | `lending` | Contracts, schedules, installments, repayment evidence and allocations. | `Lending/RY.Lending/Infrastructure/LendingDbContext.cs`. | `Lending/RY.Lending/Presentation/LoanEndpoints.cs`: admin loan/installment reads and customer repayments. |
| Settlement | `settlement` | Merchant payables, payable claims and maker-checker payout batches. | `Settlement/RY.Settlement/Infrastructure/SettlementDbContext.cs`. | `Settlement/RY.Settlement/Presentation/PayableEndpoints.cs`: merchant statements/payables and admin batches. |
| Treasury | `treasury` | Internal capital, partner funding commitments, verified receipts/repayments and purchase allocation. | `Treasury/RY.Treasury/Infrastructure/TreasuryDbContext.cs`. | `Treasury/RY.Treasury/Presentation/TreasuryEndpoints.cs`: development admin sources, transfers and allocations. |
| Reconciliation | `reconciliation` | Bounded statement import/matching, controls and discrepancy cases. | `Reconciliation/RY.Reconciliation/Infrastructure/ReconciliationDbContext.cs`. | `Reconciliation/RY.Reconciliation/Presentation/StatementEndpoints.cs`: development admin statement/control/case operations. |
| Notifications | `notifications` | Persist transactional local notices, delivery attempts and read state. | `Notifications/RY.Notifications/Infrastructure/NotificationsDbContext.cs`. | `Notifications/RY.Notifications/Presentation/InboxEndpoints.cs`: customer/merchant inbox and read state. |
| Collections | `collections` | Detect overdue installments; maintain cases, contacts and follow-up commitments. | `Collections/RY.Collections/Infrastructure/CollectionsDbContext.cs`. | `Collections/RY.Collections/Presentation/CollectionEndpoints.cs`: development admin case operations. |

`Reporting` is planned, schema name reserved as `reporting`, but has no registered source project or endpoint/context evidence. See `ModuleRegistry.cs` and the catalog.

## Host composition

`backend/src/Host/RY.Api/RY.Api.csproj` uses a wildcard project reference to `backend/src/Modules/*/RY.*/*.csproj`. `backend/src/Host/RY.Api/ModuleRegistry.cs` explicitly lists and invokes registration and migration for the 17 registered modules. Its migration method throws unless the host environment is Development. Registry listing and migration composition show intended host wiring, not successful startup or migration application.

## Worktree caveat

The discovery worktree was dirty. In particular, Identity, Host, Identity migrations/infrastructure and associated tests had local changes; new untracked SMS/OTP-related source and test files were present. Those observations are **uncommitted source state**, not baseline behavior or verified functionality. The uncommitted changes do not alter the distinction between registered modules and planned Reporting.

## Evidence paths

- `docs/architecture/module-catalog.md`
- `backend/src/Host/RY.Api/ModuleRegistry.cs`
- `backend/src/Host/RY.Api/RY.Api.csproj`
- Per-module project, `*Module.cs`, `Presentation/`, `Infrastructure/`, and `Infrastructure/Migrations/` under `backend/src/Modules/<Module>/RY.<Module>/`
- `backend/tests/RY.ArchitectureTests/Boundaries.cs`
