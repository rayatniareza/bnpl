# Financial posting

Ledger accepts trusted in-process commands, not arbitrary HTTP postings. Manual commands resolve the authenticated operator on the server. An operator can create an opening balance, standard voucher or adjustment; submission freezes the lines and does not change balances. A different authorized operator must approve, including for a manual reversal. Rejection needs a reason and a correction is a new draft rather than an edit to the reviewed record.

`PostJournalCommand` carries positive `Money` magnitudes with explicit sides and IRR. Resolve active posting leaves and, where required, matching financial parties. A control account and its party positions are projections of the same lines; add up posting accounts only for a trial balance. A posting cannot use a parent as a shortcut. `AccountingDate` is the effective business date; `PostedAtUtc` is the actual posting instant. Sequences permit gaps.

## Integration boundary

An application handler coordinates its own persistence port and `IFinancialPostingService`. The trusted adapter sets the source, event, reference and retry key; do not bind them wholesale from a caller. The Orders, Lending, Settlement, Treasury, and Payments development workflows persist synthetic provider results before application and invoke trusted posting only from scoped background work or an explicitly trusted in-process recovery operation. No outbound provider call is allowed inside the transaction. The following illustrates the integration boundary for an applicable confirmed receipt:

```csharp
using var scope = new TransactionScope(TransactionScopeOption.Required,
    new TransactionOptions { IsolationLevel = IsolationLevel.ReadCommitted },
    TransactionScopeAsyncFlowOption.Enabled);
await receipts.RecordConfirmationAsync(receiptId, ct);
var result = await posting.PostAsync(new PostJournalCommand(
    "Payments", "ReceiptCleared", receiptId, operationKey, date, "IRR", "Receipt clearing",
    [new PostingLine(bankId, "Debit", amount), new PostingLine(clearingId, "Credit", amount)]), ct);
await receipts.RecordPostingAsync(receiptId, result.JournalEntryId, ct);
scope.Complete();
// Only after disposal of the outermost scope may a success be published.
```

Use one database, identical connection configuration, sequential enlistment and the host transaction when available. On a conflict, abort the business transition. Do not catch a rejected posting and commit the other state. Never make an external request inside this scope. An outer transaction is not committed until disposal after `Complete`; never publish financial success before it exits. A future split across databases requires a durable pending state, outbox, deduplicating inbox and reconciliation before declaring financial completion.

## Development accounting mappings

| Source/event | Debit | Credit |
|---|---|---|
| Orders: purchase confirmation | 1210 Customer and 1120 PSP clearing | 2110 Merchant payable and 2220 deferred fee |
| Payments: verified PSP bank deposit | 1110 Operating cash | 1120 PSP clearing |
| Lending: repayment | 1110 Operating cash | 1210 Customer receivable |
| Settlement: verified payout | 2110 Merchant payable | 1110 Operating cash |
| Orders: refund correction | 2110 Merchant payable or 1220 merchant receivable, plus 2220 fee reversal | 1210 customer receivable correction and/or 2120 customer payable |
| Orders: completed customer refund | 2120 Customer payable | 1110 Operating cash |
| Treasury: verified internal/partner receipt | 1110 Operating cash | 3110 capital or 2140 funding-partner liability |
| Treasury: verified funding repayment | 2140 funding-partner liability | 1110 Operating cash |

Allocate each amount explicitly, supply the relevant party, and preserve the original event references. These development mappings are implemented for the documented synthetic workflows; they are not approval of production accounting treatment. Confirm the chart and treatment with the accountable finance owner before production use. A full reversal swaps every line into a new open-period posting; it does not initiate a cash refund. No partial reversals or reversal chains. The refund correction and subsequent cash-payment journals are separate events; a failed/unknown disbursement must retain the customer payable and any active cash hold.
