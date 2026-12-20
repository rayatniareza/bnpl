# RY-BNPL-002: Engineering Report

## Delivery

The Phase 002 development workflow is implemented in the existing modular monolith and the updated Compose services are running. Customer OTP registration, profile and document submission, manual approval, suspension, permission denial and simultaneous browser authentication were exercised in Chrome. This is not a production identity verification or financial eligibility system.

## Architecture and data

Identity owns credentials, protected OTP challenges, accounts, roles and persisted revocable sessions. Customers owns the independently numbered profile, validation, KYC snapshots, decisions and private document versions. Audit owns append-only application records and permission-gated queries. A neutral module template compiled as Inventory outside the live solution. No production module was added by the generator test.

Separate HttpOnly cookies and named policies distinguish browser contexts. Exact origin checks and antiforgery protect mutations, including login/logout. Server-side session checks enforce account state and refresh authorization decisions. PostgreSQL transactions couple required audit records with domain changes. Sensitive document content remains private and is returned only through authorized, non-cacheable endpoints. Development image handling checks size, format, dimensions and decoding; it is not malware scanning.

| Schema | New migration | History rows after reapplication | Tables including history |
|---|---|---:|---:|
| Identity | `20261219204626_Authentication` | 2 | 11 |
| Customers | `20261219204627_Onboarding` | 2 | 6 |
| Audit | `20261219204622_AuditTrail` | 1 | 2 |

Original history rows were preserved; no volume reset occurred. Migrations were applied against the existing database and again through the Compose migration job. Testcontainers also exercised an empty database. Indexes cover canonical mobiles, profile ownership and customer numbers, expiry, KYC and audit queries. Foreign keys remain within their owning schemas.

## Verification

The pre-change baseline passed the original 72 tests. After implementation, locked restore, Release build, strict TypeScript, lint, all four production builds, Docker Compose validation and the isolated generator build passed. The Release build reported zero warnings and errors. The 19 PostgreSQL cases include the API integration/security pipeline; they are not counted twice.

| Suite | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Backend unit | 79 | 0 | 0 |
| Architecture | 6 | 0 | 0 |
| PostgreSQL and API integration | 19 | 0 | 0 |
| Frontend unit | 47 | 0 | 0 |
| Playwright (26 regression, 6 workflow cases) | 32 | 0 | 0 |
| **Total** | **183** | **0** | **0** |

`PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` passed. The first workflow run failed F on a local Docker OTP command timeout and J after a cold authenticated request was canceled. The final run passed both after adjusting timeouts and checking authenticated readiness after restart. J verified both sessions, customer data, document bytes and audit history. All 26 browser regressions passed against the updated stack.

## Running services

| Service | Verified local URL |
|---|---|
| Customer | http://localhost:5173/login |
| Merchant | http://localhost:5174/ |
| Gateway | http://localhost:5175/checkout/invalid |
| Backoffice | http://localhost:5176/login |
| Backend | http://localhost:8080/health/ready |
| Swagger | http://localhost:8080/swagger/index.html |

All six URLs returned HTTP 200 on the development Mac. OpenAPI returned 64 paths. PostgreSQL is loopback-only on port 5432. Optional Redis is disabled.

## Owner walkthrough

1. Run `./scripts/dev.sh` if the development stack is not running. Open Customer and request a code using a synthetic Iranian mobile number.
2. Read the challenge identifier on the login screen and run `./scripts/dev-otp.sh` locally. Enter the returned code. No SMS is sent.
3. Open profile editing and save synthetic names, a checksum-valid test identifier (for example `0012345679`) and a Jalali date such as `1370/01/01`.
4. Run `PLAYWRIGHT_CHANNEL=chrome node scripts/synthetic-documents.mjs`. Upload `artifacts/synthetic/front.png` and `artifacts/synthetic/back.png` and submit KYC.
5. Run `./scripts/create-dev-admin.sh ry.owner` locally. Set a unique temporary password at the hidden prompt. Sign in to Backoffice and change it before entering management pages.
6. Open Customers and find the profile by customer number. In the KYC queue, start review, inspect and approve both documents, then confirm development approval. Refresh the Customer KYC page to see the result.
7. Test suspension from customer detail with a synthetic reason. Check that the existing customer session loses access, then reactivate. Inspect the read-only audit history.

## Visual evidence

Screenshots are in `artifacts/screenshots/RY-BNPL-002/`. Representative files: `customer-login-390.png`, `customer-otp-390.png`, `customer-personal-information-390.png`, `customer-documents-390.png`, `customer-approved-390.png`, `backoffice-login-390.png`, `backoffice-customers-1440.png`, `backoffice-review-1440.png`, `backoffice-document-1440.png`, `backoffice-role-matrix-1440.png`, and `backoffice-audit-1440.png`. Browser checks use 360, 390, 768, 1024 and 1440 widths; OTP and password inputs are masked. No real identity documents were used. This is not a formal accessibility or cross-browser audit.

## Production and Phase 003

Do not deploy the dev OTP, password-only admin or development KYC workflow. Production requires approved SMS and identity verification providers, administrative MFA and provisioning/recovery policies, protected keys and backups, restricted database/operator access, malware scanning, retention/legal decisions, operational monitoring and an independent security review. Development approval is neither government verification nor credit eligibility. No blocker remains in the local test gate for Phase 003. Phase 003 has not started and requires owner approval; reuse the explicit module ports and authorization model for merchant and organization work.
