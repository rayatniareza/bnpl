# Test Coverage Audit

**Audit:** RY-BNPL-AUDIT-001, test coverage workstream 17
**Disposition:** Current verification is unperformed. Historical evidence is mixed and cannot be substituted for a current full-gate pass.

## Current audit execution status

No tests, builds, package audits, Compose startup, migrations or browser runs were executed for this audit. This is an intentional read-only audit; it is not a pass or failure result.

The repository-local pinned executable `.dotnet/dotnet` was absent at inspection (no matching file). `docs/tasks/RY-BNPL-009-progress.md:54` records that the temporary native SDK had been removed and downloads timed out; lines 49 and 55 record earlier use of a temporary SDK, not a currently available one. Consequently, this audit does not claim that a current backend build or .NET test run was possible or attempted. A globally installed SDK was not probed or treated as the pinned SDK.

At kickoff the worktree contained dirty changes to authentication, Identity, host, frontend, Compose and tests, plus untracked SMS.ir code/tests and a migration. They later appeared in HEAD `4f1b8fa` while audit work was underway. Source inventory below describes the observed code; it is not the kickoff commit inventory and gives no execution status.

## Current source inventory (static counts only)

Counts were derived by matching declarations in source files; no test runner was involved.

| Source area | Static count | Count basis and caveats |
| --- | ---: | --- |
| Backend unit | 106 | Lines bearing xUnit `[Fact]` or `[Theory]` in `backend/tests/RY.UnitTests/**/*.cs`. A theory declaration can expand to multiple runtime cases; this is not a passed-case count. Includes SMS.ir unit tests added in `4f1b8fa`. |
| Backend architecture | 7 | `[Fact]`/`[Theory]` declaration lines under `backend/tests/RY.ArchitectureTests`. Not executed in this audit. |
| Backend integration | 90 | `[Fact]`/`[Theory]` declaration lines under `backend/tests/RY.IntegrationTests`. The project references PostgreSQL Testcontainers; declarations do not establish Docker availability or a pass. Includes SMS.ir HTTP tests added in `4f1b8fa`. |
| Backend total | 203 | Sum of the three declaration counts above (106 + 7 + 90). Not a runtime count and not comparable directly with historical expanded test-case totals. |
| Frontend unit/component | 112 | 110 `it(` plus 2 `test(` declarations in current `*.test.ts` and `*.test.tsx` files. This is source inventory only; it does not report Vitest results. |
| Browser E2E | 8 spec files | Eight `*.spec.ts` files were found in `frontend/tests`; helpers/fixtures also exist. File count is not test-case count or pass evidence. |

The script `scripts/test.sh` is intended to run locked restore, generator tests, Release build, .NET suites, pnpm install/typecheck/lint/Vitest/build and Playwright (`scripts/test.sh:5-24`). `.github/workflows/ci.yml` invokes setup, development stack and that script, then uploads artifacts (`ci.yml:19-32`). Workflow configuration is not evidence that CI ran successfully against the current dirty worktree.

## Historical execution evidence (kept separate)

These counts are transcribed from named repository reports. They belong to different checkpoints, scopes and environments; do not sum them, average them, or label them current.

| Report/checkpoint | Reported evidence | Limitation |
| --- | --- | --- |
| `docs/reports/RY-BNPL-009-report.md:23,29-35` | 60 Chrome fixture cases; 132 frontend unit tests; 154 backend unit tests; 7 architecture checks; 112 disposable PostgreSQL integration cases. | The report says the Chrome fixtures do not validate live persistence or actual credit submission (`:23`) and the migrations were tested in disposable PostgreSQL (`:35`). It is historical and does not cover current uncommitted changes. |
| `docs/reports/RY-BNPL-009-report.md:60-66` | Earlier checkpoint: 107 frontend tests; 153 backend unit tests; 7 architecture tests; 106 disposable PostgreSQL cases; 24 Chrome visual cases. | Explicitly an earlier checkpoint (`:54-56`), superseded by later report evidence and not a current run. |
| `docs/reports/RY-BNPL-009.3-report.md:55` | Mandatory `scripts/test.sh` run: restore/generator/Release build passed; 7 architecture and 154 unit tests passed; integration ended 91 passed and 21 failed after disposable PostgreSQL connection loss; script exited nonzero before frontend/browser stages. | This is a failed full run, not a full-gate pass. Failure was reported during PostgreSQL setup/connection loss, but still means the suite failed. |
| `docs/reports/RY-BNPL-009.3-report.md:64` | A later interrupted regression passed 112 PostgreSQL, 154 unit and 7 architecture tests; Vitest then reported 125 passed and 10 failed. A standalone rerun with `VITEST_MAX_WORKERS=1` reported 135 passed. | The standalone Vitest pass is a separate run. The report says the interrupted run did not reach build/browser stages and a fresh uninterrupted run was pending. Do not combine 135 with the earlier results into a complete pass. |
| `docs/tasks/RY-BNPL-009-progress.md:87,96` | Historical earlier checkpoint: 107 then 132 frontend; 153 then 154 backend unit; 7 architecture; 106 then 112 PostgreSQL integration. | These are checkpoint-specific statements and repeat the report history; they are not independent/current executions. |
| `docs/reports/RY-BNPL-006-008-R01-report.md:32-34` | Targeted checks and two focused isolated Chrome runs are described; complete uninterrupted regression and original requirement counts remain outstanding. | A focused pass is not the final regression gate. Report explicitly says “Not ready for Task 009.” |

## Coverage observations and gaps

- Security unit/integration source includes identity domain, authorization, CSRF, OTP expiry/cooldown and synthetic HTTP cases (`IdentityTests.cs`, `AuthorizationTests.cs`, `SyntheticHttpTests.cs`). No current production Compose default, TLS-edge, missing-config, deployment-secret-source or production route exposure test was found.
- SMS.ir adapter unit and HTTP test sources were added in `4f1b8fa`. They can provide local contract/failure-mode coverage; they do not prove provider account authorization, carrier delivery, sender-line restrictions, real recipient behavior or successful live production delivery. No provider request was made for this audit.
- PostgreSQL integration sources cover workflows, authorization and concurrency, but execution requires the disposable test infrastructure. Historical reports document interrupted runs and Docker/Testcontainers compatibility/readiness blockers; no current integration run was performed.
- Existing E2E sources and historical screenshots cover selected fixture and authenticated paths. Historical reports explicitly leave broader live acceptance, recovery scenarios, cross-browser behavior and/or final uninterrupted gates open. E2E file count is not acceptance coverage percentage.
- No evidence in this audit established current dependency vulnerability scans, SAST/DAST, production load/performance testing, backup restore, disaster-recovery exercise, or independent penetration testing.

## Test evidence rule

Every future result should state exact command, source revision/worktree state, environment, suite, actual passed/failed/skipped counts, and blockers. Preserve failed or interrupted runs; do not report a separately rerun subset as a full regression pass. Run against disposable/test data only, never production data.
