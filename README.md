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

## SMS.ir OTP in an authorized HTTPS demo

`Sms:Provider` defaults to `Mock`. Keep both checked-in Compose manifests and any synthetic LAN HTTP profile on Mock. Despite its name, `compose.prod.yaml` does not package the isolated HTTPS demo: it uses a shared browser origin and references an nginx config absent from this checkout. The checkout has [`demo-api.Dockerfile`](infrastructure/docker/demo-api.Dockerfile), [`demo-web.Dockerfile`](infrastructure/docker/demo-web.Dockerfile), and its [internal HTTPS-demo nginx config](infrastructure/nginx/demo-web.conf), but no release manifest or external TLS edge config. The `demo-http-web.Dockerfile` is not suitable for real SMS. Do not expose the HTTP stacks or convert a shared-origin profile into a real-SMS deployment.

For an existing, separately approved HTTPS demo, layer [`compose.demo-smsir.yaml`](compose.demo-smsir.yaml) after the release's Compose file. It adds only runtime environment settings to the existing `api` service. Keep the release's four HTTPS origins, private networks, data and key volumes, and apply the pending Identity migration through its existing migration step before starting the rebuilt API. Keep the API key in the server's private environment source; do not print the rendered Compose config with real values or pass them to Vite, source control, or image build arguments. The real-mode settings are:

| Container setting | Value |
|---|---|
| `Sms__Provider` | `SmsIr` (explicit opt-in) |
| `Sms__SmsIr__ApiKey` / `Sms__SmsIr__LineNumber` | Private SMS.ir API key / positive numeric dedicated sender line |
| `DevelopmentAuth__Enabled` / `Diagnostics__Enabled` | `true` in `Development` to keep existing workflows enabled / `false` |
| `DevelopmentAuth__SyntheticHttpEnabled` | Unset or `false` |
| `Browser__CustomerOrigin`, `Browser__MerchantOrigin`, `Browser__GatewayOrigin`, `Browser__AdminOrigin` | Four distinct, exact HTTPS origins; no paths or trailing slash |
| `Cors__Origins` | Release's comma-separated HTTPS allowlist for browser API access |
| `ForwardedHeaders__KnownProxies` | Comma-separated exact, stable IPs of the immediate API proxy as seen by Kestrel, not an entire subnet |

The public edge must terminate HTTPS with a client-trusted certificate, route by the approved hostnames, and **overwrite** incoming `X-Forwarded-For` with the verified client IP (one address, no port) and set the trusted scheme to `https`. Do not proxy browser HTTP to this upstream. Strip incoming `X-RY-App` and `X-RY-Gateway-Host` and set them from trusted routing configuration. The internal `demo-web` proxy forwards that single client IP and sets `X-Forwarded-Proto: https`; restrict its inbound access to the trusted TLS edge. Keep the API, internal proxy, and PostgreSQL off public ports. Preserve the Backoffice access allowlist and do not set `ASPNETCORE_FORWARDEDHEADERS_ENABLED`. The API refuses real-mode requests without both trusted forwarded HTTPS and a client IP; internal health probes are not browser entry points. See the [LAN security report](docs/reports/RY-Demo-LAN-security-report.md) for existing isolation and deployment constraints.

`Identity:Otp` defaults are `Length=6`, `ExpirySeconds=120`, `CooldownSeconds=60`, `MaxAttempts=5`, `WindowMinutes=15`, `MaxRequests=5` per mobile per window, `MaxPerIp=60` per window, `MaxPerHour=5` per mobile, and `MaxGlobalPerHour=100`. Override with `Identity__Otp__<Name>` in the HTTPS backend. SMS.ir expiry must be in whole minutes (60–600 seconds), and its resend cooldown must be at least 10 seconds. Other integrations and workflows remain simulated; this is not production approval.

### Handset verification (not part of automated checks)

Obtain explicit authorization for the provider account, line, recipient handset, and billable sends before enabling live delivery. Check the [official SMS.ir API specification](https://api.sms.ir/swagger/v1/swagger.json), confirm that outbound HTTPS to `api.sms.ir:443` works from the API host, confirm any source-IP restrictions, and check account balance and line authorization. Dedicated non-service lines may be unable to reach advertising-blocked recipients; confirm service-line eligibility with SMS.ir rather than attempting to bypass restrictions. Budget roughly **two concatenated Unicode segments per OTP** for the current Persian text; confirm actual billing with the provider.

Using only the approved handset and HTTPS customer origin, request one OTP, verify that it reaches the handset and signs in once, and confirm the same challenge cannot be replayed. A provider acceptance receipt alone is not delivery proof. Check the accepted/restricted status and balance in the provider portal without sharing the mobile number, code, or key. Remove the overlay to restore Mock in a private environment, or shut down the public demo when verification ends; do not expose Mock to the internet. Do not run this check against arbitrary phones or introduce real customer/KYC data.

If startup fails, check the exact provider name, nonblank key, numeric sender line, whole-minute expiry, and that the four HTTPS origins are distinct. `HTTPS_REQUIRED` means the API did not receive trusted HTTPS and a single verified client IP. For a generic SMS error, check the sanitized API submission category and SMS.ir status: key or source-IP rejection (10–12), sender-line rejection (101 or 123), insufficient balance (102), or provider throttling (20). After timeout or uncertain submission, check the provider panel instead of immediately retrying; the handset may still receive a message from that attempt.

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
