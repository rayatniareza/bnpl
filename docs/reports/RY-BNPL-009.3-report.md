# RY-BNPL-009.3 implementation and verification

## Delivery status

The Customer App, Backoffice, Merchant Portal and Gateway now use the shared Khane Etebar palette, provisional light/reversed wordmarks and locally bundled Vazirmatn. The public name is خانه اعتبار; internal identifiers remain RY BNPL. The supplied WOFF2 and OFL are in `frontend/packages/design-tokens`; the provisional SVGs are in `frontend/packages/shell`. The final Concept 03 symbol and approved icons were not supplied. Existing manifest icon artwork was not promoted as a new approved asset.

Customer Home replaces the full KYC stepper with a compact banner linking to Profile and hides it after approval. The approved Home loads offers, applications and facility balances from existing customer endpoints. It links each credit card directly to its record and keeps restricted facilities distinguishable. Profile keeps the KYC stepper and About. Backoffice retains collapsible groups and its compact rail but no longer exposes placeholder reports, settings or notifications. Merchant promotes real order creation and gates that entry point on the existing role and merchant state. Gateway places the order summary, eligible credit, payment schedule and consent in reading order and highlights payment due today.

No backend contracts, migrations, ledger logic or payment handlers changed. The customer application still submits the fixed server-computed quote with explicit consent. Existing automatic KYC upload remains separate from final KYC submission, and follow-up confirmation displays the reference from the API.

## Acceptance checklist

PASS below is limited to the evidence named in each row; it does not imply overall authenticated acceptance. Chrome captures use the built apps with synthetic API responses, not live persisted data.

| ID | Status | Evidence |
| --- | --- | --- |
| UX-01 | PASS | Shared wordmark, four HTML titles, Customer manifest display name. |
| UX-02 | PASS | All four apps consume the shared token package; Chrome captures below. |
| UX-03 | PASS | All four builds reference the bundled Vazirmatn WOFF2 through the shared theme. |
| UX-04 | PASS | Brick is primary; green is reserved for success. |
| UX-05 | PASS | Flat surface and control tokens, captured in Chrome. |
| UX-06 | PASS | Compact Home KYC banner Chrome case. |
| UX-07 | PASS | Banner navigation to Profile checked in mobile Chrome. |
| UX-08 | PASS | Approved Home Chrome case asserts no KYC banner. |
| UX-09 | PASS | Authenticated Chrome uploaded both synthetic images on selection, reloaded stored previews, and submitted KYC separately. |
| UX-10 | PASS | Authenticated Chrome matched the persisted reference on Customer and Backoffice, resolved it as an authorized operator, and reloaded the resolved Customer state. |
| UX-11 | PASS | The server-issued tracking reference displayed in Customer and persisted across reload in the authenticated onboarding test. |
| UX-12 | PASS | Chrome keyboard checks for the embedded password toggle. |
| UX-13 | PASS | Authenticated Phase 005 verified the displayed server maximum, no amount textbox, and explicit consent before submission. |
| UX-14 | PASS | Authenticated Phase 005 verified fixed-quote draft creation and submission. The integration result file records passes for tampered and stale quote revalidation (`Fixed_quote_is_read_only_scoped_and_rechecked_before_writes`) and both policy-expiry boundary cases. |
| UX-15 | PASS | Approved Home Chrome case uses eligible offer responses with maximums. |
| UX-16 | PASS | Authenticated Chrome verified pending and corporate Home cards, including the organization name and server spendable balance. |
| UX-17 | PASS | Authenticated Chrome verified a frozen facility with zero spendable balance; component coverage checked non-active cards and their detail link. |
| UX-18 | PASS | Mobile Chrome navigates from Home card to the selected product; facility cards link to facility details. |
| UX-19 | PASS | Zero-obligation Chrome case verifies debt widget suppression. |
| UX-20 | PASS | Empty-purchase Chrome case verifies section suppression. |
| UX-21 | PASS | Chrome captures show labeled Purchases and Notifications quick services. |
| UX-22 | PASS | Chrome checks quick links are distinct from the dock. |
| UX-23 | PASS | Authenticated Chrome compared the Home preview with the live directory response and found the newly activated synthetic merchant in the directory. |
| UX-24 | PASS | Profile-to-About Chrome case. |
| UX-25 | PASS | Chrome drawer and desktop sidebar disclosure checks. |
| UX-26 | PASS | Navigation filters by permission; Chrome exercises absent unauthorized groups and links. |
| UX-27 | PASS | Merchant dashboard captures show common brand and existing order entry point. |
| UX-28 | PASS | Authenticated Chrome captured the live schedule and payment confirmation after explicit consent. |
| UX-29 | PASS | Production UI binds to existing API responses; fixture values are confined to tests. |
| UX-30 | PARTIAL | The authenticated cross-app purchase, settlement, repayment and reconciliation journey passed. The mandatory full regression has not passed. |
| UX-31 | PASS | Placeholder-only Backoffice destinations removed; Merchant fallback placeholder routes removed. |
| UX-32 | BLOCKED | RTL and overflow checked in fixtures at 320, 390, 768 and 1440 px; full live width matrix not verified. |
| UX-33 | BLOCKED | Final approved Concept 03 symbol and application icon exports not supplied. |

## Browser and regression evidence

- 60 Chrome fixture checks passed. Representative captures: [Customer Home](../../artifacts/screenshots/RY-BNPL-009.3/fixtures/customer-home-kyc-approved-390px.png), [Backoffice expanded sidebar](../../artifacts/screenshots/RY-BNPL-009.3/fixtures/backoffice-navigation-expanded-1440px.png), [Merchant dashboard](../../artifacts/screenshots/RY-BNPL-009.3/fixtures/merchant-representative-dashboard-390px.png), [Gateway checkout](../../artifacts/screenshots/RY-BNPL-009.3/fixtures/gateway-valid-checkout-390px.png). These are actual browser screenshots, not brand-kit mockups or authenticated acceptance evidence.
- All four production frontend builds passed. Type checking and lint passed again in the completion pass. Nine focused shared UI and shell tests passed. After waiting for Home queries to settle before the exact same financial-summary checks, the 10 focused Customer tests passed without timeout increases or weaker assertions.
- The mandatory `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` run passed restore, generator validation, the Release build, all 7 architecture tests, and all 154 unit tests. Integration finished with 91 passed and 21 failed: the disposable PostgreSQL connection dropped during workflow test setup, followed by server termination, timeout, and connection-refused errors. The script exited nonzero before its later frontend and browser stages. There is no full-gate pass.
- The default development database rejected its configured password and was left untouched. Migration completed with exit 0 on isolated Compose project `ry-bnpl-0093`, with dedicated PostgreSQL port 55432 and its own volume. Both `20261227083000_KycFollowUps` and `20261227085000_FixedApplicationQuote` were queried in the migrated PostgreSQL histories. The localhost API readiness endpoint returned `Healthy`, and all four standard frontend ports returned HTTP 200. No existing database or volume was deleted or reset.
- Live Chrome onboarding passed. Captures: [Customer Home before KYC](../../artifacts/screenshots/RY-BNPL-009.3/customer/home-before-kyc-390.png), [Customer follow-up](../../artifacts/screenshots/RY-BNPL-009.3/customer/kyc-follow-up-390.png), [Backoffice follow-up](../../artifacts/screenshots/RY-BNPL-009.3/backoffice/kyc-follow-up-1440.png), and [approved Customer Home](../../artifacts/screenshots/RY-BNPL-009.3/customer/approved-home-390.png). These captures used persistent synthetic records against the localhost API.
- The live purchase journey verified the [Customer merchant preview](../../artifacts/screenshots/RY-BNPL-009.3/customer/home-operational-merchants-390.png) and created an order from the [Merchant form](../../artifacts/screenshots/RY-BNPL-009.3/merchant/create-order-390.png). The six-character limit was moved from the mobile input to the OTP input, and both Gateway component tests passed. A live rerun passed OTP and reached credit selection, then stopped at a stale financing-label assertion that now checks the current payment schedule. The latest run stopped when the development OTP helper returned exit 1. Phase 005 stopped when the development admin helper timed out. Gateway live screenshots and downstream financial assertions remain unverified.
- After the stack restart, the authenticated journey passed Gateway OTP, rendered the three-installment [checkout preview](../../artifacts/screenshots/RY-BNPL-009.3/gateway/checkout-preview-390.png), and reached [payment confirmation](../../artifacts/screenshots/RY-BNPL-009.3/gateway/payment-confirmed-390.png). It also found the initial payment receipt and verified Customer purchase, notice, and receipt navigation. The run stopped when the test tried to open Orders without expanding the Backoffice Operations group. The test now expands that group if needed; downstream assertions still need a clean run.
- The first rerun after the sidebar test fix did not reach business assertions: Phase 005 timed out provisioning its development administrator, and the purchase run hit its 15-minute test deadline during Backoffice sign-in setup. The API readiness endpoint and Backoffice returned HTTP 200 on subsequent checks. A credit-only retry was started without another browser suite running.
- The isolated authenticated Phase 005 §39 A, B, E, F retry passed. It covered a fixed maximum quote, distinct personal and corporate credit, a two-operator adjustment, and freeze/reactivation. The [corporate Home card](../../artifacts/screenshots/RY-BNPL-009.3/customer/home-corporate-credit-390.png) was captured against persisted data.
- The purchase rerun verified the reservation and merchant payable drilldowns. The allocation API returned no records because `Treasury:AllocationPolicy` was disabled on the isolated stack. Compose now accepts `TREASURY_ALLOCATION_POLICY`, defaulting to `Disabled`; the isolated acceptance stack opts into `Proportional`. The browser assertion now uses the merchant net (114,000,000 IRR), matching the purchase posting contract and backend integration test, rather than the customer principal (90,000,000 IRR). A funded rerun is required to verify the remaining steps.
- The funded four-app browser journey passed in 5.5 minutes. It verified the 114,000,000 IRR allocation and its Backoffice drilldown, verified PSP deposit, maker-checker settlement, Merchant statement and notice, Customer repayments and capacity restoration, and reconciliation. The broader R01/009 gate, including additional negative, concurrency, restart and refund scenarios, still requires a clean uninterrupted run. A new run was started after the funded journey completed.
- That uninterrupted retry passed all 112 PostgreSQL integration tests, 154 unit tests and 7 architecture tests, then passed frontend type checking and lint. Vitest finished with 125 passed and 10 failed (nine five-second timeouts and a Gateway test failure following its OTP test timeout). Gateway mock state now resets before each test. A standalone rerun with `VITEST_MAX_WORKERS=1` passed all 135 tests without changing assertions or timeouts. A fresh uninterrupted run with that worker setting is pending; the prior run did not reach its build or browser stages.

## Walkthrough

Local frontend URLs: Customer `http://localhost:5173`, Merchant `http://localhost:5174`, Gateway `http://localhost:5175`, Backoffice `http://localhost:5176`. Authenticated walkthroughs require a healthy development API. Start at account Home before KYC, follow the banner to Profile, complete onboarding with synthetic evidence, and check the follow-up reference in Backoffice. Then use an approved synthetic customer to inspect credit cards, create an order from an authorized Merchant account, and confirm the Gateway shows the correct schedule before consent. Do not treat this walkthrough as completed until saved-state and downstream financial checks pass.
