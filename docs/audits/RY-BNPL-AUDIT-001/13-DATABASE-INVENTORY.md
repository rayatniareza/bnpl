# 13 — Database inventory

## Scope and limits

This is a source-level EF Core/Npgsql inventory from module schemas, `DbContext` mappings and migration/snapshot source. It does **not** inspect a live database, applied migration history, catalog tables, constraints at runtime, backups, data, or connection configuration. Table names below are the explicit names found in mappings/snapshots and are not represented as a complete runtime schema dump. In particular, conventions, provider/ASP.NET Identity-owned entities, conditional mappings, migrations and handwritten SQL may affect the final inventory. Tables marked “mapping detail pending” need a full snapshot/migration extraction for completeness.

## Schemas and tables observed

| Module | Schema | Explicit/observed table names | Evidence / qualification |
|---|---|---|---|
| Identity | `identity` | `users`, `roles`, `user_roles`, `user_claims`, `user_logins`, `user_tokens`, `role_claims`, `login_failures`, `otp_challenges`, `sessions`; `user_passkeys` is conditional. | `Identity/RY.Identity/Infrastructure/IdentityDbContext.cs`; snapshot `Infrastructure/Migrations/IdentityDbContextModelSnapshot.cs`. OTP-related migration/source changes were dirty at kickoff and later committed in `4f1b8fa`; application is not verified. |
| Customers | `customers` | `customers`, `kyc_applications`, `documents`, `customer_activity`, `kyc_follow_ups`, `document_objects`. | `Customers/RY.Customers/Infrastructure/CustomersDbContext.cs`, `FollowUpStore.cs`, `Storage/PostgresDocumentStorage.cs`, migration snapshot. |
| Merchants | `merchants` | `merchants`, `document_objects`, `categories`; snapshot also lists `contracts`, `bank_accounts`, `branches`, `memberships`, `documents`, `terminals`. | `Merchants/RY.Merchants/Infrastructure/MerchantsDbContext.cs` and `Infrastructure/Migrations/MerchantsDbContextModelSnapshot.cs`. |
| Organizations | `organizations` | Snapshot: `employee_imports`, `history`, `employees`, `organizations`, `agreements`, `programs`. | `Organizations/RY.Organizations/Infrastructure/OrganizationsDbContext.cs`, `ExcelImportStore.cs`, migrations snapshot. Generic mapping helper means context-only enumeration is insufficient. |
| Products | `products` | No explicit entity table list surfaced in the context scan; inspect migrations/snapshot for full names. | `Products/RY.Products/Infrastructure/ProductsDbContext.cs`, `Infrastructure/Migrations/`. |
| Risk | `risk` | No explicit entity table list surfaced in the context scan; inspect migrations/snapshot for full names. | `Risk/RY.Risk/Infrastructure/RiskDbContext.cs`, `Infrastructure/Migrations/`. |
| Credit | `credit` | `facilities`, `reservations`, `draws`, `movements`, `operations`, `adjustments`, `applications`, `application_history`. | `Credit/RY.Credit/Infrastructure/CreditDbContext.cs`, `CreditApplicationPersistence.cs`, `Infrastructure/Migrations/CreditDbContextModelSnapshot.cs`. |
| Orders | `orders` | `api_clients`, `webhook_outbox`, `delivery_attempts`, `local_receipts`, `purchases`, `order_history`, `refunds`, `refund_cash_attempts`. | `Orders/RY.Orders/Infrastructure/OrdersDbContext.cs`, migration snapshot. |
| Payments | `payments` | `intents`, `provider_attempts`, `resolutions`, `evidence`, `consumption`, `psp_deposits`. | `Payments/RY.Payments/Infrastructure/PaymentsDbContext.cs`, migration snapshot. |
| Lending | `lending` | `loans`, `installments`, `allocations`, `repayments`, `principal_corrections`. | `Lending/RY.Lending/Infrastructure/LendingDbContext.cs`, migration snapshot. |
| Ledger | `ledger` | Mapping detail pending; inspect `LedgerDbContext.cs`, `Infrastructure/Migrations/20261220133000_InitialLedger.cs`, later migrations and snapshot. | `Ledger/RY.Ledger/Infrastructure/LedgerDbContext.cs`; migration source exists. This inventory intentionally does not infer a full table list from a truncated search. |
| Settlement | `settlement` | `payables`, `payout_batches`, `payout_items`. | `Settlement/RY.Settlement/Infrastructure/SettlementDbContext.cs`, migration snapshot. |
| Treasury | `treasury` | `funding_sources`, `funding_transfers`, `allocations`. | `Treasury/RY.Treasury/Infrastructure/TreasuryDbContext.cs`, migration snapshot. |
| Reconciliation | `reconciliation` | `statements`, `statement_cases`, `statement_case_actions`. | `Reconciliation/RY.Reconciliation/Infrastructure/ReconciliationDbContext.cs`, migration snapshot. |
| Notifications | `notifications` | `inbox`. | `Notifications/RY.Notifications/Infrastructure/NotificationsDbContext.cs`, migration snapshot. |
| Collections | `collections` | `cases`, `contacts`. | `Collections/RY.Collections/Infrastructure/CollectionsDbContext.cs`, migration snapshot. |
| Reporting (planned) | `reporting` reserved in registry/catalog | No context, tables or migrations discovered as a registered module. | `backend/src/Host/RY.Api/ModuleRegistry.cs` planned list; `docs/architecture/module-catalog.md`. |

## Migration source and ownership

All 17 registered modules have migration directories in the inspected source tree. Migrations and snapshots are module-local under `backend/src/Modules/<Module>/RY.<Module>/Infrastructure/Migrations/`. Module registration/migration calls are explicitly composed by `backend/src/Host/RY.Api/ModuleRegistry.cs`; `MigrateAsync` is guarded to Development. Existence of migration files or host migration calls does not prove a schema was applied or is current. No database connection or migration command was run for this inventory.

The architecture contract assigns each module ownership of its mappings, schema, migrations, tests and history (`docs/architecture/module-catalog.md`). Cross-schema reads/writes and shared EF entities are prohibited. Ledger is the sole journal/balance owner; consumers should use published Ledger contracts, not query its schema directly (`docs/architecture/financial-posting.md`).

## Logical ownership map and conceptual ERDs

The CSV `data/database-tables.csv` has **75 inventory records**: 71 explicit table-name records, one conditional Identity table and three `UNKNOWN_TABLE_SET` placeholders for Products, Risk and Ledger. Therefore the exact complete database table count remains **UNKNOWN**; the 71 named records are not asserted to be the full applied schema. No live database was inspected.

```mermaid
erDiagram
  CUSTOMERS ||--o{ KYC_APPLICATIONS : owns
  CUSTOMERS ||--o{ DOCUMENTS : submits
  CUSTOMERS ||--o{ CREDIT_APPLICATIONS : requests
  CREDIT_FACILITIES ||--o{ RESERVATIONS : holds
  CREDIT_FACILITIES ||--o{ DRAWS : captures
  PURCHASES ||--o{ REFUNDS : adjusts
  PURCHASES ||--o| LOANS : originates
  LOANS ||--|{ INSTALLMENTS : schedules
  LOANS ||--o{ REPAYMENTS : receives
  JOURNALS ||--|{ JOURNAL_LINES : balances
  PURCHASES ||--o{ PAYABLES : accrues
  PAYOUT_BATCHES ||--|{ PAYOUT_ITEMS : groups
  FUNDING_SOURCES ||--o{ FUNDING_ALLOCATIONS : allocates
```

This logical ERD is a capability-level relationship sketch, not a physical FK diagram. Cross-module references use opaque IDs/public contracts; no cross-schema foreign keys are asserted. `JOURNALS`, `JOURNAL_LINES` and `FUNDING_ALLOCATIONS` are conceptual labels where full table mapping was not enumerated; resolve exact names through migrations before DDL work.

| Data owner | Owned schema | Examples | Other modules must use |
|---|---|---|---|
| Identity | `identity` | users, roles, sessions, challenges | Identity access/provisioning contracts |
| Customers | `customers` | profiles, KYC, documents | Customer query/provisioning contracts |
| Merchants | `merchants` | merchants, memberships, terminals, bank accounts | Merchant query/sales contracts |
| Organizations | `organizations` | organizations, programs, employee imports | Organization contracts |
| Products | `products` | versioned product definitions | Product catalog/eligibility contracts |
| Risk | `risk` | policies and recommendation evidence | Risk assessment contracts |
| Credit | `credit` | facilities, reservations, movements | Credit reservation/capture/restoration contracts |
| Orders | `orders` | purchases, refunds, merchant integration state | Orders published contracts/HTTP API |
| Payments | `payments` | intents, attempts, evidence, resolutions | Payment operation/evidence contracts |
| Lending | `lending` | loans, installments, allocations | Lending/loan-book/due-principal contracts |
| Ledger | `ledger` | journals, accounts, balances, periods | Financial posting/reversal/balance contracts only |
| Settlement | `settlement` | payables and payout batches | Merchant payable contracts |
| Treasury | `treasury` | sources, transfers, allocations | Funding allocation/control contracts |
| Reconciliation | `reconciliation` | statements and discrepancy cases | Reconciliation contracts |
| Notifications | `notifications` | inbox/read state | Notification publisher contracts |
| Collections | `collections` | cases and contacts | Collection API and Lending due-principal contracts |
| Audit | `audit` | security/operational events | Audit writer contract |

## Monetary, time and consistency observations

Architecture docs prescribe signed checked integer Rial values and PostgreSQL integer storage for money, decimal-string `amountRial` with `currency: IRR` on the wire, BigInt in the frontend, UTC instants and Asia/Tehran business dates (`docs/adr/ADR-006-money.md`, `ADR-007-time.md`). Specific table types, every constraint/unique index/FK, rowversion/advisory-lock coverage and immutable trigger/role configuration are not exhaustively extracted in this audit. Verify from generated migration SQL and an isolated schema before release; never run against an unintended database.

## Uncommitted database-related changes

At kickoff the worktree was dirty: Identity context/snapshot files were modified, and `backend/src/Modules/Identity/RY.Identity/Infrastructure/Migrations/20261229103500_OtpSendBudget.cs` was untracked. These later appeared in `4f1b8fa`; their commit does not establish migration validity, application, or safety in any environment.

## Evidence paths

- Schema constants: `backend/src/Modules/<Module>/RY.<Module>/<Module>Module.cs`
- Contexts: `backend/src/Modules/<Module>/RY.<Module>/Infrastructure/*DbContext.cs`
- Additional EF mappings: module `Infrastructure/` files (notably Customers `FollowUpStore.cs`/`Storage/PostgresDocumentStorage.cs`, Organizations `ExcelImportStore.cs`, Credit `CreditApplicationPersistence.cs`)
- Migration definitions/snapshots: `backend/src/Modules/<Module>/RY.<Module>/Infrastructure/Migrations/`
- Composition: `backend/src/Host/RY.Api/ModuleRegistry.cs`
- Ownership constraints: `docs/architecture/module-catalog.md`, `docs/architecture/financial-posting.md`
