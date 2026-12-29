# RY-CRM-002 implementation report

## خلاصه مدیریتی

نمای یکپارچه و فقط‌خواندنی مشتری در پنل عملیاتی خانه اعتبار پیاده‌سازی شد. اپراتور فقط مشتریان تعیین‌شده در محدوده دسترسی خود را می‌بیند. شماره همراه پوشانده می‌شود و وضعیت احراز هویت، قراردادها و اقساط فقط با مجوزهای جداگانه نمایش داده می‌شوند. داده‌های بدون قرارداد خواندن معتبر، از جمله سقف اعتبار و سوابق خرید، پرداخت و استرداد، در این مرحله نمایش داده نمی‌شوند. هیچ قاعده مالی یا ساختار پایگاه داده تغییر نکرده است. آزمون‌های متمرکز انجام شدند؛ پذیرش روی ایستگاه آزمون همچنان باقی است.

## Implementation and Git evidence

| Item | Result |
|---|---|
| Start | `main`, `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b` (`Pre-CRM Baseline`), ahead of `origin/main` by 2. Commit existence verified. Working tree already contained untracked RY-CRM-001 documents and a tracked deletion of `docs/audits/RY-BNPL-AUDIT-001.zip`. |
| Finish | `feature/ry-crm`, based on the same SHA, implementation uncommitted. `main` and the baseline commit remain unchanged. No commit, tag or push. The pre-existing archive deletion was left untouched. RY-CRM-001 documents were retained, with scoped updates to reflect implementation. |
| Surface | CRM Customer Search and profile in Backoffice; exact UUID or authorized mobile, masked results, current account status, independent KYC status and Lending contracts/installments. No other CRM routes or placeholders. |
| Contracts | Added Customers-owned `ICustomerSupportLookup` with a minimal masked projection and exact subject-filtered lookup. Reused Lending `ILoanBook.ListAsync` with verified customer ID, Audit `IAuditWriter`, and current Identity Admin policies. Consumer does not query another schema, repositories or admin HTTP. |
| Data | No migrations, physical CRM schema, persisted projections, financial commands or data duplication. Existing Audit storage records access metadata. Only owner-provided per-contract and installment amounts are returned, as exact string IRR; no CRM totals. |

## Changed files

| Area | Paths |
|---|---|
| Backend wiring | `backend/RY.slnx`; `backend/src/Host/RY.Api/{ModuleRegistry.cs,Program.cs,ApiErrors.cs,packages.lock.json}` |
| CRM | `backend/src/Modules/Crm/RY.Crm/{RY.Crm.csproj,CrmModule.cs,packages.lock.json,Domain/LookupIdentifier.cs,Application/Customer360Queries.cs,Infrastructure/ConfiguredCustomerAccess.cs,Presentation/Customer360Endpoints.cs}` |
| Ownership and access | `backend/src/Modules/Customers/RY.Customers/{CustomersModule.cs,Application/Views.cs,Contracts/ICustomerSupportLookup.cs,Infrastructure/SupportLookup.cs}`; `backend/src/Modules/Identity/RY.Identity/Domain/Permissions.cs`; `backend/src/Modules/Audit/RY.Audit/{Contracts/IAuditWriter.cs,Infrastructure/AuditWriter.cs}` (optional explicit cancellation, existing callers retain request cancellation). |
| Backoffice | `frontend/apps/backoffice/src/{Customer360.tsx,Customer360.test.tsx,main.tsx,Modules.tsx,Reviews.tsx}` |
| Backend tests | `backend/tests/RY.UnitTests/{CrmCustomer360Tests.cs,OrganizationsExcelTests.cs,packages.lock.json}`; `backend/tests/RY.ArchitectureTests/{Boundaries.cs,packages.lock.json}`; `backend/tests/RY.IntegrationTests/{CrmCustomerAccessTests.cs,PostgresTests.cs,RiskPersistenceTests.cs,packages.lock.json}` |
| Documentation | `docs/architecture/module-catalog.md`; `docs/domains/crm/{overview,architecture,api-design,permission-model,backoffice-ui,qa-plan,customer-360,customer-360-field-contracts}.md`; `docs/tasks/RY-CRM-002.md`; `docs/tasks/qa/RY-QA-CRM-002.md`; this report. |

## Security and limits

Existing Admin origin, session, CSRF, global actor rate limit and no-store behavior remain in force. The server requires current owner and CRM grants together, plus exact per-actor customer scope from trusted configuration read on each request. No implicit root, institution, or organization bypass. Missing and out-of-scope subjects share a 404 for profile and sections; denied requests do not log supplied identifiers. Normalized exact search is body-based and yields at most one candidate within available scope. Two section routes independently check KYC/Lending grants and resolve the customer before source reads. Instances and retries do not fall back to another customer's data. See the [API and provisioning details](../domains/crm/customer-360.md).

Provision only operators with independently approved owner grants. The CRM allowlist restricts CRM routes, not existing owner APIs; do not broaden operator grants just to enable CRM. Dedicated CRM-only access with narrower owner entitlements remains blocked pending owner approval.

The [owner field matrix](../domains/crm/customer-360-field-contracts.md) lists withheld PII and KYC documents, organization membership history, Credit sums/availability, product version labels, risk, purchases, payments/repayments, refunds, customer-wide outstanding/overdue figures, and collection state. Scope operation needs approved explicit bindings; broader support-pool/organization policies are unresolved. Supported operations remain under the existing development host gate. `hasMore` is only a continuation hint because Lending supplies fixed pages without totals. Lookup POST cannot be aborted with the shared client; Backoffice discards responses after the lookup is superseded or unmounted. Unsupported capabilities have no workspace links.

## Validation and release boundary

| Command or evidence | Result |
|---|---|
| `.dotnet/dotnet build backend/RY.slnx -m:2 -v:quiet -p:RestoreLockedMode=true` | Passed, zero build warnings/errors; compiles new PostgreSQL/integration tests without executing them. |
| `.dotnet/dotnet test backend/tests/RY.UnitTests --no-build --filter FullyQualifiedName~CrmCustomer360Tests -v:quiet` | 8 passed. Covers exact input normalization, validation, fail-closed configuration, isolation, auditing, exact monetary mapping and missing/empty/unavailable source behavior. |
| `.dotnet/dotnet test backend/tests/RY.ArchitectureTests --no-build --filter FullyQualifiedName~Boundaries -v:quiet` | 7 passed. Includes CRM assembly boundaries and approved module edges. |
| `pnpm exec vitest run --config frontend/vitest.config.ts frontend/apps/backoffice/src/Customer360.test.tsx` | 12 passed. Covers navigation/grants, search, profile, restrictions, failures/empty states, monetary and date formatting. |
| `pnpm typecheck`; targeted `pnpm exec eslint … --max-warnings 0` | Passed after correcting the shared display-name helper's overly broad parameter type. |
| `pnpm build` | All four bundles compiled; Vite reported nonblocking chunk-size advisories. |
| New `Crm_` PostgreSQL tests | Written and compiled; not run. They cover authenticated API lookup and profile shape, masking, pagination, scope isolation and owner/CRM permission pairs, plus Audit metadata. |

No full backend or frontend regression, PostgreSQL runtime suite, live Playwright, provider activity or financial integrity execution. See [Customer 360 workstation QA](../tasks/qa/RY-QA-CRM-002.md). No MVP or production acceptance claim. A new approved candidate commit is needed for workstation acceptance; the baseline SHA is not the candidate.

For **RY-CRM-003**, reuse session and owner-scope controls but define ticket assignment/custody rules independently of this config allowlist. Add only ticket-owned persistence when authorized. Preserve read-only financial boundaries and specify attachment retention, notice durability and the final ticket lifecycle before opening ticket routes. No RY-CRM-003 work was started.
