# Customer App support UI

RY-CRM-005 adds **پشتیبانی** with a headset icon to the existing Profile actions. It uses the authenticated Account router and session-scoped query cache. The existing dock, Profile actions and financial navigation are unchanged. See [Customer Support Center](customer-support-center.md) for workflow and [Customer API](api-design.md#ry-crm-005-customer-support) for the wire contract.

| Screen | Route | Behavior |
|---|---|---|
| Support | `/profile/support` | Back to Profile, start a conversation, page through owned conversations ordered by public activity. Shows a generic title, reference, status and Jalali date; no unread indicator. |
| New conversation | `/profile/support/new` | Static welcome guidance, optional active CRM topic chips and a message composer. No subject form. The first successful send opens the saved conversation. |
| Conversation | `/profile/support/:id` | Separate customer/support bubbles with safe text rendering, Jalali date separators and Tehran message times. Older pages are fetched by opaque public message cursor. Manual refresh and post-send synchronization; no live-chat transport. |

The composer uses multiline text with a pending state and local drafts. Recoverable errors preserve the draft; uncertain results allow an explicit retry of the same operation. The existing session boundary clears private content on expiry or logout. The Customer API requires an active account with approved Customers verification. Resolved and ended conversations are read-only and link to start a new one. There is no attachment, customer transition, reopening, or notification feature. Future features from the original Release 1 design are not enabled by these routes.
