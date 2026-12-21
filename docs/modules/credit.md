# Credit

Credit owns the `credit` schema, applications, approved facilities, reservations, draws, adjustment requests, movements and retry outcomes. Customer and Backoffice routes perform only development application and operator workflows. They do not expose capture or restoration. The default evidence adapters deny payment confirmation and restoration; isolated tests supply controlled evidence.

Accepted product versions and assessments remain linked through approval and activation. A unique source application prevents duplicate facilities. Operator limit adjustments require a different approver; Persian explanations remain in Credit while Audit receives stable action codes. User views never expose internal decision notes. See [lifecycle](../architecture/credit-lifecycle.md), [reservations](../architecture/credit-reservations.md) and [exposure](../architecture/credit-exposure.md).

Operations use durable scoped keys and compare command fingerprints on replay. Credit uses scoped database locks instead of the Ledger-wide lock. A failure rolls back the projection, movement, audit and retry outcome together. Append-only database guards protect movement, application and operation history. Integrity verification does not silently repair state. No Credit operation writes Ledger journals.
