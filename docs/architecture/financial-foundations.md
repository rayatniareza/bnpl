# Financial foundations

Task 004 extends the exact amounts from 001 with the [Ledger](../modules/ledger.md). Gateway, actual credit and external payment processing remain future work.

## Exact amounts

`Money` is immutable. Store signed 64-bit integer Iranian Rials (`long` / PostgreSQL `bigint`), never floating point. IRR is the only supported currency. Reject unsupported currency codes and mismatched arithmetic; equality includes currency and amount. Check addition, subtraction and conversion for overflow. Positive and negative values express direction relative to a stated balance; zero is neutral. Purchase validation must require a positive amount. A negative amount alone does not establish a ledger debit or credit.

One Toman equals ten Rials. Divide by ten using exact decimal arithmetic. `101` Rials displays as `10.1` Toman and `-1` Rial as `-0.1` Toman. Multiply input Toman by ten and accept only integral, in-range Rials. Reject `1.01` Toman rather than rounding. There is no default rounding rule for fees or installment allocations: a product must define one and allocate any remainder so line totals exactly match the original amount.

Use this JSON contract for future financial endpoints:

```json
{ "amountRial": "9007199254740993", "currency": "IRR" }
```

Send plain ASCII integer strings without grouping, decimal points or exponents. The example exceeds JavaScript's safe integer range. Validate syntax, currency and signed 64-bit range, parse with `BigInt`, and serialize back to a string. For display, split the absolute value into quotient and remainder by ten, then apply the sign and Persian formatting. Never pass the amount through `Number` or serialize a raw `bigint` into JSON. Keep formatted Toman out of persistence and wire data.

## Posting rules (004)

1. A journal has an immutable ID, business reference, operation key, actor, trace reference, effective business date and UTC posting instant. Record positive line magnitudes with explicit debit or credit sides. Signed balance is debit minus credit. Credit-normal display negates it, including contra-asset 1320. Never take an absolute value to hide abnormal balances.
2. Validate every account and require equal debit and credit totals per currency. For example, debiting a receivable 100 IRR and crediting a payable 100 IRR balances; 99 IRR on the second line rejects the entire journal.
3. Commit the header, all lines, deduplication outcome and any durable event together. Never expose a partial posting. Posted records cannot be edited or deleted. Correct by a linked equal-and-opposite reversal and, if necessary, a replacement posting with a reason.

## Concurrency and recovery (004 onward)

- Scope a unique operation key to caller and action. Bind it to normalized inputs and persist the outcome. A repeat returns the same result; different inputs for the same key conflict. An ambiguous timeout requires a status lookup, not a second payment. A trace ID is not an idempotency key.
- For a single credit line, atomically require `utilized + active reservations + requested <= limit` when reserving. Use a conditional update or row lock, not a prior read alone. Capture moves reserved value to utilized once. Release, expiry and capture compete on the same version and cannot consume the same reservation twice.
- Use read committed only where constraints or locked updates protect the whole invariant. For multi-row predicates use ordered locking or serializable isolation with bounded whole-transaction retries on serialization failure. Never retry an external transfer inside that transaction.
- Keep network calls outside database transactions. Across owners persist a pending state and [durable handoff](overview.md#communication-and-recovery). Track each step to confirmation or explicit compensation, such as releasing unused credit. Investigate uncertain captures before compensating. Never report success based solely on a redirect.

## Provider evidence and reconciliation (006 and 008)

Authenticate provider callbacks using the supported provider protocol, verify final status server-side and match merchant, order, amount, currency and provider reference. Deduplicate deliveries and enforce legal state transitions even when notifications arrive out of order. Retain safe evidence IDs, not credentials or payment card data.

Reconcile provider and bank statements against payments, refunds, ledger entries and merchant batches using stable references, exact amounts and explicit Tehran business cutoffs. Track missing, duplicate, late and mismatched items separately. Record the source, investigation, approver, corrective operation and final outcome. Reprocessing an import must not post twice. Resolve discrepancies through the owning module, never by rewriting history.
