# 04 — Submodule inventory

## Method and limitations

“Submodule” here means the source-level module's primary areas (Domain, Application, Contracts, Infrastructure, Presentation), where present. This inventory summarizes discovered source organization and module seams; it is not a complete class-by-class inventory. File presence does not verify behavior. Some modules have module-specific persistence/service files beyond these conventional areas, and test coverage is cross-cutting rather than necessarily one test project per module.

Evidence paths below are relative to the repository root. Unless a path is explicitly named, the directory is under `backend/src/Modules/<Name>/RY.<Name>/`.

## Per-module submodule areas

| Module | Domain / application and published seam | Infrastructure / presentation submodules and observed focus |
|---|---|---|
| Identity | `Domain/` authentication/identity concepts; `Application/` ports/use cases; `Contracts/` published identity access/provisioning contracts. | `Infrastructure/` database, sessions and auth; `Presentation/Endpoints.cs` maps customer/admin/merchant auth and admin identity operations. OTP/SMS changes were dirty at kickoff and later appeared in HEAD `4f1b8fa`; they are not runtime-verified. |
| Customers | `Domain/` customer, KYC and document lifecycle; `Application/` store/use-case ports; `Contracts/` customer lookup/provisioning contracts. | `Infrastructure/` EF persistence, KYC follow-up and document storage; `Presentation/CustomerEndpoints.cs` maps self-service and admin review. |
| Audit | `Domain/` audit event concepts; `Application/` writer/query ports; `Contracts/` audit writer. | `Infrastructure/AuditDbContext.cs` persists events; `Presentation/AuditEndpoints.cs` exposes admin search/detail. |
| Merchants | `Domain/` merchant, branch, terminal, agreement, membership and account concepts; `Application/` service/port surface; `Contracts/` merchant query/sales contracts. | `Infrastructure/MerchantsDbContext.cs` plus document storage; `Presentation/MerchantEndpoints.cs` exposes admin, directory and portal operations. |
| Organizations | `Domain/` organizations, agreements/programs and employee membership; `Application/` organization operations; `Contracts/` organization query contracts. | `Infrastructure/` persistence and Excel workbook/import store; `Presentation/OrganizationEndpoints.cs` and `ExcelImportEndpoints.cs`. |
| Products | `Domain/` product/version/terms concepts; `Application/` catalog/eligibility services; `Contracts/` catalog/eligibility contracts. | `Infrastructure/ProductsDbContext.cs`; `Presentation/ProductEndpoints.cs` admin catalog/version/preview routes. |
| Risk | `Domain/RiskEngine.cs` and risk identifiers; `Application/` assessment/catalog ports/use cases; `Contracts/RiskAssessment.cs`. | `Infrastructure/PostgresRiskStore.cs` and `RiskDbContext.cs`; `Presentation/RiskEndpoints.cs` policy and assessment API. |
| Credit | `Domain/` facilities, capacity and credit applications; `Application/` capacity/application workflow and store ports; `Contracts/` capacity and application contracts. | `Infrastructure/` capacity persistence, integrity, eligibility, reservations, settlement/utilization and workers; two Presentation endpoint files for customer/admin capacity and applications. |
| Payments | `Domain/` intent, provider deposit and payment resolution concepts; `Application/` provider/store/deposit ports; `Contracts/Payments.cs`. | `Infrastructure/` intents, deposits, workers, manual resolution and EF context; `Presentation/PaymentEndpoints.cs` development admin API. |
| Orders | `Domain/` purchase/order/refund concepts; `Application/` checkout, sales, refund and integration ports/use cases; `Contracts/` HTTP-facing invoice/checkout/order/refund contracts as catalog describes. | `Infrastructure/OrdersDbContext.cs` plus workflow/recovery/provider-adapter code; `Presentation/OrderEndpoints.cs` and `IntegrationEndpoints.cs`. |
| Lending | `Domain/` loan, schedule, installment and repayment concepts; `Application/` loan-book/schedule/due-principal contracts and repayment use cases; `Contracts/` published lending contracts. | `Infrastructure/LendingDbContext.cs` and persistence/workflow code; `Presentation/LoanEndpoints.cs`. |
| Ledger | `Domain/` money/accounting/journal concepts; `Application/` posting, reversal, balance and ledger ports; `Contracts/` financial posting/reversal/balance contracts. | `Infrastructure/LedgerDbContext.cs`, posting and reporting adapters; `Presentation/ManualLedgerEndpoints.cs` and `Reports/ReportEndpoints.cs`. Ledger is the catalog-designated owner of journals and balances. |
| Settlement | `Domain/` payables and payout batch concepts; `Application/` payables/statements/payout ports; `Contracts/` merchant payable contract. | `Infrastructure/SettlementDbContext.cs` and payout workflow; `Presentation/PayableEndpoints.cs`. |
| Treasury | `Domain/` funding source, transfer and allocation concepts; `Application/` treasury operations/funding query ports; `Contracts/` funding contracts. | `Infrastructure/TreasuryDbContext.cs`; `Presentation/TreasuryEndpoints.cs` development admin API. |
| Reconciliation | `Domain/` statements and discrepancy-case concepts; `Application/` statement/control ports; `Contracts/` exposed reconciliation queries/contracts. | `Infrastructure/ReconciliationDbContext.cs` and workbook/import services; `Presentation/StatementEndpoints.cs` development admin API. |
| Notifications | `Domain/Notice.cs` and identifiers; `Application/` inbox/publisher/store ports; `Contracts/Notifications.cs`. | `Infrastructure/Inbox.cs` and `NotificationsDbContext.cs`; `Presentation/InboxEndpoints.cs`. Catalog explicitly excludes OTP issuance/validation and external messaging from this module's responsibility. |
| Collections | `Domain/` collection case and contact concepts; `Application/` collection desk/query ports; published contracts consumed from Lending/Notifications as allowed. | `Infrastructure/CollectionsDbContext.cs` and collection store; `Presentation/CollectionEndpoints.cs` development admin API. |

## Cross-cutting test submodules

Tests are in three shared projects rather than separate module test projects:

- `backend/tests/RY.UnitTests/`: domain/unit tests include `IdentityTests.cs`, `CustomerLifecycleTests.cs`, `MerchantDomainTests.cs`, `OrganizationTests.cs`, `RiskEngineTests.cs`, `CreditCapacityTests.cs`, `LedgerDomainTests.cs`, and others. OTP-related test additions were dirty at kickoff and later appeared in HEAD `4f1b8fa`; they were not run in this audit.
- `backend/tests/RY.IntegrationTests/`: PostgreSQL/workflow tests include `PostgresTests.cs`, `WorkflowTests.cs`, `CustomerTests.cs`, `MerchantTests.cs`, `CreditTests.cs` and partial test files, `LedgerTests.cs` and its partials, `PurchaseCycleTests.cs`, `PayoutCycleTests.cs`, `TreasuryCycleTests.cs`, and `AuthorizationTests.cs`. OTP/SMS-related tests were dirty at kickoff and later appeared in HEAD `4f1b8fa`.
- `backend/tests/RY.ArchitectureTests/Boundaries.cs`: reflection/assembly boundary rules, project-reference allowlists and selected module invariants.

The existence of a test source file is not evidence that it passed or that all paths are covered. No checks were run for this inventory.
