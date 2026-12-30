# RY-QA-CRM-004: Backoffice Support Workspace QA

**Status:** deferred; do not execute as part of this documentation task. QA candidate pin: `fd5c4b655061dde135409f800526816bbcdbe927` (pending review; not an acceptance or deployment claim). Candidate code is uncommitted and must not be presented as an accepted build. Before acceptance, record exact candidate SHA, `git status --short --branch`, .NET/Node/pnpm/PostgreSQL/browser versions and effective fixture configuration. Do not claim a clean candidate while task changes remain uncommitted.

## Deterministic synthetic setup

Use an isolated QA workstation and dedicated disposable PostgreSQL database/Testcontainers only; no production/shared services or real identity providers. Pin tool versions to the repository's existing workflow. Start from the intended CRM-003 checkpoint and apply the candidate once to a fresh DB; separately test upgrade from the approved CRM-003 schema. Review migration SQL and verify CRM-only schema scope before applying. Record migration history before/after and confirm a second application does not duplicate schema or seed rows.

Use fixed, documented synthetic UUIDs and deterministic fixture builders for two approved/verified customers, one non-verified customer, two ready eligible ticket operators with distinct scope, one scoped supervisor, and actors lacking each route/action grant. Seed tickets across visible/invisible custody, assigned-to-self, assigned-to-other and unassigned states. Set UTC timestamps and stable references explicitly where fixtures allow. Use no real contact data; record fixture IDs and grant matrix, not secrets. Reset the isolated database to the same seed before each scenario group so counts and authorization outcomes are reproducible.

## Repository commands

Run from repository root with pinned SDK/toolchain; these are required evidence commands, not commands executed for this handoff:

```bash
dotnet build backend/RY.slnx -m:2 -p:RestoreLockedMode=true
dotnet test backend/tests/RY.UnitTests --filter 'FullyQualifiedName~CrmWorkspace|FullyQualifiedName~CrmTicket|FullyQualifiedName~CrmCustomer360Tests'
dotnet test backend/tests/RY.ArchitectureTests --filter 'FullyQualifiedName~Boundaries'
dotnet test backend/tests/RY.IntegrationTests --filter 'FullyQualifiedName~Crm_|FullyQualifiedName~Migrations|FullyQualifiedName~Api_serves_safe_metadata_health_registry_and_docs'
pnpm exec vitest run --maxWorkers=1 --testTimeout=20000 --config frontend/vitest.config.ts frontend/apps/backoffice/src/support frontend/apps/backoffice/src/Customer360.test.tsx frontend/packages/api-client/session.test.ts
pnpm typecheck
pnpm build
```

For live browser acceptance, use the repository's isolated loopback stack (`./scripts/dev.sh`, migrations via `./scripts/migrate.sh` only against the dedicated disposable DB). Export absolute paths outside the repository to separate, authenticated Admin Playwright states as `RY_CRM004_AGENT_STATE` and `RY_CRM004_LIMITED_STATE`. Export `RY_CRM004_CUSTOMER_ID`, `RY_CRM004_TICKET_ID`, `RY_CRM004_FOREIGN_TICKET_ID`, `RY_CRM004_CATEGORY_CODE` and `RY_CRM004_NOTE_MARKER` from the deterministic fixtures. The agent needs read/create/claim/manage/reply/internal-read/internal-write/resolve/close; the limited actor can read the seeded ticket but lacks both internal grants. Seed the foreign ticket outside agent scope. Run only on a fresh synthetic dataset:

```bash
RY_CRM004_E2E=isolated-local-synthetic pnpm exec playwright test -c frontend/playwright.config.ts frontend/tests/e2e/crm004.spec.ts
```

Do not include storage-state credentials in artifacts. Live selectors, migration, scope and isolation are still acceptance checks, not proven by Vitest.

## Required acceptance evidence

| Area | Deterministic check and expected evidence |
|---|---|
| Routes and independent grants | Verify direct navigation and API calls for `/crm`, inbox, mine, unassigned, new and detail using actors with each route grant independently removed. Denied routes must not fetch protected data; a grant to one route must not authorize another. Record status and sanitized trace evidence. |
| Visibility/count parity | With seeded visible and hidden tickets, compare dashboard counts, inbox rows, mine and unassigned results. Counts and empty states must equal only rows readable by that actor under the same effective ticket visibility predicate. Test filters and paging cannot reveal hidden totals. |
| Intake and ownership boundary | Verify exact verified synthetic customer lookup at `POST /api/v1/admin/crm/tickets/customer-lookup`; reject non-verified, malformed, missing and out-of-scope cases without enumeration. Demonstrate ticket-only lookup/create succeeds with required CRM grants and no additional owner Customer grants; owner grants remain unchanged. |
| Custody and assignee options | Ensure only currently eligible, ready, in-scope operators appear. Attempt out-of-scope assignment, stale eligibility, self-claim of already assigned ticket and supervisor override without its grant/reason. No option or assignment grants owner access. |
| Detail confidentiality and actions | Independently test public conversation vs internal note read/write, create, reply, assignment, transition, priority/category and history grants. Internal data never appears in public responses or previews. Test stale version, exact idempotent replay, changed-payload key reuse and concurrent conflicting actions. |
| Browser behavior | Test desktop and narrow viewport, keyboard focus, fa-IR RTL and mixed-direction IDs, loading/empty/error/denied states, direct links, session change and safe retry behavior. Dashboard links must not imply access to separately gated routes. Capture privacy-safe screenshots without tokens or customer data. |
| Persistence and side effects | Restart and reload to verify stable ticket/reference/history. Compare CRM-related audit and DB evidence. Confirm no owner schema access or financial-state mutation by workspace actions; use populated synthetic owner fixtures where available and snapshot relevant persisted rows before/after. |

For every command/scenario preserve exact SHA and clean/dirty status, tool versions, fixture seed/version, command and exit code, expected vs actual, sanitized console/TRX, DB/migration and audit evidence references, screenshots, failures and skipped checks. Do not report a pass without evidence. Any route-grant bypass, visibility/count mismatch, customer enumeration, note leak, owner-grant increase or mutation side effect blocks acceptance. Full filtered tests do not imply full regression.
