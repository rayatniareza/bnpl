# RY-BNPL-002 browser scenarios

Run only against an isolated, migrated **Development** Compose stack containing synthetic data. The suite creates customer and staff accounts, changes passwords, stores synthetic documents and writes audit records. It leaves them in the development database. Scenario J runs `docker compose restart api`; do not share the stack with other tests or override the single-worker setting.

## Running

1. Follow [local development](../development/local-development.md) to install dependencies and start the API, PostgreSQL and four apps. Enable the development authentication provider (`DevelopmentAuth:Enabled=true`). Use the configured localhost ports and matching allowed origins. Docker Compose must be available to the test process.
2. From the repository root, run `PLAYWRIGHT_CHANNEL=chrome pnpm e2e --list` to inspect discovery. This does not start a browser. For bundled Chromium, run `pnpm exec playwright install chromium` and omit `PLAYWRIGHT_CHANNEL`.
3. Run `PLAYWRIGHT_CHANNEL=chrome pnpm e2e` for both specs, or add `identity.spec.ts` to run only the new scenarios. A through E share a customer in one test with named steps. F through J create their own customers; for example, use `pnpm e2e identity.spec.ts -g 'F:'` to rerun correction alone. B and G respect the OTP cooldown advertised by the API. Repeated runs can exhaust development IP limits; wait for the configured window rather than bypassing limits.

The tests request real challenges from the Customer App. `scripts/dev-otp.sh` reads the development code for the challenge; the browser enters it once. `scripts/create-dev-admin.sh` receives a generated temporary password on stdin. The first login rotates it. Only the generated credential is reused in the worker, not a stored browser session. The support user is created through Backoffice. No external SMS, identity service or real document is required.

## Expected Results

| Scenario | Browser actions and checks |
| --- | --- |
| A. Registration | Enter a new synthetic mobile, request and verify its OTP. Check authenticated identity, customer number, pending onboarding and profile next action. Inspect profile and active sessions. |
| B. Returning customer | Log out, verify protected access is lost, sign in with the same mobile. Compare customer ID and number. Authorized Backoffice mobile search must return exactly one record. |
| C. Profile | Enter synthetic names, a checksum-valid national identifier with a leading zero and Jalali `1370/01/01`. Save and reload. Check names and Gregorian `1991-03-21` persisted. |
| D. Documents | Start KYC, upload distinct generated front and back PNGs, check decoded previews before and after reload, confirm submission and verify two persisted documents. |
| E. Review | In Backoffice find the customer and the matching queue entry. Assign the application, view and approve both images, approve the application and refresh the customer view. Expect approved **development manual review**, not external verification or credit eligibility. |
| F. Correction | Request a front-image replacement and a customer-visible correction. Check the message, upload a different image, resubmit and verify the higher application version, previous document ID, review status and decision history. |
| G. Suspension | Suspend with a reason. Check that the existing session and profile return 401. Reactivation must not revive the old session; a fresh OTP must restore the same account. |
| H. Permissions | Create a CustomerSupport user and complete forced password change. Read a customer and KYC snapshot, check that decision actions are absent, send a direct approval with the support session, valid origin and CSRF token. Require 403 and unchanged submission. |
| I. Isolation | Open both apps in one browser context. Confirm customer logout preserves the admin session. Authenticate another customer, log out of Backoffice and confirm only the customer remains authenticated. |
| J. Restart | Submit a fresh application, record audit IDs and image bytes, restart only the API and wait for readiness. Reload with the existing cookies, compare profile, application and bytes, verify previews and confirm the same audit IDs remain visible through the API. |

The 26 smoke cases retain the four-app layout matrix, responsive navigation, checkout return URL protection, live health metadata and malformed-response retry. Customer and Backoffice use authenticated routes. The implemented customer list replaces its old placeholder assertion; health indicators are checked on `/health`.

## Screenshot Review

Successful captures go to `artifacts/screenshots/RY-BNPL-002/{screen}-{width}.png`. The smoke matrix retains `artifacts/screenshots/{app}-{width}.png`. Widths are 360, 390, 768, 1024 and 1440 CSS pixels. The viewport is 844 pixels high for the two narrowest sizes and 960 otherwise. Captures are full-page, after web fonts load, with animations disabled.

| Prefix | Screens |
| --- | --- |
| `customer-` | `login`, `otp`, `dashboard`, `personal-information`, `onboarding`, `documents`, `pending`, `approved`, `profile`, `sessions` |
| `backoffice-` | `login`, `dashboard`, `customers`, `customer-detail`, `kyc`, `review`, `document`, `users`, `role-matrix`, `audit` |

Expect 100 scenario images and 20 smoke images for a complete run. The suite checks `fa-IR`, RTL, horizontal overflow, unexpected console errors and uncaught exceptions. Inspect mixed-direction identifiers, clipping, focus, document previews and mobile navigation manually. Captures are review evidence, not pixel baselines or proof that a run passed. Check the current run's results and timestamps before publishing.

Login and OTP screens are captured before credential entry. Password and OTP inputs are masked. Automatic failure screenshots, video, traces and retained per-test outputs are disabled. Do not enable tracing, debug logging, HAR recording or storage-state exports, or upload unreviewed output. Never use real data, credentials or identity images.
