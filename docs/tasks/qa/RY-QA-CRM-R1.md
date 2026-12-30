# CRM Release 1 workstation QA index

Status: **not accepted**. Use this handoff packet alongside clean detached checkouts. The candidate is `c6489b5ba1fddb7cad127e44d63bb80dea274e8f`. This index and the updated QA pins were written after that commit and are intentionally not part of its source tree.

## Execution order

| Order | Specification | Exact source commit | Expected evidence |
|---|---|---|---|
| Separate track | [MVP testing strategy](../../testing/testing-strategy.md) | `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b` | Independent verification; never substitute a CRM checkpoint or CRM database. |
| 1 | [CRM-002 Customer 360](RY-QA-CRM-002.md) | `b0230ad3fdf493f68080e66bbf74b6ddfb44e22e` | Masking, owner contracts, role and scope isolation, exact amounts; no CRM schema. |
| 2 | [CRM-003 ticket engine](RY-QA-CRM-003.md) | `7b434ac93036b00cf2c3db8bc75ba49f571b2c7b` | Fresh/upgrade and repeat migration, transactional persistence, custody, note isolation, version and replay checks. |
| 3 | [CRM-004 Backoffice](RY-QA-CRM-004.md) | `fd5c4b655061dde135409f800526816bbcdbe927` | Dashboard count parity, ticket actions, independent Customer 360 permissions, browser evidence and concurrent claims. |
| 4 | [CRM-005 Customer chat](RY-QA-CRM-005.md) | `c6489b5ba1fddb7cad127e44d63bb80dea274e8f` | Cross-app exchange, scope/notes isolation, duplicate and closure controls, mobile RTL. Known fixture and product gates apply. |
| 5 | Consolidated candidate regression and review | Same CRM-005 commit | Recheck 002–004 critical flows on the final candidate and compare populated owner financial fixtures before and after CRM activity. Separate owner approval is required; individual milestone passes do not certify the integrated release. |

## Retrieve the source

`git ls-remote origin refs/heads/main refs/heads/feature/ry-crm` advertised `origin/main` at `4c70341e461113e173203434324fd6164e2cac41` and no CRM branch. The local MVP commit is not reachable from that observed `main`. Other remote refs were not used to establish availability. A normal clone of the observed `main` is therefore insufficient. No push or bundle transfer was performed during handoff.

Use the approved internal transfer channel for a full-history bundle and this separate handoff packet (this index, status/report, and updated QA specs). From the laptop repository, use a new bundle destination in an approved directory:

```bash
git bundle create /approved/transfer/ry-crm-r1.bundle refs/heads/main refs/heads/feature/ry-crm
git bundle verify /approved/transfer/ry-crm-r1.bundle
git bundle list-heads /approved/transfer/ry-crm-r1.bundle
```

On the workstation, import into an authorized clone using dedicated refs that do not replace workstation branches:

```bash
git bundle verify /approved/transfer/ry-crm-r1.bundle
git fetch /approved/transfer/ry-crm-r1.bundle refs/heads/main:refs/qa/crm-r1/mvp refs/heads/feature/ry-crm:refs/qa/crm-r1/candidate
git rev-parse refs/qa/crm-r1/mvp refs/qa/crm-r1/candidate
git worktree add --detach /approved/worktrees/ry-crm-r1 c6489b5ba1fddb7cad127e44d63bb80dea274e8f
```

Verify all five pins with `git cat-file -t <sha>`; create analogous separate detached worktrees for earlier checkpoints. The bundle contains committed history, not working files, `.env`, private fixtures, or the unstaged archive deletion. Keep the separately delivered QA packet outside the tested worktrees. Before every run record `git rev-parse HEAD` and `git status --porcelain --untracked-files=all`; require the expected SHA and empty porcelain output.

## Environment and migration

Use the repository-pinned .NET SDK (`global.json`: 10.0.405 with patch roll-forward), Node 24, pnpm 10.28.2, Docker Engine/Compose and Testcontainers/PostgreSQL 17, and Playwright Chromium or the documented local Chrome setup. Run from each clean checkout. Use distinct Compose project names and disposable PostgreSQL state per milestone; avoid port collisions. The default loopback stack uses API `8080`, Customer `5173`, and Backoffice `5176`; keep origins, ports, CORS and Playwright configuration aligned. No production credentials, real records, external identity providers, or shared services. Use synthetic OTP/KYC via the repository's development workflow.

1. Prepare tooling and resolve `pnpm install --frozen-lockfile`; use `pnpm exec playwright install chromium` where required. `./scripts/setup.sh` provisions local Compose configuration; verify the target project, database and provider settings before services start.
2. Review migration SQL first. Apply the repository's order via `./scripts/migrate.sh` against the dedicated disposable database only. The host migrates Audit, Identity and Customers first; the existing owner schemas follow in `ModuleRegistry`, then CRM last from CRM-003 onward. CRM adds only `20261229200344_TicketFoundation`, including nine flat categories; CRM-004/005 add no migration. Test CRM-002 to 003 on a dedicated upgrade database and confirm no duplicate seed rows on reapplication. A fresh CRM-005 DB and the CRM-004 schema upgrade path both need evidence. Do not reverse migrations on a newer test DB to evaluate an older checkpoint.
3. Use `./scripts/dev.sh` on the isolated workstation for the live browser stack. Seed accounts, grants, customer bindings and reproducible owner/ticket facts only after migration. Keep authenticated Playwright state outside the repository and out of artifacts. Re-seed known state before mutating scenarios; separate PostgreSQL Testcontainers from live browser fixture data.

## Fixture and permission profiles

| Profile or dataset | Required setup |
|---|---|
| Two approved customers and one unverified customer | Distinct synthetic mobiles/identities to avoid OTP cooldown. The approved pair gives true ownership-denial evidence distinct from the unverified `403`; retain a random missing conversation ID for shape comparison. |
| Customer 360 reader | `customers.read` plus `crm.customers.lookup`/`crm.customers.read`; mobile lookup additionally needs `customers.read_sensitive`. KYC requires `customers.kyc.read` plus `crm.customers.kyc_read`; Lending requires `lending.read` plus `crm.customers.financial_read`. Owner grants must be independently authorized, not added just to enable CRM. Seed approved KYC and customer-linked loan/installment examples, exact fractional-Toman display and a foreign loan. |
| Ticket-only agent | `crm.tickets.read` plus scenario-specific create, assign_self, assign, manage, reply, resolve, close, priority, category, history and independent internal read/write grants as needed. No owner financial grants. Include a scoped supervisor, a different eligible assignee, an out-of-scope destination, an agent denied custody, an operator without internal grants, and root without a binding as separate negative profiles. |
| Scope bindings and state | Use trusted `Crm:CustomerAccess:<actor-guid-D>:<index>` settings (environment equivalent uses `__` separators). Use different scoped and foreign IDs; grants and custody alone cannot broaden scope. Seed unassigned/claimed/foreign tickets, public text and a synthetic internal-note marker. Include active `other`, optional active topic, and an isolated scenario where `other` is inactive. |

See [permission model](../../domains/crm/permission-model.md), [Customer 360 provisioning](../../domains/crm/customer-360.md), and the individual QA specs for named browser variables and exact actor grants.

## Commands and acceptance evidence

Use each linked spec's exact filters and fixtures on its pin. Shared command families are `dotnet build backend/RY.slnx -m:2 -p:RestoreLockedMode=true`, `dotnet test backend/tests/RY.UnitTests --filter ...`, `dotnet test backend/tests/RY.ArchitectureTests --filter ...`, `dotnet test backend/tests/RY.IntegrationTests --filter ...`, `pnpm typecheck`, `pnpm build`, and `pnpm exec vitest run --maxWorkers=1 --config frontend/vitest.config.ts <specified files>`. For live CRM-004/005 run the individual opt-in Playwright commands in those specs. `./scripts/test.sh` is reserved for separately authorized comprehensive workstation verification; no such run occurred in this handoff.

Record SHA, clean status, tool versions, fixture identity/version (no PII), command and exit status, expected vs. actual, sanitized TRX/console/migration/audit output, and mobile/desktop screenshots for executed browser checks. Classify failed or blocked checks explicitly, including the CRM-005 fixture defects; do not silently change a pinned checkout to make a run pass. A fix needs a newly reviewed immutable candidate and rerun. Authorization, note privacy, persistence, duplicates, financial integrity, and the agreed release prerequisites must have evidence before acceptance.
