# SMS OTP integration and support audit

## SMS.ir delivery

Identity submits the complete Persian text to [SMS.ir bulk send](https://sms.ir/rest-api/#content-2) using one domestic `09…` recipient. The [OpenAPI document](https://api.sms.ir/swagger/v1/swagger.json) defines the request and response types; the [status table](https://sms.ir/rest-api/#content-7) and bulk example define status 1, send IDs, and the zero and null recipient outcomes. Success requires successful HTTP, application status 1 and one positive message ID. Provider IDs are logged for submission reconciliation; an accepted submission does not establish handset delivery.

A closed OTP reservation and its quota consumption commit before the external call. No automatic resend occurs after a rejection, timeout, lost response or client disconnect. Only a current, unexpired accepted challenge can be opened. OTP verification and consumption remain atomic with account and session writes. The development OTP reader cannot read real challenges. See [Identity](../modules/identity.md) and [demo configuration](../../README.md).

The requested Persian text is normally two concatenated Unicode SMS segments (typically 67 code units per segment when concatenated). Actual cost and route behavior depend on the SMS.ir tariff and sender line. A dedicated line that is not service-enabled cannot reach advertising-blocked recipients through bulk send according to SMS.ir. Account-specific authorization, cost, carrier delivery, and receipt by a restricted number require an owner-authorized live test. No live credentials or SMS were used.

## Verification

- 99 filtered .NET unit tests passed, including mocked SMS.ir HTTP responses and OTP domain tests.
- 15 focused PostgreSQL integration tests passed, including the Identity migration, mocked real-provider workflow, duplicate sends, rate limits, cooldown, expiry, concurrent verification, replay, and trusted HTTPS ingress. The local Docker 24 engine required `DOCKER_API_VERSION=1.43` for Testcontainers.
- 39 customer and gateway tests passed with `--testTimeout 30000`; frontend type checking and all four production builds passed.
- Both tracked Compose manifests and the SMS.ir overlay merge passed configuration validation with dummy values. The separately maintained HTTPS release and its live edge routing were not exercised.

## Support scope and implementation

The original Blueprint itself was not recoverable in the checkout, Git history or available historical context. The recovered Phase 001 task enumerates Collections and Notifications but no Support bounded context, corroborated by the tracked [roadmap](../tasks/roadmap.md#L7-L16) and [module catalog](../architecture/module-catalog.md#L9-L28). Phase 002 explicitly defines the `CustomerSupport` role. Classifications below refer to available specifications, not to an assertion about omitted Blueprint material. [Task 009.3](../tasks/RY-BNPL-009.3.md#L536-L550) explicitly allows reusing ticketing **if available**, or a bounded KYC follow-up; it does not itself specify a full helpdesk.

| Capability | Documented intent and current state |
|---|---|
| Customer support | **Planned conditionally as a UX entry** in [009.3](../tasks/RY-BNPL-009.3.md#L452-L464), also listed under [Profile](../tasks/RY-BNPL-009.3.md#L481-L494). **Missing** as a general workflow: the [Account](../../frontend/apps/customer/src/Account.tsx#L48-L63) and [Profile](../../frontend/apps/customer/src/Profile.tsx#L130-L137) actions do not mount a support desk; KYC follow-up is separate. |
| Merchant support | No original staffed portal found. **UI placeholder/contact copy** in [Business](../../frontend/apps/merchant/src/Business.tsx#L34), no support route in the [Merchant router](../../frontend/apps/merchant/src/Merchant.tsx#L353-L390). |
| Ticket management | **Missing; not specified** in the recovered module plan. Conditional reuse in [009.3](../tasks/RY-BNPL-009.3.md#L546-L550) is not evidence that tickets exist. No ticket schema, API or queue identified. |
| Customer complaints | **Missing; not specified** as general complaint intake. The [membership dispute](../modules/organizations.md#L31-L33) is an Organization-specific action, not a helpdesk case. |
| KYC follow-up | **Planned and implemented**, with [owned persistence](../../backend/src/Modules/Customers/RY.Customers/Infrastructure/FollowUpStore.cs#L11-L23), scoped [customer and reviewer endpoints](../../backend/src/Modules/Customers/RY.Customers/Presentation/CustomerEndpoints.cs#L18-L65), and customer [tracking UI](../../frontend/apps/customer/src/KycFollowUps.tsx#L45-L68) plus Backoffice [review UI](../../frontend/apps/backoffice/src/Reviews.tsx#L390-L410). |
| Payment issue reporting | **Missing** as customer or merchant case intake; no original intake requirement recovered. [Gateway](../../frontend/apps/gateway/src/main.tsx#L87-L100) directs buyers to store support; [payment inquiry/resolution and reconciliation](../architecture/financial-workflows-006-008.md#L15-L25) are implemented administrative operations, not support reporting. |
| Support notifications | **Missing** for tickets. **Implemented** shared transactional [notification contract](../../backend/src/Modules/Notifications/RY.Notifications/Contracts/Notifications.cs#L3-L7) and scoped [customer/merchant inboxes](../../backend/src/Modules/Notifications/RY.Notifications/Presentation/InboxEndpoints.cs#L18-L32), without ticket events. |
| Operator assignment | **Missing** for tickets. Existing assignment is confined to [KYC reviewers](../../backend/src/Modules/Customers/RY.Customers/Presentation/CustomerEndpoints.cs#L61-L65) and [Collections cases](../../backend/src/Modules/Collections/RY.Collections/Infrastructure/CollectionDesk.cs#L35-L50). |
| Ticket conversations | **Missing; not specified** in available plans. Collections contact records and KYC resolution notes are not customer/operator threads. |
| Support-specific roles | **Planned and implemented** as least-privilege Backoffice read access: `CustomerSupport` has `customers.read` and `customers.kyc.read`, not KYC decision or ticket privileges ([authorization](../architecture/authorization.md#L21-L22), [defaults](../../backend/src/Modules/Identity/RY.Identity/Domain/Permissions.cs#L140), [follow-up authorization test](../../backend/tests/RY.IntegrationTests/KycFollowUpTests.cs#L131-L140)). |
| SLA management | **Missing; not specified** in recovered plans. Collections follow-up dates and KYC tracking do not implement ticket deadlines, service clocks or escalation. |

**Placement:** Available specifications establish Backoffice access for a read-only support role, not an original standalone app, shared Support module, or external ticket integration. KYC follow-up belongs to Customers; overdue collections and generic notifications retain their own modules. These are not a general support system.

**Recommended, pending owner approval:** Define allowed case categories, complainant and agent permissions, retention, routing and service targets. If approved, add one module-owned case model to the modular monolith, scoped intake in Customer/Merchant, and an audited Backoffice queue for assignment and status. Reuse Notifications through its public contract and link payment/KYC evidence by scoped IDs, without letting Support change authoritative financial or KYC state. Add conversations, escalation and service timers only after policy approval. No support code was changed; Task 009 and R01 are not closed by this work.
