# RY-BNPL-001 — Engineering Report

## 1. Executive Summary

Implemented and verified locally on 2026-12-19. The development stack is running. All 72 automated cases passed, including real PostgreSQL and browser tests. No business transactions, credentials for users or artificial financial records were introduced. This is a development foundation, not a production release. Hosted CI and formal accessibility certification were not performed.

## 2. Environment

Intel macOS 12.7.6; Docker Desktop 4.20.1, Engine 24.0.2 (API 1.43), Compose 2.18.1; PostgreSQL 17.10; local .NET SDK 10.0.405, ASP.NET Core and EF tools 10.0.16; Node 24.11.0, pnpm 10.28.2, Vite 8.4.4, Vitest 4.1.5, Playwright 1.60.0 with installed Chrome 150.0.7871.125. The original host had SDKs 8 and 9 only. The official SDK install is ignored under `.dotnet`; pnpm was installed globally.

## 3. Implemented Architecture

One ASP.NET Core process composes internal Identity and Customers layers. Each owns a DbContext, schema and EF history. Other contexts are registry entries. Dependency injection and published contracts are the in-process integration convention; no durable messaging is claimed. The kernel contains exact money and result primitives. Serilog, OpenTelemetry instrumentation, correlation, sanitized Problem Details and health checks cover operational behavior. Four React routers consume shared typed fetch, localization, Tailwind tokens and accessible controls. See [overview](../architecture/overview.md).

## 4. Repository Changes

Started from an empty Git repository without commits, instructions, applications, or pre-existing changes. Added `backend/RY.slnx` with four production projects and three test projects, central props and locks, four apps under `frontend/apps`, and UI, shell, tokens, localization, API client, utilities, TypeScript and ESLint packages. Added root workspace config, Compose, Dockerfiles, scripts, GitHub Actions, guidance and documentation. No prior files deleted or history changed. `.env`, local SDK, outputs and screenshots are ignored.

## 5. Architecture Decisions

- One operator and one deployable API avoid premature tenancy and network boundaries. Internal types plus compiled checks replace five projects per context.
- Separate schema histories preserve migration ownership. Development uses one database role; schema ownership is not a database security sandbox.
- Checked signed long IRR and decimal-string JSON prevent floating-point loss. BigInt formatting preserves fractional Toman. UTC instants are distinct from Tehran business dates and Jalali presentation.
- Development migrations run as a separate command, not on normal API startup. Optional Redis is outside readiness. The [12 ADRs](../adr/) document alternatives and tradeoffs.

## 6. Running Services

Addresses apply on the development Mac. No external publication or remote forwarding.

| Service | URL | Status | Verified |
|---|---|---|---|
| Backend API | http://localhost:8080/api/v1/system/info | Running | HTTP 200, version 0.1.0 |
| Swagger | http://localhost:8080/swagger | Development only | Chrome rendered five operations |
| Customer App | http://localhost:5173 | Running | Chrome |
| Merchant Portal | http://localhost:5174 | Running | Chrome |
| Payment Gateway | http://localhost:5175 | Running | Invalid session rendered |
| Backoffice | http://localhost:5176 | Running | Live system metadata and health |
| PostgreSQL | localhost:5432 | Running | SQL and readiness |
| Redis | localhost:6379 | Optional profile disabled | NOT RUN |

## 7. Build Results

Commands from repository root; the complete local gate was `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` (passed).

| Command | Observed result |
|---|---|
| `.dotnet/dotnet tool restore` | EF tooling available; initial migrations generated |
| `.dotnet/dotnet restore backend/RY.slnx --locked-mode` | Passed |
| `.dotnet/dotnet build backend/RY.slnx -c Release --no-restore` | Seven projects, zero warnings/errors |
| `DOCKER_API_VERSION=1.43 .dotnet/dotnet test backend/RY.slnx -c Release --no-build -m:1` | 30 passed |
| `pnpm install --frozen-lockfile` | 13 workspace projects, lock current |
| `pnpm typecheck`, `pnpm lint`, `pnpm test`, `pnpm build` | All passed, four independent bundles with local font licenses |
| `./scripts/setup.sh`, `docker compose config -q` | Passed; local secret generated once |
| `./scripts/api.sh migrate` twice, `./scripts/migrate.sh`, `docker compose run --rm --no-deps migrate` | One history row per module, no duplicate migrations |
| `./scripts/stop.sh`, `docker compose up -d --wait postgres` | Same cluster identifier and both histories preserved |
| `BUILDKIT_PROGRESS=quiet ./scripts/dev.sh` | Passed on repeat startup with all browser URLs responding |
| `docker compose restart api` | Healthy again; open Backoffice received readiness 200 after restart |
| `PLAYWRIGHT_CHANNEL=chrome pnpm e2e --max-failures=2` | Native apps passed; full script also passed against Compose |
| `.dotnet/dotnet package list --project backend/RY.slnx --vulnerable --include-transitive --no-restore` | No known vulnerable packages reported |
| `pnpm audit --prod --registry=https://registry.npmjs.org` | No known vulnerabilities after dependency updates; production dependencies only |

## 8. Automated Test Results

| Test Suite | Passed | Failed | Skipped | Status |
|---|---:|---:|---:|---|
| Backend Unit | 20 | 0 | 0 | PASS |
| Architecture | 4 | 0 | 0 | PASS |
| Integration (migration) | 1 | 0 | 0 | PASS |
| API (same integration assembly) | 5 | 0 | 0 | PASS |
| Frontend Unit | 16 | 0 | 0 | PASS |
| End-to-End | 26 | 0 | 0 | PASS |
| Total | 72 | 0 | 0 | PASS |

The API and migration rows partition the six Testcontainers cases, not additional executions. Backend TRX files reside in `backend/tests/*/TestResults/`.

## 9. Visual Validation

Playwright captured 20 full-page PNGs at `artifacts/screenshots/{customer,merchant,gateway,backoffice}-{360,390,768,1024,1440}.png`. Heights were 844 on phones, 960 otherwise. All tested pages used fa-IR RTL without horizontal overflow or unexpected console/page errors. Inspected customer bottom navigation, mobile merchant cards, focused invalid checkout and desktop Backoffice with live status. Chrome also opened `/modules` and `/design-system`. Tests exercise retry after malformed data and reject external checkout returns. These checks do not certify every assistive technology or browser.

## 10. Manual Testing Guide

1. Run `./scripts/setup.sh` then `./scripts/dev.sh` with Docker running.
2. Visit port 5173. Switch between credit, stores, installments and profile. Check the information page.
3. Visit 5174. Collapse the sidebar and open Orders; no fabricated sales should appear.
4. Visit 5175 at `/checkout/invalid`. Confirm no credentials are requested.
5. Visit 5176. Navigate to customers and back to the dashboard.
6. Open `/health` on 5176. Compare version and environment with the API info URL.
7. Open Swagger and execute the live and ready GET operations.
8. Run `docker compose exec postgres psql -U ry_dev -d ry -c 'TABLE customers.migration_history; TABLE identity.migration_history'` and recheck after `./scripts/migrate.sh`.
9. Inspect `/design-system` and `/modules` on 5176 in development.
10. Run `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` on this machine, or use installed Playwright Chromium and omit the prefix.
11. Run `./scripts/stop.sh` when finished. Do not remove the volume.

## 11. Known Limitations

- Intentional: no accounts, access policies, underwriting, balances, ledger, checkout execution, settlement or external integration. The customer manifest does not imply offline transaction support.
- Environmental: Playwright CDN returned HTTP 403 by location. Installed Chrome worked. Slow registry downloads, an initial migration timeout and a transient parallel Testcontainers timeout resolved on retry. The test script detects Docker API version and serializes backend test projects. Startup retries transient empty Vite replies. Local password-based Compose connections skip unused Kerberos negotiation.
- Tradeoffs: hand-maintained Zod response schemas rather than generated types; source-owned shadcn-style controls using Radix primitives; no external telemetry collector. The module generator uses the current Identity foundation as template; decouple it before Identity acquires business behavior. No database grants isolate the shared local role. Architecture checks do not inspect arbitrary SQL strings.
- NOT RUN: hosted Actions, optional Redis profile, generation of a third module, non-Chromium browsers, native Windows/PowerShell and formal accessibility testing. No outstanding failure in the mandatory local suites. No production deployment attempted.

## 12. Acceptance Criteria Checklist

Each status applies to every item in its row. Scope is the local phase 001 foundation.

| Area | Criteria | Status |
|---|---|---|
| Architecture | Working modular backend; enforced dependency direction; eighteen contexts documented; two isolated implementations | PASS |
| Architecture | Reusable generator convention; direct cross-module persistence prohibited by design and type boundaries; architecture tests pass; no assembly cycles | PASS |
| Backend | Build; startup; PostgreSQL connectivity; migrations; safe reapplication | PASS |
| Backend | Liveness; readiness; system info; development registry; Swagger | PASS |
| Backend | Global error handling; structured request logs; standardized errors | PASS |
| Finance | Exact values; IRR storage convention; Toman conversion; overflow checks; JS precision; primitive tests | PASS |
| Frontend | Independent Customer, Merchant, Gateway and Backoffice runtimes; four production builds | PASS |
| Frontend | Persian RTL; shared design system; localization; shared API client; working navigation; live connectivity | PASS |
| Frontend | No default landing pages, fabricated financial information or unexpected errors in tested routes | PASS |
| Infrastructure | Local configuration documented; valid Compose; startup; persistent shutdown; ports documented; no production secrets committed; CI defined | PASS |
| Testing | Backend unit, architecture, PostgreSQL integration, frontend unit, type checks, lint, E2E and recorded results | PASS |
| Documentation | README; AGENTS; architecture; catalog; ADRs; financial rules; local instructions; design system; engineering report | PASS |

## 13. Readiness for RY-BNPL-002

Ready for owner review. No known local build or test blocker. Before adding identity behavior, stabilize the generator template and agree session, CSRF, account recovery and access-control policies. Run CI when a remote is available. Task 002 has not started and requires explicit authorization.
