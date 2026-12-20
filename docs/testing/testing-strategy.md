# Verification

For standalone Testcontainers runs on Docker 24 set `export DOCKER_API_VERSION=1.43`. The suite script detects the server API automatically.

Start the stack with diagnostics enabled and the default local origins. Install Node 24, pnpm 10.28.2, the pinned SDK and `pnpm install --frozen-lockfile`. Run `pnpm exec playwright install chromium` or set `PLAYWRIGHT_CHANNEL=chrome` for an installed Chrome. `./scripts/test.sh` runs all suites, failing at the first failed command. CI uses the same script and uploads TRX and browser artifacts even on failure.

| Check | Standalone command | Evidence |
|---|---|---|
| Kernel and host units | `dotnet test backend/tests/RY.UnitTests` | Exact signed amounts, error and configuration behavior |
| Boundaries | `dotnet test backend/tests/RY.ArchitectureTests` | Compiled types, namespace rules and assembly graph |
| Relational and API | `dotnet test backend/tests/RY.IntegrationTests` | Docker Testcontainers PostgreSQL, repeated migrations, real host pipeline, CORS and unhealthy dependency |
| Workspace | `pnpm typecheck`, `pnpm lint`, `pnpm test`, `pnpm build` | Strict types, Vitest/Testing Library, independent bundles |
| Browser | `pnpm e2e` | Playwright live API, invalid checkout, retry, RTL, layouts and navigation |

Review `artifacts/screenshots/{app}-{width}.png` and `artifacts/screenshots/RY-BNPL-002/`. Traces, videos and automatic failure screenshots are disabled to avoid retaining authentication traffic. Check keyboard focus, mixed-direction text and content at zoom manually; smoke tests are not a WCAG certification. Never point tests at a production database.
