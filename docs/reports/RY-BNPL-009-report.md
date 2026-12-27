# RY-BNPL-009 refinement report

This checkpoint covers the KYC, credit, navigation and visual system refinement. The broader Task 009 remains open; see its [progress log](../tasks/RY-BNPL-009-progress.md).

## Implemented

| Area | Change |
| --- | --- |
| Customer Home | Before approval, the server-reported KYC state determines the next action. Approved Home prioritizes eligible product cards; recent purchases, installments, alerts and active merchants appear when their reads return data. Quick Services links to purchases and notifications; About the App is in Profile. |
| Credit facilities | Cards stack on phones and form a two-column grid at wider widths. Type and status are textual, available credit is prominent, and each card keeps its own breakdown and details. |
| Application | Open an eligible plan directly, review the read-only maximum, save a draft and explicitly accept terms to submit. The Customer App requests server-side revalidation of the exact quote. Persisted drafts and returned applications retain separate review rules. No allocation or financial posting occurs merely by viewing an offer. |
| KYC documents and follow-up | Valid selections upload immediately with progress, explicit retry, replacement and a private saved preview. KYC submission remains explicit. Submitted or under-review applications support a persistent follow-up reference. A database constraint prevents two unresolved requests for the same case; review staff can resolve a request independently of the KYC decision. |
| Backoffice | Right-side desktop navigation persists compact or expanded mode without affecting the mobile drawer. Expanded desktop navigation and the mobile drawer offer independent disclosures for permission-filtered groups, with the active group opening on navigation. The compact rail keeps every permitted route directly accessible. |
| Staff and Merchant access | The shared password field places an accessible visibility button inside the RTL field. Toggling keeps the existing value and focus and does not submit credentials. |
| Shared design | Ink `#19233B`, indigo `#374BC3` and mint accent `#B9EFDC`; coordinated canvas, status, focus and facility tokens. Existing RY mark, Vazirmatn and app-specific shells are retained. |

## Current Chrome evidence

At 320, 390, 768 and 1440 px, Chrome exercised production builds with isolated synthetic API responses. The [refinement captures](../../artifacts/screenshots/RY-BNPL-009/refinements/) include both Home states, empty Home, credit cards and application consent, Quick Services, upload progress/retry/saved preview, KYC follow-up, Profile, expanded and collapsed Backoffice navigation, and masked and revealed password fields. Backoffice uses the drawer at the three narrower widths. The older captures below are retained for comparison.

Example captures: [320 px Home](../../artifacts/screenshots/RY-BNPL-009/refinements/customer-home-no-obligations-320px.png), [390 px document preview](../../artifacts/screenshots/RY-BNPL-009/refinements/customer-document-upload-saved-390px.png), [768 px tracking status](../../artifacts/screenshots/RY-BNPL-009/refinements/customer-kyc-follow-up-768px.png), and [1440 px compact rail](../../artifacts/screenshots/RY-BNPL-009/refinements/backoffice-navigation-collapsed-1440px.png).

All 60 Chrome cases passed and produced 76 PNGs. The suite checks RTL and no horizontal document overflow at capture. Browser fixtures exercise customer upload and follow-up interactions but do not validate live persistence or actually submit a credit application. Disposable PostgreSQL tests cover persistence, migrations, permissions and quote rules separately.

## Current Engineering Checks

| Check | Result |
| --- | --- |
| Frontend unit tests | 132 passed |
| Strict TypeScript and scoped ESLint | Passed |
| Production frontend builds | All four passed; bundle-size warnings remain for Customer, Merchant and Backoffice |
| Backend unit and architecture tests | 154 unit tests and 7 architecture checks passed |
| Disposable PostgreSQL integration | All 112 passed, including concurrent follow-ups, migration preservation and fixed-quote revalidation across policy expiry |

The Customers and Credit migrations were verified in disposable PostgreSQL, not applied to the running stack. Existing eligible drafts can retain their saved amount; newly created fixed-amount drafts cannot bypass quote validation by omitting a request flag.

## Earlier Chrome evidence

The production builds were rendered in Google Chrome at all three viewport widths. At 390px and 768px, expanded and collapsed Backoffice evidence means drawer open and drawer closed; at 1440px, it means the full sidebar and compact rail. These are local artifacts, ignored by Git under the existing `artifacts/` policy.

| Screen | 390px | 768px | 1440px |
| --- | --- | --- | --- |
| Customer Home, not verified | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-home-kyc-not-started-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-home-kyc-not-started-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-home-kyc-not-started-1440px.png) |
| Customer Home, verified | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-home-kyc-approved-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-home-kyc-approved-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-home-kyc-approved-1440px.png) |
| Multiple credit facilities | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-credit-multiple-facilities-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-credit-multiple-facilities-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-credit-multiple-facilities-1440px.png) |
| Credit application | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-credit-application-plan-selected-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-credit-application-plan-selected-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/customer-credit-application-plan-selected-1440px.png) |
| Backoffice expanded | [PNG](../../artifacts/screenshots/RY-BNPL-009/backoffice-navigation-expanded-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/backoffice-navigation-expanded-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/backoffice-navigation-expanded-1440px.png) |
| Backoffice collapsed | [PNG](../../artifacts/screenshots/RY-BNPL-009/backoffice-navigation-collapsed-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/backoffice-navigation-collapsed-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/backoffice-navigation-collapsed-1440px.png) |
| Merchant dashboard | [PNG](../../artifacts/screenshots/RY-BNPL-009/merchant-representative-dashboard-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/merchant-representative-dashboard-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/merchant-representative-dashboard-1440px.png) |
| Gateway checkout | [PNG](../../artifacts/screenshots/RY-BNPL-009/gateway-valid-checkout-390px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/gateway-valid-checkout-768px.png) | [PNG](../../artifacts/screenshots/RY-BNPL-009/gateway-valid-checkout-1440px.png) |

Reproduce with `pnpm exec playwright test -c frontend/playwright.visual.config.ts`. The suite serves production assets, fulfills known visual fixture responses inside the browser, and blocks unexpected requests. The checkout capture shows a schedule preview without reserving credit or paying. The tests assert RTL and zero horizontal document overflow for each image, keyboard behavior at the drawer breakpoint, persistence of compact view, and selected-state and focus behavior in the application. Selected screenshots were also inspected for layout and component consistency. Measured brand and status contrast spot checks are in the [design system](../design/RY-design-system.md); a full accessibility audit was not performed.

## Earlier engineering checks

The table records the previous refinement checkpoint. For the embedded password control and Backoffice group disclosures, 36 focused Vitest cases and scoped ESLint passed. Existing screenshots predate those changes.

| Check | Result |
| --- | --- |
| `pnpm test` | 107 passed across 10 files |
| `pnpm typecheck` and scoped ESLint | Passed; lint covered the four apps, changed shared React code, and the affected browser tests/config |
| `pnpm build` | All four production builds passed; Vite retains non-blocking chunk-size warnings for Backoffice and Merchant |
| Chrome visual suite | 24 passed; 24 full-page PNGs |
| .NET Release build | Passed with 0 warnings and 0 errors |
| Backend unit and architecture suites | 153 unit tests and 7 architecture tests passed |
| Disposable PostgreSQL integration | All 106 cases passed, including refund, repayment and payout coverage |

## Remaining verification

The browser evidence does not establish live KYC, persisted financial journeys, cross-browser behavior, or release readiness. The pre-existing stack and its data were not touched. The visible refinement brief started mid-sentence; this checkpoint records the requirements that were visible and the behavior verified. Task 010 was not started.
