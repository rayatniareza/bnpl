# RY-BNPL-003: Delivery Report

## Status

Phase 003 code and additive database migrations are deployed to the local Compose stack. Browser workflows A–G and the previous regression cases passed across the full attempt and focused reruns. The one-command gate was not green in a single uninterrupted run. No credit, payment, posting, payroll deduction or payout execution was introduced.

## Implementation

- Merchants owns profiles, categories, branches, terminals, versioned agreements, exact IRR commission calculations, settlement policies, bank account review, documents and resource-scoped operator access. Identity provides a distinct Merchant cookie context alongside Customer and Admin. Identity alone owns credentials and sessions.
- Organizations owns profiles, versioned agreements, configured program ceilings, employees, confirmed memberships and Excel imports. Matching uses a Customers contract and requires verified mobile and national ID plus customer confirmation. The employee relationship never creates a Customer account or grants credit.
- `IMerchantQueries` and `IOrganizationQueries` expose immutable effective-date and status snapshots without exposing EF entities. The host transaction commits state and required audit events together. Shared image validation does not share document tables or ownership.
- Backoffice exposes both management areas; Merchant Portal authenticates operators and enforces merchant and branch membership; Customer shows organization invitations and confirmed memberships. Gateway remains unchanged.

## Data and Runtime

Applied `20261220035235_MerchantAuthentication`, `20261220035333_InitialMerchantManagement` and `20261220035416_InitialOrganizationManagement` without resetting PostgreSQL. Reapplication via the migration job succeeded. Histories: Identity 3, Customers 2, Audit 1, Merchants 1, Organizations 1. Identity adds a Merchant context flag and an exclusive-context constraint. Each new module has independent foreign keys and history.

| Surface | Verified local URL |
|---|---|
| Customer | http://localhost:5173/login |
| Merchant | http://localhost:5174/login |
| Gateway | http://localhost:5175/checkout/invalid |
| Backoffice | http://localhost:5176/login |
| Swagger | http://localhost:8080/swagger/index.html |
| Health | http://localhost:8080/health/ready |

All six responded HTTP 200 after deployment. OpenAPI returned 181 paths.

## Validation

Release, the generator build, strict TypeScript, lint and all four production builds passed. A namespace collision in Swagger schema IDs was fixed; the focused metadata/Swagger integration test and deployed endpoint passed. The full test gate reached PostgreSQL but encountered a Testcontainers Npgsql timeout during initialization of `Private_images_persist_and_only_the_owner_can_read_them`; it did not reach frontend checks. The browser suite was started separately against the deployed stack.

| Suite | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Backend unit | 111 | 0 | 0 |
| Architecture | 6 | 0 | 0 |
| PostgreSQL and API (full attempt plus focused rerun) | 26 | 0 remaining | 0 |
| Frontend unit (separate run) | 62 | 0 | 0 |
| Chrome: 7 Phase 003 workflows and 32 previous cases (full attempt plus focused reruns) | 39 | 0 remaining | 0 |

The focused image-test rerun passed with a longer wall-time budget. The browser attempt had seven initial failures; all seven passed on focused reruns. Browser changes corrected the ordinary merchant edit fixture, the synthetic IBAN length, the persisted timestamp comparison and preservation of the already signed-in Backoffice account. The CustomerSupport and Customer navigation cases passed on rerun without edits. The restart workflow checked the merchant, organization, terminated membership, Customer profile and private document bytes after API restart. These results cover 244 distinct test cases, not a clean single invocation of `scripts/test.sh`.

Browser evidence: [22 screenshots at 390px and 1440px](../../artifacts/screenshots/RY-BNPL-003/), including the merchant login/dashboard, merchant detail/branches/terminals/contract, commission preview, organization detail, employee list, Excel preview, and customer memberships.

## Owner Walkthrough

1. Sign in to Backoffice with an existing administrator or use the [local provisioning command](../development/admin-provisioning.md).
2. Create a synthetic merchant, set a main branch if required, and register a terminal. Upload and review the required synthetic documents, approve a structurally valid synthetic settlement IBAN, and verify the merchant. Create, submit, approve and activate a commercial agreement, then activate the merchant and terminal. Use commission preview without making a posting.
3. In the merchant's Users tab provision an owner with a unique temporary password. Sign in at port 5174, change the temporary password and select an authorized membership. Never put credentials into fixture files or screenshots.
4. Create an organization and approve its agreement; activate it and add a program configuration. In the import tab download the Excel template, populate synthetic rows using text identifiers, integer IRR and ISO dates, preview, correct any errors, then explicitly confirm. Invalid rows block the whole batch. Repeated confirmation returns the existing result rather than creating duplicate employees.
5. Link a synthetic employee to a matching development-verified customer. Open Organizations in the Customer profile and confirm the invitation. The profile does not show the ceiling as available credit.

## Limitations and Phase 004

Merchant document review and bank verification are development-only, not legal or financial verification. Production requires bank ownership checks, agreed agreements and review policies, real credential delivery and recovery, MFA, malware scanning, retention and operational controls. Permanent merchant closure and settlement calendar execution remain deferred. The public query interfaces are available for Phase 004 planning. A clean one-command regression run remains unverified. Phase 004 has not started.

See [Merchants](../modules/merchants.md) and [Organizations](../modules/organizations.md) for precise workflows and contracts.
