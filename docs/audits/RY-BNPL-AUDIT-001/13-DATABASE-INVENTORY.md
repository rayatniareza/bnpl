# 13 — Database inventory

## Scope and limits

This is a source-level EF Core/Npgsql inventory from module schemas, `DbContext` mappings and migration/snapshot source. It does **not** inspect a live database, applied migration history, catalog tables, constraints at runtime, backups, data, or connection configuration. Table names below are the explicit names found in mappings/snapshots and are not represented as a complete runtime schema dump. In particular, conventions, provider/ASP.NET Identity-owned entities, conditional mappings, migrations and handwritten SQL may affect the final inventory. Tables marked “mapping detail pending” need a full snapshot/migration extraction for completeness.

## Schemas and tables observed

| Module | Schema | Explicit/observed table names | Evidence / qualification |
|---|---|---|---|
| Identity | `identity` | `users`, `roles`, `user_roles`, `user_claims`, `user_logins`, `user_tokens`, `role_claims`, `login_failures`, `otp_challenges`, `sessions`; `user_passkeys` is conditional. | `Identity/RY.Identity/Infrastructure/IdentityDbContext.cs`; snapshot `Infrastructure/Migrations/IdentityDbContextModelSnapshot.cs`. Current dirty/untracked OTP-related migration/source changes are uncommitted. |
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

## Uncommitted database-related changes

The inspected worktree was dirty. Identity context/snapshot files were modified, and `backend/src/Modules/Identity/RY.Identity/Infrastructure/Migrations/20261229103500_OtpSendBudget.cs` was untracked. These are **uncommitted** and therefore not treated as an established migration baseline. No claim is made that this migration is valid, applied, or safe for any environment.

## Evidence paths

- Schema constants: `backend/src/Modules/<Module>/RY.<Module>/<Module>Module.cs`
- Contexts: `backend/src/Modules/<Module>/RY.<Module>/Infrastructure/*DbContext.cs`
- Additional EF mappings: module `Infrastructure/` files (notably Customers `FollowUpStore.cs`/`Storage/PostgresDocumentStorage.cs`, Organizations `ExcelImportStore.cs`, Credit `CreditApplicationPersistence.cs`)
- Migration definitions/snapshots: `backend/src/Modules/<Module>/RY.<Module>/Infrastructure/Migrations/`
- Composition: `backend/src/Host/RY.Api/ModuleRegistry.cs`
- Ownership constraints: `docs/architecture/module-catalog.md`, `docs/architecture/financial-posting.md`
