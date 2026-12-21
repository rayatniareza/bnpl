# Credit reservations

Credit reserves the financed principal computed from the pinned product version, not the purchase total or a browser-supplied principal. A 40,000,000 IRR purchase with a 25% initial payment requires a 30,000,000 IRR reservation. An accepted reservation is not a purchase, repayment schedule, or accounting event.

Task 006 must call `ICreditReservationService` through trusted server-side orchestration with authenticated customer ownership, a verified merchant/terminal and a stable purchase reference. Capture is full only. `ICreditPaymentVerification` is the authoritative port for matching payment evidence to the exact customer, reservation and initial payment. Never use a client-visible success response or a mere provider reference as evidence. An unknown payment outcome requires reconciliation; do not time out the protected exposure as though payment failed.

Task 007 must call `ICreditRestorationService` with an eligible principal reduction against a specific draw. `ICreditRestorationVerification` must independently attest that event. Fees, interest and penalties do not restore principal capacity. An actual correction of a draw is distinct from a repayment. Neither verification adapter may contact a network service while holding a credit transaction lock. No browser endpoint may capture or restore credit.

Retain the same idempotency key and command on an ambiguous acknowledgement. Resolve persisted operation outcomes before compensating. A distinct retry key is not a distinct business event. If future operations also need accounting, use the approved transaction boundary in [financial posting](financial-posting.md); do not change balances by writing to Ledger tables directly.
