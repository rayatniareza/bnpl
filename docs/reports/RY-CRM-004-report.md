# RY-CRM-004 implementation report

## خلاصه مدیریتی

محیط کار پشتیبانی در پنل عملیاتی خانه اعتبار به موتور درخواست‌ها متصل شد. داشبورد و فهرست‌ها فقط داده‌های مجاز هر اپراتور را نشان می‌دهند. ثبت و تخصیص درخواست، پاسخ عمومی، یادداشت داخلی و تغییر وضعیت از همان پنل قابل انجام است. آزمون‌های متمرکز موفق بودند؛ پذیرش مرورگر و PostgreSQL روی ایستگاه آزمون باقی است.

## Git and scope

Initial branch: `feature/ry-crm` at CRM-001/002 checkpoint `b0230ad3fdf493f68080e66bbf74b6ddfb44e22e`. CRM-003 was selectively committed as `7b434ac93036b00cf2c3db8bc75ba49f571b2c7b`; the QA specification now pins that checkpoint. Final branch remains `feature/ry-crm` at that SHA with CRM-004 uncommitted. No CRM-004 candidate SHA, merge or push. The MVP baseline on `main` remains `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b`. The unrelated audit archive deletion remains unstaged and untouched.

## Delivered workspace

The [workspace inventory](../domains/crm/backoffice-support-workspace.md) documents `/crm`, `/crm/customers`, `/crm/tickets`, `/crm/tickets/mine`, `/crm/tickets/unassigned`, `/crm/tickets/new` and `/crm/tickets/:id`. Operators can follow real scoped counts and activity, apply server-backed inbox filters, claim work, verify a customer for intake, and manage messages, notes, assignment, classification, transitions and paged history. Customer 360 links to scoped lists, individual tickets and intake through independently authorized links. Ticket-only operators require no financial privileges and need no Customer 360 access.

The [permission matrix](../domains/crm/permission-model.md#implemented-ticket-access) and [API inventory](../domains/crm/api-design.md#implemented-ticket-api) describe exact workspace reads and retained custody rules. The backend adds scoped dashboard aggregation, exact verified-customer lookup, bounded assignee options, optional intake priority and classification history. No new migration, table, notification delivery, or financial operation was added. Inbox and detail fall back to opaque customer/operator IDs and historical category codes where a safe display label is not available; intake displays the masked mobile. The engine's approved `New` intake, explicit triage and terminal rules remain unchanged.

Mutations use the current version and a stable operation key on POST and PUT. Pending requests block duplicate clicks; an uncertain result permits only a user-initiated retry of the same command and payload. A conflict refreshes authoritative state while preserving in-memory drafts for review. Session and route changes invalidate protected screens and cancel pending client requests; cancellation is not a guarantee of server rollback. No private drafts are stored persistently.

## Changed files

| Area | Files |
|---|---|
| CRM | `Application/{Customer360Queries,TicketCommands,TicketContracts,TicketQueries}.cs`, `Domain/Ticket.cs`, `Infrastructure/{ConfiguredCustomerAccess,EfTicketStore,EligibleTicketOperator}.cs`, `Presentation/TicketEndpoints.cs` |
| Owner contracts | Customers `Contracts/ICustomerSupportLookup.cs`, `Infrastructure/SupportLookup.cs`; Identity `Contracts/IStaffEligibility.cs`, `Infrastructure/Sessions.cs` |
| Frontend | Backoffice `main.tsx`, `Customer360.tsx`, `Customer360.test.tsx`, `support/{SupportPages,TicketDetail,shared}.tsx`, `support/inboxFilters.ts`, three focused support test files; shared `api-client/index.ts` |
| Verification | `CrmWorkspaceTests.cs`, CRM actor/contract test updates, `frontend/tests/e2e/crm004.spec.ts` |
| Documentation | CRM task and QA specs, live workspace/UI/API/permission docs, updated CRM-003 QA pin and this report |

## Verification

| Check | Result |
|---|---|
| Locked `dotnet build backend/RY.slnx -m:1` using the repository-local SDK | Passed with zero warnings and errors; integration tests compiled but were not executed. |
| Focused backend CRM unit tests using the repository-local .NET SDK, locked restore and one MSBuild node | 27 passed, including route authorization metadata and offline PostgreSQL SQL translation. Parallel attempts were interrupted by the laptop resource limits. |
| Focused Vitest for support, Customer 360 and session transport using one worker | 45 passed on final rerun. Covers grants, dashboard data, filters/paging, creation, claim, conversation/notes, actions, conflict handling and stable operation keys. |
| TypeScript, targeted ESLint, diff whitespace | Passed. |
| Live Playwright and PostgreSQL | Opt-in browser scenarios and fixture requirements documented; neither the browser scenarios nor live PostgreSQL integration were run. No screenshots were captured. Full regression was not run. |

The [workstation QA specification](../tasks/qa/RY-QA-CRM-004.md) requires a clean reviewed candidate commit and isolated synthetic fixtures. Verify the pinned migration, scope and custody parity, note isolation, concurrent actions, and live browser flow before acceptance. Reopening, unverified-customer intake and external delivery remain unresolved or deferred. For CRM-005, use the customer-safe application contracts, enforce identity ownership at the Customer API, and keep internal note/history types out of its wire contract. CRM-005 was not started.
