# RY-CRM-003 implementation report

## خلاصه مدیریتی

موتور ثبت و رسیدگی به درخواست‌های پشتیبانی پیاده‌سازی شد. اپراتور فقط در محدوده مشتری و مسئولیت مجاز خود می‌تواند درخواست را ببیند یا تغییر دهد. پاسخ عمومی از یادداشت داخلی جداست و تغییر وضعیت و تخصیص در تاریخچه ثبت می‌شود. هیچ عملیات مالی، بارگذاری پیوست یا ارسال پیام بیرونی اضافه نشده است. آزمون‌های متمرکز موفق بودند؛ پذیرش PostgreSQL و مرورگر روی ایستگاه آزمون باقی است.

## Git and implementation

- Start: `feature/ry-crm` at Pre-CRM Baseline `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b`, with the CRM-001/002 changes pending and an unrelated deletion of `docs/audits/RY-BNPL-AUDIT-001.zip`. The deletion was not staged or changed.
- CRM-001/002 checkpoint and final `HEAD`: `b0230ad3fdf493f68080e66bbf74b6ddfb44e22e`. Independent CRM-002 workstation QA uses this exact SHA. `main` and the MVP baseline remain unchanged. CRM-003 is uncommitted; there is no candidate SHA yet. No merge or push was made.
- The [Admin endpoint inventory](../domains/crm/api-design.md#implemented-ticket-api) specifies ticket CRUD-style intake/read with explicit action routes, classification and assignment, separate paged public messages and internal notes, status and assignment histories, categories, and the five-item Customer 360 summary. No public Customer routes or agent workspace navigation. Customer-safe application reads derive ownership from Identity and expose no operator IDs, internal notes, or internal versions.
- The [state matrix](../domains/crm/ticket-state-machine.md) preserves `New` intake and explicit `Open` triage. Normal priority, unassigned creation, required public resolution, explicit closure, terminal closed/cancelled, and no reopen until approval. Author identity and source are server-derived. Ticket scope is the intersection of current permission, customer allowlist, and custody; assignment independently verifies the destination's scope and Identity grant. Ticket-only work does not require expanded Customers or Lending grants.
- Migration `20261229200344_TicketFoundation` adds `crm.ticket_categories`, `crm.tickets`, `crm.ticket_messages`, `crm.ticket_history`, `crm.ticket_operation_receipts` and the module migration history. It seeds nine flat Persian categories. Within-schema FKs, identity-based unique references, optimistic versions, scoped query indexes and per-actor operation keys are persisted. Transaction-scoped locks serialize conflicting operations, while the host transaction buffers the success response until CRM and Audit commit. Audit receives metadata only, never message or note bodies.

## Changed files

| Area | Paths |
|---|---|
| CRM | `backend/src/Modules/Crm/RY.Crm`: `Application/{CustomerTicketQueries,TicketCommands,TicketContracts,TicketQueries}.cs`, `Domain/{Ticket,TicketCategory,TicketHistory,TicketMessage,TicketOperationReceipt,TicketText}.cs`, `Infrastructure/{CrmDbContext,EfTicketStore,EligibleTicketOperator}.cs`, `Infrastructure/Migrations/` (migration, designer, snapshot), `Presentation/TicketEndpoints.cs`, module registration, project and lockfile. |
| Host and Identity | `RY.Api/{BrowserSecurity,ModuleRegistry}.cs` and lockfile; `RY.Identity/{Contracts/IStaffEligibility,Domain/Permissions,IdentityModule,Infrastructure/Sessions}.cs`. |
| Tests | `CrmTicket{Application,Endpoints,Lifecycle}Tests.cs`, `CrmTicketTests.cs`, `PostgresTests.cs`, `Boundaries.cs` and test lockfiles. |
| Frontend | `frontend/apps/backoffice/src/Customer360{,.test}.tsx`: independent permission gate, recent-ticket table, empty state and no unfinished navigation. |
| Docs | Module catalog, CRM architecture/API/database/permission/lifecycle and ticket management docs, CRM-003 task and QA docs, pinned CRM-002 QA checkpoint, this report. |

## Verification

| Check | Result |
|---|---|
| Locked `dotnet build backend/RY.slnx -m:2 -p:RestoreLockedMode=true` using the local SDK | Passed, zero warnings/errors; compiles workstation integration tests. |
| CRM ticket and Customer 360 unit filter | 20 passed, including route materialization without database access, lifecycle, field/permission validation and Customer 360 regression. |
| Architecture `Boundaries` filter | 7 passed after making the generated migration internal. |
| Customer 360 Vitest file | 14 passed, including new summary, permission and empty-state cases. |
| `pnpm typecheck`, targeted ESLint, `git diff --check` | Passed. |
| EF idempotent migration SQL and snapshot check | Offline SQL inspected, CRM schema only, zero pending model changes. No migration applied. |
| PostgreSQL integration and live acceptance | Tests for schema, persistence, note separation, scope, version/replay, paging, Customer 360 and unchanged financial records written/compiled, not run. Upgrade, concurrent claims/status, Audit rollback under injected failure, and populated financial evidence are workstation acceptance scenarios. No full regression or Playwright. |

## Decisions and next slice

Approve who may reopen resolved tickets and within what window; whether `New` intake may be skipped; and alternate intake for unverified customers who need registration or KYC assistance. No attachment/retention automation, delivery, typed financial links, organization/merchant support, or auto escalation is enabled. Keep typed links deferred until a narrow owner contract and field policy are selected. Approve support content retention before any production rollout.

For RY-CRM-004, use the live Admin API and fresh read-after-conflict, persist the same operation key across safe retries, and enforce independent grants for public and internal-note composers. Keep unassigned and mine as filtered views until queues exist. Do not expose inactive actions or customer routes. [Workstation QA](../tasks/qa/RY-QA-CRM-003.md) requires a clean reviewed candidate commit. RY-CRM-004 was not started.
