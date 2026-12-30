# RY-CRM-005 implementation report

## خلاصه مدیریتی

بخش پشتیبانی گفت‌وگومحور به منوی پروفایل اپ خانه اعتبار اضافه شد، بدون تغییر نوار ناوبری اصلی. اولین پیام مشتری یک درخواست واقعی و ماندگار در موتور فعلی ثبت می‌کند. پاسخ‌های عمومی میان اپ مشتری و پنل عملیاتی مشترک‌اند؛ یادداشت‌های داخلی برای مشتری قابل مشاهده نیستند. آزمون‌های متمرکز موفق بودند و پذیرش PostgreSQL و مرورگر روی ایستگاه آزمون باقی است.

## Git and scope

- Start: `feature/ry-crm` at CRM-003 checkpoint `7b434ac93036b00cf2c3db8bc75ba49f571b2c7b`, with reviewed CRM-004 changes pending. Created and pinned CRM-004 checkpoint `fd5c4b655061dde135409f800526816bbcdbe927`.
- Finish: `feature/ry-crm` remains at the CRM-004 checkpoint with CRM-005 uncommitted. No CRM-005 candidate SHA, merge or push. CRM-001/002 `b0230ad3fdf493f68080e66bbf74b6ddfb44e22e` and MVP `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b` remain unchanged. The unrelated `docs/audits/RY-BNPL-AUDIT-001.zip` deletion was not staged or changed.

## Implemented behavior

[Profile and chat routes](../domains/crm/customer-app-ui.md) include Support history, first-message intake, and paged conversations. The [six customer API operations](../domains/crm/api-design.md#ry-crm-005-customer-support) retain Customer session, origin, CSRF, rate limits and no-store behavior. Identity supplies the owner; Customers supplies active and approved-verification state. The API rejects arbitrary write fields. Foreign and missing conversations share 404, and cursor lookup also checks owner, conversation and public audience. Response contracts expose a generic title, opaque IDs, a tracking reference, public status/activity and reply eligibility, and public message text and sender kind. They do not expose internal versions, notes, audit, credentials, priority or operators.

First message and existing-ticket replies use the same CRM tables and local host transaction as the Backoffice workflow, together with idempotent receipts and Audit metadata. No schema migration was added; `CustomerApp` uses the existing string source column. The approved customer reply rule resumes `WaitingForCustomer`. Public activity advances on public messages and changes to public status, not private notes, assignment, or equivalently mapped status transitions. Existing older activity values are not backfilled. A confirmed retry cannot create a duplicate; an uncertain result can be retried explicitly with the same payload and UUID while the composer is mounted. Drafts are not persistently stored and an unresolved result should be reconciled in conversation history after leaving the screen. No financial operation, unread indicator, reopening, live chat, or external delivery was added.

## Changed files

| Area | Paths |
|---|---|
| Host and CRM | `BrowserSecurity.cs`; `CrmModule.cs`; `Domain/Ticket.cs`; `Infrastructure/EfTicketStore.cs`; new `Application/CustomerConversations.cs` and `Presentation/CustomerSupportEndpoints.cs`; replaced the unused `Application/CustomerTicketQueries.cs` scaffold. |
| Customer App | `Account.tsx`, `Profile.tsx`, `Support.tsx`, `Support.css`, `Support.test.tsx`, `customer.test.tsx`. No Backoffice UI changes needed; existing conversation rendering already distinguishes Customer from Support. |
| Backend and browser tests | `CrmTicketEndpointsTests.cs`, `CrmTicketLifecycleTests.cs`, `CrmCustomerSupportTests.cs`, `frontend/tests/e2e/crm005.spec.ts`. |
| Documentation | CRM task, support center/UI/API and permission specs, CRM-004 QA pin, CRM-005 workstation QA, implementation report. |

## Verification

| Check | Result |
|---|---|
| Locked solution build, one MSBuild node | Passed with zero warnings and errors; integration tests compiled. |
| Focused CRM backend tests | 28 passed (route policy, lifecycle, owner-scope regressions and public activity). |
| Architecture boundaries | 7 passed. |
| Focused frontend | 8 chat tests and 1 Profile navigation test passed. The focused Profile command excluded 37 unrelated tests. |
| TypeScript, targeted ESLint, diff whitespace | Passed. |
| Live PostgreSQL and browser | PostgreSQL integration and opt-in Playwright scenarios were written; neither was executed. No screenshots captured. No full regression ran. |

Release 1 development features are present, not accepted or production-ready. Pin a reviewed CRM-005 candidate commit and execute the [workstation QA plan](../tasks/qa/RY-QA-CRM-005.md) with isolated synthetic fixtures, including migration/reset discipline, cross-app exchange, scope/notes isolation, concurrency, mobile RTL, and evidence capture. Preserve independent MVP acceptance gates. Anonymous or unverified intake, reopening, and support content retention remain separate decisions. CRM-006 was not started.
