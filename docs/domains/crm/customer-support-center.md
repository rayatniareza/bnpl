# Customer Support Center

Customers enter **پشتیبانی** from the existing authenticated Profile menu. The main bottom navigation does not change. The support list is at `/profile/support`, the first-message screen at `/profile/support/new`, and persisted conversations at `/profile/support/:id`. The welcome message is interface guidance, not a stored agent reply. Opening the composer does not create a ticket. The customer enters only a message and can optionally choose a topic loaded from CRM.

Each accepted first message is a genuine CRM ticket. The server derives ownership from the Customer session and handles ticket source, generic subject, Normal priority, unassigned custody and initial `New` state. Existing Backoffice ticket permissions and custody determine who can discover and claim it. Both applications share persisted public messages; private notes and audit metadata remain Admin-only. Customer-specific status labels are projections, not changes to the ticket state machine.

The interface is asynchronous. Customers can refresh the timeline and page through older messages; there are no live presence, typing, unread, attachment or external-notification features. Message bodies are rendered as text. Drafts and retry keys stay in session memory, not browser storage. An uncertain result does not create a new operation automatically; retries keep the original payload and key. Server-owned concurrency and receipts enforce the write regardless of the client.

See the [API inventory](api-design.md), [permission model](permission-model.md), and [acceptance plan](../../tasks/qa/RY-QA-CRM-005.md) for wire and access details. The current approved-verification requirement remains unchanged. Anonymous and unverified intake and reopening are not authorized by this slice.
