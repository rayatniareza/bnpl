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

## Internal constructs, workers and test mapping

This supplements the per-module responsibility/API/schema table. “Concepts” are source type names and do not assert aggregate-root status. No explicitly published domain/integration event inventory was established; `UNKNOWN` means event publication semantics were not explicit in the inspected code. Test names are source candidates only, not current test results.

| Module | Representative domain concepts | Application/service use cases | Background worker/job identified | External adapter/provider | Test source mapping |
|---|---|---|---|---|---|
| Identity | Authentication, permissions, IDs | Auth/session/access flows; exact command/query inventory not enumerated | None identified | SMS provider port; SMS.ir code in `4f1b8fa`, delivery unverified | `IdentityTests.cs`; authorization tests |
| Customers | Customer, KYC application, follow-up | Customer lifecycle, documents, KYC | None identified | Manual review; document storage/scanner port; no production provider | `CustomerLifecycleTests.cs`; `CustomerTests.cs`; KYC follow-up tests |
| Audit | AuditEvent | Audit writer/query | None identified | Database persistence | `AuditTests.cs` |
| Merchants | Merchant, commercial terms, reviews/memberships | Merchant service/query, resource lifecycle | None identified | No external provider verified | `MerchantDomainTests.cs`; `MerchantTests.cs` |
| Organizations | Organization, program, employee membership | Organization operations, workbook import | None identified | Excel workbook input | `OrganizationTests.cs`; Excel import tests |
| Ledger | JournalEntry, accounting rules | Posting, reversals, accounts/period/report/integrity operations | No hosted worker identified | PostgreSQL/Npgsql | `LedgerDomainTests.cs`; Ledger SQL/concurrency/recovery tests |
| Products | Product rules, versions, purchase breakdown | Product catalog and eligibility/breakdown | None identified | PostgreSQL store; Risk contract | No dedicated product test mapping identified; indirect coverage UNKNOWN |
| Risk | Risk engine, policy/version/evidence and assessment result | Risk assessment, catalog/policy queries | None identified | PostgreSQL store; no bureau provider | `RiskEngineTests.cs`; risk persistence tests |
| Credit | Capacity, credit application | Capacity/application commands and queries | `CreditExpiryWorker` | Published contracts to Customer/Organization/Merchant/Product/Risk | Credit capacity/application tests; concurrency/recovery/scenario tests |
| Payments | Intent, PSP deposit, payment resolution | Payment operations, manual resolution, deposit | `DepositWorker`, `PaymentResolutionWorker` | `IPaymentProvider`; implementation is LocalProvider | Payment proof tests; provider behavior simulated |
| Orders | Purchase, refund, refund cash attempt | Checkout, merchant sales, cancellation/refund/recovery | `CheckoutWorker` | Local webhook/provider boundaries; no external URL delivery verified | `OrdersTests.cs`; `PurchaseCycleTests.cs` |
| Lending | Loan, installment, repayment, principal correction | Loan book, schedule/register, repayment allocation | `RepaymentWorker` | Published Payments/Credit/Ledger contracts | `LoanScheduleTests.cs`; workflow/purchase/credit scenarios |
| Settlement | Payable, payout batch | Payable/statement/batch operations | `PayoutWorker` | Local Payments provider; no bank rail | `PayoutCycleTests.cs` |
| Treasury | Funding source, funding transfer, allocation | Treasury operations, funding control and purchase allocation | `FundingWorker` | Local Payments provider; no funding partner/bank adapter | `TreasuryCycleTests.cs` |
| Reconciliation | Statement, statement case | Workbook intake, controls and case investigation | None identified | Operator CSV/XLSX; no automated feed | `StatementWorkbookTests.cs`; reconciliation scenarios also appear in workflow tests |
| Notifications | Notice, inbox item | Inbox/publisher operations | None identified | Local persisted inbox; external delivery adapter UNKNOWN | Dedicated test mapping not established |
| Collections | Collection case, contact | Collection desk and due-principal query | `CollectionWorker` | Local Notifications contract; no external agency | Dedicated collection test mapping not established |

For all modules, **aggregate root, value-object, command/query and event classifications are not comprehensively enumerated**. A domain class name is not enough to assert DDD aggregate semantics; a worker is not an event bus; `AuditEvent` is not proof of integration-event publication. These are explicit follow-up inventory gaps, not claims that the code has no such constructs. Relevant source files are under each module's `Domain/`, `Application/`, `Contracts/`, `Infrastructure/` and `Presentation/` directories; worker registrations are in each `*Module.cs`.

## Host composition

`backend/src/Host/RY.Api/RY.Api.csproj` uses a wildcard project reference to `backend/src/Modules/*/RY.*/*.csproj`. `backend/src/Host/RY.Api/ModuleRegistry.cs` explicitly lists and invokes registration and migration for the 17 registered modules. Its migration method throws unless the host environment is Development. Registry listing and migration composition show intended host wiring, not successful startup or migration application.

## Worktree caveat

At kickoff the discovery worktree was dirty. Identity, Host, Identity migrations/infrastructure and associated tests had local changes; new untracked SMS/OTP-related source and test files were present. These changes later appeared in HEAD `4f1b8fa` while the audit was underway. Their commit status does not establish successful compilation, migration application, or behavior. The module distinction remains 17 registered modules and planned Reporting.

## Evidence paths

- `docs/architecture/module-catalog.md`
- `backend/src/Host/RY.Api/ModuleRegistry.cs`
- `backend/src/Host/RY.Api/RY.Api.csproj`
- Per-module project, `*Module.cs`, `Presentation/`, `Infrastructure/`, and `Infrastructure/Migrations/` under `backend/src/Modules/<Module>/RY.<Module>/`
- `backend/tests/RY.ArchitectureTests/Boundaries.cs`
