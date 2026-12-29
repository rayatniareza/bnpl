# Identity

Identity owns credentials, verified login numbers, administrative roles, OTP challenges, login throttling and sessions. `IdentityModule.Register(services, postgres)` composes ASP.NET Core Identity with EF Core in schema `identity`; `MapEndpoints(app)` maps the HTTP surface. Apply reviewed migrations through the host before provisioning. Normal startup does not migrate or create accounts. Migration history is `identity.migration_history`.

## Local operation

Use only synthetic data. The host maps private APIs only in Development with `DevelopmentAuth:Enabled=true`. The commands independently check both conditions. Use the same PostgreSQL database and protected Data Protection key ring as the API.

1. Run `./scripts/migrate.sh` for the local stack.
2. Run `./scripts/create-dev-admin.sh USERNAME` and supply a unique generated temporary password on standard input, never as an argument. This provisions six system roles and a SuperAdmin in one transaction. Repeating the command for that SuperAdmin returns the existing ID without resetting credentials or changing access. An unrelated username collision fails. There is no public administrative registration or default password.
3. Use the backoffice to sign in and replace the temporary password. Other privileged operations remain blocked until this succeeds.
4. With `Sms:Provider=Mock`, request an OTP in the customer app and run `./scripts/dev-otp.sh CHALLENGE_UUID` locally to retrieve the live challenge's code. Do not retain terminal output in test artifacts. There is no HTTP inbox or universal code. In `SmsIr` mode the local OTP inbox is disabled; provider failures never fall back to it.

## Customer registration

`POST /api/v1/auth/customer/otp/request` accepts `{mobile}`. ASCII, Persian and Arabic-Indic digits, spaces and hyphens are handled; domestic `09` and international `+98`, `0098`, `98` forms normalize to `+989` plus nine digits. A successful response contains `challengeId`, `expiresAt` (UTC), `resendAfterSeconds`, `codeLength` and `mockDelivery`, never a code or account-existence flag. `POST .../otp/resend` takes `{challengeId}` and issues a new challenge when eligible. `POST .../otp/verify` takes `{challengeId,code}` with the code as a string to preserve leading zeroes.

Challenges use cryptographically random digits, a unique protected HMAC key and a fixed-time comparison bound to the challenge ID and mobile. The development delivery copy is encrypted separately for the challenge. Closing a challenge clears its delivery copy. An expired challenge cannot be retrieved or verified. The API returns `otp.invalid` for invalid, replayed or suspended sign-ins, `otp.expired` at expiry, and 429 `otp.rate_limited` with `Retry-After` for cooldown, quota or attempt exhaustion. A new request always observes the mobile and address quotas, including after successful verification.

Issuance locks the global budget, source and canonical mobile in a short read-committed PostgreSQL transaction. In `SmsIr` mode, this closes the old challenge and commits an initially closed reservation before calling the provider. A second transaction opens the still-current, unexpired challenge only after submission is accepted. A failed or uncertain send stays closed and counts against cooldown and quotas; it is not retried. Provider references in operational logs indicate submission, not delivery. Expiry is measured from reservation, so provider and carrier latency consume part of the validity window.

The host opens a read-committed ambient transaction for verification, which locks by mobile. The unique open-challenge index and unique phone index provide database backstops. On first verification, `ICustomerProvisioner.EnsureAsync` creates the distinct customer profile through the Customers implementation. Consumption, registration, session creation and audit writes commit together. Returning identities reuse their profile. Invalid attempts can commit with expected 4xx responses. Unexpected exceptions roll back the transaction. Do not parallelize enlisted contexts or automatically replay mutations.

## Authentication and sessions

`POST /api/v1/auth/admin/login` accepts `{username,password}`. A username may be an email-shaped login. Unknown, suspended, locked and incorrect logins all return `401 auth.invalid_credentials`. `POST .../change-password` accepts `{currentPassword,newPassword}` and returns a fresh session after invalidating all prior ones. Passwords are checked and hashed by ASP.NET Core Identity. Changing a password to itself fails.

For both `/api/v1/auth/customer` and `/api/v1/auth/admin`, `GET /status` returns `{authenticated}`; `GET /me` returns the identity ID, username or mobile, roles, permissions, session ID, absolute expiry and `mustChangePassword`. `GET /sessions` lists active sessions with masked IP, coarse device class and a current-session marker. `DELETE /sessions/{id}`, `POST /logout` and `POST /logout-all` revoke owned sessions and return 204. No raw bearer credential is stored in the database. See [authorization](../architecture/authorization.md) for request headers and administrative endpoints.

## Settings

| Configuration under `Identity:` | Defaults |
| --- | --- |
| `Otp:Length`, `ExpirySeconds`, `CooldownSeconds`, `MaxAttempts` | 6 digits, 120 seconds, 60 seconds, 5 attempts |
| `Otp:WindowMinutes`, `MaxRequests`, `MaxPerIp` | 15 minutes, 5 per mobile, 60 per source |
| `Otp:MaxPerHour`, `MaxGlobalPerHour` | 5 per mobile and 100 total, per rolling hour |
| `Sessions:CustomerIdleMinutes`, `CustomerAbsoluteMinutes` | 60, 1440 |
| `Sessions:AdminIdleMinutes`, `AdminAbsoluteMinutes` | 15, 480 |
| `Password` | Identity options, minimum 12 characters with uppercase, lowercase, digit, symbol and 5 distinct characters; API maximum 256 |
| `Lockout:MaxFailedAccessAttempts`, `Lockout:DefaultLockoutTimeSpan` | 5, `00:15:00` |
| `Login:MaxFailuresPerIp` | 50 failures in 15 minutes |

The source quota uses a digest of the connection address after explicitly trusted proxy processing. Keep the key ring separate from the database, restrict development CLI access, and use synthetic business records only. See the [README](../../README.md) for the real-SMS demo gate and sender-line requirements. These endpoints are not a production onboarding service; production still requires key protection, recovery procedures, and retention/cleanup for historical challenges, login failures and sessions.
