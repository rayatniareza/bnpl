# RY-BNPL-009.3 — Khane Etebar: Brand Integration, Design System & UX Refinement

| Field | Specification |
|---|---|
| Task ID | `RY-BNPL-009.3` |
| Parent Task | `RY-BNPL-009` |
| Priority | High |
| Scope | All four frontend applications |
| Public Brand | خانه اعتبار |
| English Brand | Khane Etebar |
| Engineering Project | RY BNPL |
| Design Direction | Flat, Minimal, Modern, Mobile First |
| Input Artifact | `Khane-Etebar-Brand-Kit.zip` |

## 1. Objective

Transform the existing RY BNPL user-facing applications into a coherent, professional financial product under the **خانه اعتبار** brand.

The objective is not merely to replace colors and logos. Establish a reusable design system, simplify customer interactions, improve operational interfaces, and eliminate unnecessary visual complexity.

The following applications are in scope:

1. Customer App
2. Merchant Portal
3. Payment Gateway
4. Backoffice

Preserve existing business functionality, independent application boundaries, security controls, and financial correctness. The final product must feel like four applications belonging to the same financial brand rather than four unrelated administrative websites.

## 2. Mandatory Preparation

Before making changes:

1. Read the repository's `AGENTS.md`.
2. Review the existing architecture and contribution standards.
3. Read the current Task 009 progress report.
4. Review the Phase 006–008 R01 scope matrix and outstanding acceptance criteria.
5. Inspect the provided brand kit and its documentation.
6. Inspect all four existing frontend applications.
7. Identify existing shared components, theme definitions, fonts, icons, and application shells.
8. Inspect the existing uncommitted changes.

Relevant documents include:

```text
AGENTS.md
docs/tasks/RY-BNPL-009-progress.md
docs/tasks/RY-BNPL-006-008-R01-progress.md
docs/audits/RY-BNPL-006-008-scope-matrix.md
docs/design/RY-UX-audit.md
docs/design-system/overview.md
```

If any referenced file is missing, locate its current equivalent and document the discrepancy.

### Repository safety

- Do not reset the working tree.
- Do not discard existing changes.
- Do not revert previously implemented functionality.
- Do not reset or delete databases or Docker volumes.
- Do not start Task 010.
- Do not mark prior R01 requirements as completed without verification.
- Reuse and improve existing functional components rather than rebuilding working pages unnecessarily.

## 3. Brand Integration

### 3.1 Public brand identity

Use the following public-facing identity:

```yaml
brand:
  nameFa: "خانه اعتبار"
  nameEn: "Khane Etebar"
  locale: "fa-IR"
  direction: "rtl"
  typography: "Vazirmatn"
  designStyle: "flat-minimal"
```

Use the brand name consistently in:

- Application headers
- Authentication pages
- Navigation shells
- Customer home
- Payment Gateway
- Browser page titles
- About pages
- Application metadata
- User-facing notification templates
- Newly generated user-facing documents, where appropriate

The proposed English transliteration and tagline are not legally approved names. Do not treat them as registered legal identities. The proposed tagline in the brand kit is «اعتبار، برای زندگی بهتر»; do not introduce unnecessary marketing copy or imply that the tagline has been formally approved.

### 3.2 Preserve internal engineering identity

The engineering project remains RY BNPL.

Do not rename:

- Backend namespaces
- Bounded contexts
- Database schemas
- Existing database records
- Historical accounting documents
- API routes
- Docker service identifiers
- Internal application identifiers
- Existing engineering task identifiers

Do not perform an unrestricted global replacement of `RY`.

### 3.3 Logo assets

Use the supplied brand kit as the authoritative design input.

The selected symbol concept is:

> Concept 03 — Shopping Path / مسیر خرید

**Important:** The current brand kit contains provisional wordmark assets. The exact approved standalone symbol and final icon exports are still pending.

Until the final approved symbol is supplied:

- Use the provided wordmark as a temporary brand identifier.
- Do not invent a replacement standalone logo.
- Do not represent the temporary wordmark as the approved final logo.
- Prepare reusable brand components so replacing assets later requires no application-level refactoring.
- Keep final app icon, favicon, manifest icon, and combined logo approval as explicitly outstanding deliverables.

Do not block unrelated branding and UX implementation while waiting for the final symbol.

## 4. Shared Design System

### 4.1 Establish a single source of truth

Extend the existing shared frontend design system.

A suitable logical structure is:

```text
frontend/
├── apps/
│   ├── customer/
│   ├── merchant/
│   ├── gateway/
│   └── backoffice/
└── packages/
    ├── design-tokens/
    ├── ui/
    └── shared/
```

Adapt to the actual repository structure. Do not create duplicate design systems or unnecessary shared packages. All applications must consume shared semantic tokens and reusable UI primitives.

### 4.2 Brand color palette

Implement the following core colors:

| Token | Value | Usage |
|---|---|---|
| Brick | `#B3472E` | Primary actions and brand identity |
| Coral | `#FF7A5C` | Accent and highlights |
| Peach | `#FFD9C6` | Secondary surfaces |
| Cream | `#FFF7F0` | Main background |
| Ink | `#2B2624` | Primary text |
| White | `#FFFFFF` | Content surfaces |
| Muted | `#6F625C` | Secondary text |
| Border | `#E3D6CD` | Decorative borders |
| Control Border | `#94857D` | Input boundaries |

Use the semantic extensions defined in the brand kit for success, warning, danger, information, focus, and hover states.

Example:

```css
:root {
  --color-brand-primary: #b3472e;
  --color-brand-secondary: #ff7a5c;

  --color-background: #fff7f0;
  --color-surface: #ffffff;
  --color-surface-accent: #ffd9c6;

  --color-text-primary: #2b2624;
  --color-text-secondary: #6f625c;

  --color-border: #e3d6cd;
  --color-control-border: #94857d;

  --color-action-primary: var(--color-brand-primary);
  --color-on-primary: #ffffff;
}
```

Map these values to the existing token naming conventions where possible.

### 4.3 Color restrictions

- Remove the existing green brand palette.
- Green may remain for semantic success states only.
- Do not use white normal-sized text on coral backgrounds.
- Use dark text on coral and peach backgrounds.
- Do not introduce arbitrary gradients.
- Do not use color as the only indicator of a financial or operational status.
- Avoid arbitrary component-level hardcoded colors.

### 4.4 Typography

Use actual **Vazirmatn** across all four applications.

Requirements:

- Self-host the provided variable WOFF2 font.
- Preserve the original font license.
- Avoid external font CDN dependencies.
- Use one shared font definition.
- Support Persian and English text.
- Support Persian numerals and mixed-direction financial identifiers.
- Maintain readable financial tables and monetary amounts.

Typography reference:

| Element | Size | Weight |
|---|---:|---:|
| Caption | 12px | 400–500 |
| Secondary text | 14px | 400 |
| Body | 16px | 400 |
| Small heading | 18px | 600 |
| Heading | 22px | 700 |
| Large heading | 28px | 700–800 |
| Important financial amount | 32px | 700–800 |

### 4.5 Component design

Standardize the following reusable components:

- BrandLogo
- ApplicationHeader
- PageHeader
- AppShell
- BottomNavigation
- CollapsibleSidebar
- Button
- IconButton
- TextInput
- PasswordInput
- Select
- Dialog
- Drawer
- BottomSheet
- StatusBadge
- CreditCard
- ServiceTile
- MerchantCard
- ProductCard
- EmptyState
- Toast
- Skeleton
- ErrorState
- DataTable
- Pagination
- FileUpload
- CurrencyAmount

These are logical component requirements, not mandatory filenames or instructions to duplicate existing components.

### 4.6 Visual principles

- Flat surfaces
- Minimal borders
- Minimal shadows
- Consistent spacing
- Clear visual hierarchy
- Limited use of badges
- No unnecessary nested cards
- No duplicate section headings
- No decorative explanatory text without practical value
- No unnecessary confirmation buttons

Use an existing consistent icon library, or introduce one shared icon library if necessary. Do not use emojis as production interface icons. Follow the brand kit's spacing, radii, control sizing, and contrast guidelines.

## 5. Customer App — Complete UX Refinement

This application has the highest visual and interaction priority.

### 5.1 Mobile-first layout

Design the Customer App primarily for mobile usage. Desktop layouts must remain responsive and usable, but must not determine the mobile interaction model.

On mobile:

- Prefer tapping an item directly.
- Use compact lists and cards.
- Reduce redundant text.
- Use bottom sheets for contextual actions where appropriate.
- Avoid separate Select and Confirm buttons for ordinary navigation.

Explicit confirmation remains mandatory for financial operations, contractual consent, and destructive or irreversible actions.

### 5.2 Customer Home Before KYC Approval

When customer identity verification is incomplete, display a compact KYC status banner on the home screen.

The banner may display:

- Current verification status
- Whether corrections are required
- Whether the application is under review
- A contextual navigation affordance

When the customer taps the banner:

```text
Customer Home → Profile → Identity Verification
```

Do not embed the full verification form on the home page.

Possible states:

| Backend State | Display Text |
|---|---|
| Not started | احراز هویت تکمیل نشده |
| In progress | تکمیل اطلاعات هویتی |
| Submitted | احراز هویت در حال بررسی |
| Correction required | اطلاعات نیازمند اصلاح |
| Rejected | احراز هویت تأیید نشده |

Map these labels to actual domain states. Do not introduce conflicting backend statuses merely for presentation.

Once verification is approved, remove the KYC banner from the home page.

### 5.3 Customer Home After KYC Approval

The home screen must become a credit-oriented experience.

Illustrative target layout (see the supplied brand kit for visual examples):

```text
┌──────────────────────────────────────┐
│        خانه اعتبار          [اعلان‌ها] │
│                                      │
│                        اعتبارهای شما │
│  [ horizontally scrollable cards ]   │
│  [ active credit ] [ eligible offer ]│
│                                      │
│                              خدمات  │
│  [اعلان‌ها] [پشتیبانی] [خریدها] [اقساط] │
│                                      │
│                       پذیرندگان فعال │
│       [Merchant]       [Merchant]   │
│                                      │
│ [Profile] [Stores] [Credit] [Home]   │
└──────────────────────────────────────┘
```

All amounts and merchant names in the design examples are synthetic. Do not seed them into a real environment or use them as fallback values.

The intended information hierarchy is:

1. Header and notifications
2. Credit cards and available credit products
3. Relevant services
4. Active merchants
5. Merchant products, when real catalog data is available
6. Relevant financial obligations or recent activity, only when meaningful
7. Bottom navigation

Do not render dashboard widgets merely because an endpoint exists.

#### Conditional visibility

| Condition | Required behavior |
|---|---|
| No outstanding debt | Hide zero-debt dashboard widget |
| No purchase history | Hide recent purchases section |
| No overdue installments | Hide overdue warning |
| No available merchants | Hide preview or provide a relevant discovery state |
| No merchant products | Display merchants instead of fabricated products |
| KYC approved | Hide KYC banner |

Do not suppress errors or legitimate financial obligations.

### 5.4 Credit Product Cards

Expose actual credit products and customer credit facilities directly on the verified customer home page. Render cards using real backend data.

Support the following conceptual categories:

| Category | Information |
|---|---|
| Available to apply | Product title, maximum eligible amount, relevant conditions |
| Application pending | Application status and progress |
| Approved | Approved amount and activation state |
| Active | Available credit, utilized credit, relevant facility details |
| Inactive | Current status and permitted action |
| Frozen | Restricted state and permitted explanation |
| Corporate | Organization name and actual assigned credit |

The card deck must support horizontal scrolling on mobile.

Requirements:

- Show all relevant credit products through paging, scrolling, or an appropriate discovery mechanism.
- Do not assume the platform only has three credit products.
- Do not create static product cards disconnected from backend configuration.
- Do not confuse a credit product with an approved facility.
- Do not show an inactive or frozen facility as spendable.
- Do not create duplicate cards representing the same underlying application or facility.

Tapping a card must directly open the relevant details or application flow.

### 5.5 Maximum Credit Application Amount

Remove the customer-facing arbitrary requested amount field.

The user should apply for the maximum amount permitted by the actual credit product and applicable eligibility rules.

Required flow:

```text
Eligible Credit Product
        ↓
Tap Credit Card
        ↓
Display Product Terms and Maximum Eligible Request
        ↓
Submit Application
        ↓
Persisted Application Status
```

Backend requirements:

- The authoritative maximum must be determined by the server.
- Enforce applicable product, customer, organization, exposure, and eligibility restrictions.
- Use the appropriate product or policy version.
- Revalidate the amount at submission time.
- Do not trust a hidden client-side amount.
- Preserve existing monetary precision and idempotency.
- Preserve administrative underwriting and approval decisions.

A maximum requested amount is **not** a guaranteed approved amount.

If the current backend only supports a user-supplied amount, implement the smallest appropriate module-owned contract extension required to support server-authoritative maximum requests.

Do not bypass the Risk or Credit bounded contexts.

### 5.6 Customer Services

Use compact service icons with short labels below each icon.

Potential services:

- خریدهای من
- اقساط من
- اعلان‌ها
- پشتیبانی
- پیگیری درخواست‌ها

Only display services with a functioning destination. Do not duplicate permanent bottom-navigation destinations as home service shortcuts.

For example, do not repeat خانه، اعتبار، فروشگاه، پروفایل when these are already available in bottom navigation.

### 5.7 Merchant and Product Discovery

Display actual operational merchants on the Customer Home. If an existing merchant product catalog exposes real product records, support product previews.

Otherwise:

- Display active merchants.
- Do not invent product records.
- Do not invent prices, discounts, images, or inventory.
- Do not expand this task into a full e-commerce catalog implementation.

Merchant cards should support direct navigation to merchant details or the existing valid discovery flow. Merchant readiness must not be represented as a guarantee of customer-specific credit eligibility.

### 5.8 Profile

Consolidate account-related functions under Profile.

Include existing relevant features such as:

- Personal information
- Identity verification
- Organization memberships
- Account settings
- Security
- Support
- About application
- Sign out

Move **درباره برنامه** into Profile. Do not place unrelated administrative or informational buttons on the home screen.

## 6. Identity Verification UX

### 6.1 Automatic document upload

When the customer selects a required document image:

1. Validate supported file type and size.
2. Display a local preview.
3. Automatically start the authenticated upload.
4. Display upload progress or a loading state.
5. Display success only after server confirmation.
6. Allow replacement or retry when appropriate.

Remove unnecessary separate upload buttons. Automatic upload must not automatically submit the final KYC application. The existing explicit final submission and consent requirements must remain intact.

### 6.2 Upload safety

Preserve:

- Document ownership checks
- Private document storage
- File validation
- Existing content security controls
- Appropriate authorization
- Audit requirements
- Server-side document associations

Handle:

- Duplicate selection
- Interrupted upload
- Invalid images
- Failed upload
- Replacing an existing image
- Reloading the page

Do not display a successful upload based solely on a local file preview.

### 6.3 Real KYC follow-up

The KYC follow-up action must have a real persisted operational effect.

When a customer selects:

> پیگیری درخواست احراز هویت

the system must record the follow-up through an appropriate existing module.

Preferred implementation order:

1. Reuse an existing Support or Ticketing capability.
2. Reuse an existing operational request mechanism.
3. If neither exists, implement a minimal persisted KYC follow-up request through the appropriate module-owned workflow.

The request should record:

- Customer reference
- KYC application reference
- Request identifier
- Creation date and time
- Current follow-up status

The Backoffice must expose an authorized way for the responsible operator to discover the request. Show a success message only after actual persistence.

Example:

```text
درخواست پیگیری شما ثبت شد.
شماره پیگیری: ...
```

Prevent repeated tapping from creating unnecessary duplicate open requests.

Do not implement a complete new helpdesk platform as part of this task. A toast without a persisted request is not acceptable.

## 7. Authentication Interface

Apply the shared brand design to all existing authentication screens.

### 7.1 Password visibility

Implement password visibility controls inside the password input field.

Requirements:

- Use an eye/eye-off icon.
- Place the control within the input boundary.
- Support RTL layout.
- Preserve keyboard accessibility.
- Provide an accessible label.
- Preserve focus when toggling visibility.
- Do not place the visibility toggle below the input.

Apply this consistently to:

- Backoffice login
- Merchant login
- Password change
- Password reset, if implemented
- Other existing password inputs

### 7.2 Authentication behavior

Do not modify authentication architecture merely to support the new appearance.

Preserve:

- OTP flows
- Session isolation
- Authorization
- Rate limiting
- Password policies
- Existing account lifecycle
- Required security warnings

## 8. Backoffice Redesign

### 8.1 Collapsible sidebar

Implement a hierarchical sidebar whose menu groups expand or collapse when clicked.

Suggested grouping:

| Menu Group | Functional Areas |
|---|---|
| داشبورد | Operational overview |
| مشتریان | Customers, KYC, follow-up requests |
| پذیرندگان | Merchants, branches, terminals, agreements |
| سازمان‌ها | Organizations, employees, programs |
| اعتبار و ریسک | Products, risk policies, credit applications, facilities |
| عملیات خرید | Orders, purchases, refunds |
| پرداخت و وصول | Payments, installments, collections |
| تسویه و خزانه‌داری | Merchant settlement, funding, treasury |
| حسابداری | Ledger, journals, financial periods, reports |
| مدیریت سامانه | Users, roles, permissions, audit, settings |

This is a proposed grouping based on existing modules. Only expose routes that actually exist and for which the operator has appropriate permissions.

### 8.2 Sidebar requirements

- Clicking a parent group toggles its expansion.
- Clicking a child item navigates directly.
- The active route remains highlighted.
- The parent of the active route is visibly identifiable.
- Expansion state remains coherent after navigation.
- Use appropriate disclosure controls and accessibility attributes.
- Desktop sidebar may support compact mode.
- Mobile sidebar must behave as an accessible drawer.
- Do not introduce permission bypasses.
- Do not expose unauthorized child counts or sensitive information.

### 8.3 Operational interface

Improve the visual consistency of:

- Tables
- Filters
- Detail views
- Dashboard summaries
- Forms
- Dialogs
- Status badges
- Audit timelines
- Financial drilldowns

Prioritize density and clarity over large decorative cards. Preserve maker-checker approval workflows and all existing independent authorization checks. Do not replace operational functionality with non-functional mockups.

## 9. Merchant Portal Redesign

Apply the shared brand while preserving its professional sales and operations focus.

### Requirements

- Brand-consistent authentication
- Clear primary order-creation action
- Compact sales overview
- Responsive transaction tables
- Unified filters
- Consistent order detail screens
- Readable settlement statements
- Clear refund actions
- Merchant notifications
- Relevant integration settings

Use the existing merchant and branch authorization rules.

Display actual values and distinguish between:

- Gross purchases
- Commission
- Original net amount
- Refund adjustments
- Outstanding payable
- Settled amounts
- Unresolved payouts

Do not consolidate financially different values into misleading dashboard metrics. Do not display fabricated sales charts or transactions. Preserve the existing confirmed order, QR code, and checkout-link workflows.

## 10. Payment Gateway Redesign

The Payment Gateway must provide the simplest and clearest purchase experience.

### Required hierarchy

1. Brand identity
2. Merchant information
3. Order reference
4. Total purchase amount
5. Available eligible credit option
6. Amount payable today
7. Principal financed through BNPL
8. Installment schedule
9. Required consent
10. Primary payment action

Use the smallest practical number of interaction steps. Preserve explicit consent and payment confirmation. Display monetary units consistently.

Do not confuse:

- Quoted credit
- Reserved credit
- Consumed credit
- Confirmed payment
- Unresolved payment
- Failed payment

For ambiguous payment outcomes:

- Prevent unsafe duplicate submission.
- Provide a real status-check action.
- Preserve the original idempotency and recovery behavior.
- Never display payment success without verified evidence.

Preserve the development simulation notice.

## 11. Engineering Constraints

### 11.1 Architecture

Continue using the established modular monolith and Clean Architecture principles.

- Maintain bounded-context ownership.
- Use published module contracts.
- Do not introduce direct cross-module database access.
- Do not move domain rules into React components.
- Avoid unnecessary dependencies.
- Keep shared UI components independent of business-specific modules where practical.

### 11.2 Financial correctness

Preserve all previously established financial invariants:

- Exact integer IRR calculations
- BigInt-compatible frontend handling
- Accurate Toman conversion
- Idempotent financial commands
- Immutable accounting records
- Double-entry Ledger consistency
- Credit reservation and capture rules
- Principal restoration rules
- Maker-checker controls

Do not use JavaScript floating-point arithmetic for financial calculations.

### 11.3 Real functionality only

Audit user-facing navigation in the four applications.

Production-facing navigation must not lead to screens that merely state:

```text
Coming soon
Planned
در آینده پیاده‌سازی می‌شود
به‌زودی
```

For a placeholder:

- If the functionality already exists, connect the actual workflow.
- If it belongs to an accepted previous task but is incomplete, record and resolve it within its authoritative scope where necessary.
- If the functionality is genuinely outside the authorized scope, remove it from normal navigation or clearly restrict it without fabricating behavior.

Do not mark underlying functionality as implemented solely because a UI screen exists.

## 12. Implementation Strategy

Execute this task in controlled stages.

| Stage | Scope | Exit Criteria |
|---|---|---|
| A | Repository and UX audit | Existing components, routes and gaps documented |
| B | Brand and shared tokens | Common palette, font and brand primitives integrated |
| C | Shared components and shells | Authentication, navigation and inputs standardized |
| D | Customer App | Home, credit cards, KYC and Profile workflows completed |
| E | Backoffice | Collapsible navigation and operational styling verified |
| F | Merchant Portal | Sales and operational screens updated |
| G | Gateway | Checkout experience updated without financial regression |
| H | Final verification | Automated tests, browser evidence and engineering report |

When supported by the development environment, use specialized agents for independently bounded frontend, backend, and verification work. Avoid multiple agents modifying the same shared design-system files simultaneously. The coordinating agent remains responsible for integration quality, architecture consistency, and final validation.

Do not execute the entire expensive regression suite after every cosmetic change. Run focused tests during implementation and the mandatory full suite at the final validation stage.

## 13. Explicit Product Owner Acceptance Checklist

Every item below requires an explicit acceptance result.

| ID | Acceptance requirement |
|---|---|
| UX-01 | Public application name is خانه اعتبار |
| UX-02 | All four applications use the shared new brand palette |
| UX-03 | Vazirmatn is loaded correctly in all four applications |
| UX-04 | Green is no longer the primary brand color |
| UX-05 | Interface follows the flat design direction |
| UX-06 | Incomplete KYC appears as a compact home banner |
| UX-07 | Tapping the KYC banner opens Profile/KYC |
| UX-08 | KYC banner disappears after approval |
| UX-09 | Document selection automatically starts actual upload |
| UX-10 | KYC follow-up creates a persisted request |
| UX-11 | Customer can see a real follow-up confirmation |
| UX-12 | Password visibility control is inside the password input |
| UX-13 | Customer credit application has no arbitrary amount input |
| UX-14 | Maximum requested amount is server-authoritative |
| UX-15 | Eligible credit product cards appear on Customer Home |
| UX-16 | Approved and active facilities appear as real credit cards |
| UX-17 | Inactive and restricted facilities are correctly represented |
| UX-18 | Credit cards support direct touch navigation |
| UX-19 | Zero-debt dashboard widget is hidden |
| UX-20 | Empty recent purchase section is hidden |
| UX-21 | Customer services use compact labeled icons |
| UX-22 | Services do not duplicate bottom navigation |
| UX-23 | Operational merchants appear on Customer Home |
| UX-24 | About application is available in Profile |
| UX-25 | Backoffice menu groups expand and collapse on click |
| UX-26 | Backoffice navigation respects permissions |
| UX-27 | Merchant Portal uses the common visual identity |
| UX-28 | Gateway uses the common visual identity |
| UX-29 | No fabricated financial or operational information |
| UX-30 | Existing financial workflows remain functional |
| UX-31 | No unauthorized or misleading placeholder navigation |
| UX-32 | RTL and responsive layouts verified |
| UX-33 | Final approved logo and application icons integrated when supplied |

For each requirement, record one of:

```text
PASS
FAIL
BLOCKED
NOT APPLICABLE
```

Every PASS must include appropriate implementation or verification evidence.

`UX-33` must remain BLOCKED if the final approved symbol and icon assets have not been supplied.

## 14. Automated Testing

### 14.1 Frontend component tests

Add or update tests for:

- Credit card rendering by state
- Available credit product rendering
- Maximum credit application behavior
- KYC banner visibility
- KYC banner navigation
- Automatic document upload
- Upload failure handling
- Persisted KYC follow-up
- Password visibility
- Empty widget suppression
- Collapsible sidebar
- Permission-aware navigation
- Shared currency rendering

### 14.2 Backend and integration tests

Where backend changes are required, verify:

- Server-authoritative maximum credit request
- Product eligibility enforcement
- Stale product or policy handling
- Duplicate application prevention
- Customer ownership
- Follow-up request persistence
- Duplicate follow-up prevention
- Cross-customer access denial
- Backoffice follow-up authorization

### 14.3 Browser verification

Use actual Chrome or an equivalent supported browser.

Verify:

```text
320px
360px
390px
768px
1024px
1440px
1920px
```

Check:

- Persian RTL rendering
- Font loading
- Horizontal overflow
- Navigation
- Touch interactions
- Keyboard accessibility
- Dialog and drawer behavior
- Appropriate color contrast
- Financial amount readability
- Loading and error states
- Browser console errors

Use real persisted synthetic fixtures. Mocked frontend component tests are useful, but are not a substitute for authenticated browser workflow evidence.

## 15. Outstanding R01 and Task 009 Verification

**Mandatory inherited acceptance scope**

The earlier RY-BNPL-006–008-R01 acceptance and Task 009 regression gate remain open unless subsequent verified repository evidence proves otherwise.

Carry forward all outstanding verification requirements from the existing authoritative scope matrix and recovery register. At minimum, verify the following unresolved or historically pending areas where they remain open:

- Fresh Gateway OTP authentication
- Merchant order creation and checkout link
- Exact credit reservation
- Confirmed credit utilization
- Customer purchase history and details
- Initial payment receipt
- Customer notification persistence
- Merchant notification persistence
- Merchant transaction history
- Merchant credential lifecycle
- Webhook subscription and delivery history
- Backoffice order-to-payment navigation
- Backoffice reservation and draw details
- Merchant payable drilldown
- Treasury funding allocation drilldown
- PSP deposit verification
- Merchant payout verification
- Maker-checker settlement approval
- Settlement statement accuracy
- Installment repayments
- Principal restoration
- Available credit restoration
- Refund workflows
- Ledger postings
- Zero-difference reconciliation
- Required negative scenarios
- Concurrency scenarios
- Recovery and idempotency scenarios
- Restart and persistence verification
- Remaining Phase 005 verification requirements

### Infrastructure constraints

Resolve or explicitly report any environment blockers, including:

- Docker API 1.43 versus Testcontainers API 1.44 incompatibility
- Intermittent Docker exec failures
- PostgreSQL readiness failures
- Browser authentication fixture failures
- Default-port stack availability

Do not assume a timed-out financial mutation failed or rolled back. Do not weaken assertions, skip required tests, delete database volumes, or modify global infrastructure merely to obtain a passing report. Historical test results must not be reported as evidence for the current implementation.

## 16. Mandatory Final Regression

Execute the complete existing regression command using the appropriate platform-specific invocation.

```bash
PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh
```

Also verify:

- Backend Release build
- TypeScript strict checks
- ESLint
- All four frontend production builds
- PostgreSQL migrations, when applicable
- Architecture tests
- Financial integrity checks
- Authentication and permission isolation
- Browser console error checks

The target is one uninterrupted successful regression execution with no failed tests and no unexplained skipped tests.

If the full gate cannot run, the task must explicitly report the relevant blocker and must not claim full acceptance.

## 17. Visual Evidence

Capture actual screenshots from the implemented applications.

Store them under:

```text
artifacts/screenshots/RY-BNPL-009.3/
├── customer/
├── merchant/
├── gateway/
└── backoffice/
```

### Customer

- Signed-out home
- Login
- Home before KYC
- KYC upload
- KYC under review
- KYC follow-up confirmation
- Verified customer home
- Multiple credit product cards
- Active credit card
- Restricted credit card
- Credit application
- Purchase history
- Installments
- Profile

### Merchant

- Login
- Dashboard
- Order creation
- Order details
- Transactions
- Settlement details

### Gateway

- Invalid link
- OTP
- Eligible credit selection
- Checkout preview
- Payment result
- Unresolved payment state

### Backoffice

- Login
- Expanded sidebar
- Collapsed sidebar
- Operational dashboard
- Customer KYC review
- KYC follow-up request
- Credit applications
- Orders
- Financial operations

Capture representative mobile and desktop widths. Brand-kit design mockups do not count as actual implementation evidence.

## 18. Engineering Documentation

Create:

```text
docs/tasks/RY-BNPL-009.3.md
docs/reports/RY-BNPL-009.3-report.md
docs/design/khane-etebar-brand-integration.md
docs/design-system/brand-tokens.md
```

Update existing relevant documentation instead of introducing redundant documents.

The final report must include:

1. Executive summary
2. Implemented functionality
3. Before-and-after visual changes
4. Modified components and modules
5. Any backend contract changes
6. Brand asset inventory
7. Acceptance checklist results
8. Automated test counts
9. Browser evidence
10. Financial regression results
11. Infrastructure blockers
12. Remaining R01 requirements
13. Known limitations
14. Running application URLs
15. Product owner walkthrough

Keep branding completion, functional acceptance, and infrastructure verification separate.

## 19. Definition of Done

The task is considered fully complete only when:

- All four applications consistently present the approved brand identity.
- Shared design tokens and reusable components are implemented.
- All applicable customer UX requirements are satisfied.
- Backoffice sidebar navigation behaves correctly.
- Merchant and Gateway visual integration is complete.
- Required functionality remains accessible and operational.
- Previously implemented financial controls remain intact.
- Acceptance results are supported by evidence.
- Final regression passes.
- The environment remains available for product-owner inspection.
- Final approved logo assets are integrated.

If final logo assets or inherited regression requirements remain blocked, report the exact partial completion status. Do not announce the entire task as complete merely because the visual changes have been implemented.

## 20. Scope Exclusions

Do not implement:

- Task 010
- New financing models
- New underwriting algorithms
- New payment providers
- A complete e-commerce platform
- A complete helpdesk platform
- Unrequested database restructuring
- Microservice migration
- Legal brand registration
- Domain purchasing
- Production financial integrations

unless separately authorized.

Keep the primary scope UI and UX. Limited backend changes are authorized only where needed for server-authoritative maximum credit applications, automatic KYC document upload through the appropriate existing contract, and actual persisted KYC follow-up requests. Inherited R01 verification and necessary in-scope corrections must remain separately identified rather than turning this task into a new financial development phase.

# END OF TASK
