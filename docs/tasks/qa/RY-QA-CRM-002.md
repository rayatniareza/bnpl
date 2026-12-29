# RY-QA-CRM-002: Customer 360 workstation verification

**Required Git commit:** the exact reviewed and committed `feature/ry-crm` RY-CRM-002 candidate containing this task, CRM code and test artifacts. It does not yet have a new commit SHA in the delivery worktree. Record `git rev-parse HEAD` and `git status --short --branch` before every run; reject dirty/unidentified candidates for acceptance. `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b` is the independent Pre-CRM MVP baseline, not a Customer 360 test candidate. This task is the requested Customer 360 verification; the earlier RY-CRM-001 release-level advanced acceptance proposal is not authorized by this task.

## Environment and commands

Use the isolated company QA workstation with .NET SDK 10.0.405, Node 24, pnpm 10.28.2, Docker/Testcontainers PostgreSQL and Playwright Chromium or locally supported Chrome. Use synthetic profiles and synthetic provider configuration; do not connect to production databases or real providers. See [repository workflow](../../testing/testing-strategy.md). Execute from repository root with the pinned SDK on `PATH`:

```bash
pnpm install --frozen-lockfile
dotnet test backend/tests/RY.UnitTests --filter 'FullyQualifiedName~CrmCustomer360Tests'
dotnet test backend/tests/RY.ArchitectureTests --filter 'FullyQualifiedName~Boundaries'
dotnet test backend/tests/RY.IntegrationTests --filter 'FullyQualifiedName~Crm_|FullyQualifiedName~Api_serves_safe_metadata_health_registry_and_docs'
pnpm exec vitest run --config frontend/vitest.config.ts frontend/apps/backoffice/src/Customer360.test.tsx
pnpm typecheck
pnpm exec playwright install chromium
```

For live browser scenarios, start the isolated development stack with `./scripts/dev.sh` using documented local configuration, apply existing migrations using `./scripts/migrate.sh` if the fresh fixture setup requires it, and configure approved synthetic actor/customer bindings. Use the existing browser runner `pnpm e2e` when executing the workstation browser regression; the CRM-specific live scenarios below are explicit browser acceptance steps, not represented by the existing suite unless separately automated. For independent full release regression use `./scripts/test.sh` only in its authorized workstation task; individual runs do not constitute a full pass.

## Scenarios and expected results

| Layer | Verify | Expected evidence |
|---|---|---|
| Backend and PostgreSQL | Use two customers with distinct IDs/mobiles and separate operator grants. Exact UUID and normalized ASCII/Persian/Arabic mobile lookup, page 2 and invalid page/size/purpose. Confirm body-based request and no list-all endpoint. Inspect owner projection against actual saved values and check no CRM tables/migrations. | Match only in-scope customer, masked phone, deterministic page envelope, 400 on invalid input, no raw PII, no new schema or changes to domain records. |
| Security and isolation | Valid actor without grants, missing owner grant, missing CRM grant, lookup-only actor, non-root correctly scoped actor, root without binding, stale/revoked or malformed binding, incorrect origin and Customer cookie. Check CSRF failure on lookup. Compare valid foreign UUID and random UUID profile/section responses. Verify provisioning does not add owner grants just to enable CRM. | 401/403/404 as appropriate; no cross-customer records or counts through CRM, duplicate failure shapes do not disclose foreign existence. Grants and allowlists each required for every CRM access. Existing owner APIs preserve their independent permissions. |
| Audit | Correlate allowed lookup, read, KYC and Lending requests, denied scope and permission. Verify sanitized logs and audit. Simulate an owner timeout/unavailable response in a controlled QA fixture. | One relevant support event for handled access, approved metadata only, no raw lookup term/PII; unavailable is not successful empty. |
| Financial consistency | Seed an owner-approved synthetic contract and schedule through existing test fixtures; compare loan number/status/maturity, per-contract outstanding principal and installment number/status/due/remaining with Lending. Include one-Rial precision and a large amount beyond JS safe integer in test fixtures, another customer's contract, empty result and page boundaries. Compare before/after persisted owner facts. | Exact digits through JSON string and Toman render, dates Jalali/Tehran, only scoped rows, no summed or invented figures, no changes to Lending/Credit/Payment/Ledger state from CRM reads. |
| Frontend and browser | Log in with and without required grants. Navigate through CRM search and profile on a narrow phone viewport and desktop, verify direct links, hidden nav and no data calls for restricted sections. Test pending/empty/error/throttling/unavailable, user/session changes, keyboard focus, mixed-direction identifiers and contract pagination. | Working shell unchanged outside CRM; denied/unavailable/not implemented distinguishable; no play-acting UI for absent sections; no raw input in URL or shared cache key, no stale result across session changes. |

Record exact SHA, clean status, environment/tool versions, command and exit status, scenario, actual versus expected, TRX/console and privacy-safe screenshot paths, plus all failures, skips and blockers. Do not retain tokens, contact data or protected response bodies in screenshots/logs. Stop on ambiguous configuration or non-synthetic fixtures. No part of this workstation task was executed by RY-CRM-002.
