# RY BNPL

Phase 002 adds development-only customer sign-in and manual KYC. See the [OTP guide](docs/development/development-otp.md), [administrator provisioning](docs/development/admin-provisioning.md) and [Phase 002 report](docs/reports/RY-BNPL-002-report.md). Use synthetic data only.

Single-brand Iranian consumer and corporate BNPL platform. Phase 001 established four Persian RTL applications, operational APIs, module-owned persistence and exact Rial primitives. Credit decisions, checkout processing and financial transactions remain out of scope.

## Start locally

On macOS or Linux with Docker Engine, Compose v2, Bash, OpenSSL and curl:

```sh
./scripts/setup.sh
./scripts/dev.sh
```

Setup generates an ignored local `.env` once. Development startup builds the images, starts PostgreSQL, runs the development-only migrations and waits for HTTP responses. The equivalent after setup is `docker compose up --build -d`. Rebuild after source changes or use [native development](docs/development/local-development.md) for hot reload.

| Surface | Local address |
|---|---|
| Customer | http://localhost:5173 |
| Merchant | http://localhost:5174 |
| Payment gateway | http://localhost:5175/checkout/invalid |
| Backoffice | http://localhost:5176 |
| Health and components | http://localhost:5176/health and http://localhost:5176/design-system |
| API | http://localhost:8080/api/v1/system/info |
| Swagger | http://localhost:8080/swagger |
| PostgreSQL | localhost:5432, database `ry` |

`./scripts/migrate.sh` applies only pending migrations. Check `curl -f http://localhost:8080/health/ready`. For failures inspect `docker compose ps -a` and `docker compose logs migrate api`; keep the original database password across restarts. Change busy host ports in `.env`, not container ports. Use localhost rather than substituting IPs in browser URLs because origins must match. Redis is optional (`COMPOSE_PROFILES=redis`, localhost:6379).

## Verify and stop

With the stack running, install .NET SDK per `global.json`, Node 24 and pnpm 10.28.2, then:

```sh
pnpm install --frozen-lockfile
pnpm exec playwright install chromium
./scripts/test.sh
./scripts/stop.sh
```

If the browser download is unavailable, use installed Google Chrome with `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh`. Stop preserves the database volume. Never use volume removal as routine recovery.

See the [architecture](docs/architecture/overview.md), [module catalog](docs/architecture/module-catalog.md), [financial rules](docs/architecture/financial-foundations.md), [testing guide](docs/testing/testing-strategy.md), [roadmap](docs/tasks/roadmap.md) and [validation report](docs/reports/RY-BNPL-001-report.md). Compose is local only. Do not expose development diagnostics to the internet.
