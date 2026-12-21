# Financial posting

Ledger accepts trusted in-process commands, not arbitrary HTTP postings. Manual commands resolve the authenticated operator on the server. An operator can create an opening balance, standard voucher or adjustment; submission freezes the lines and does not change balances. A different authorized operator must approve, including for a manual reversal. Rejection needs a reason and a correction is a new draft rather than an edit to the reviewed record.

`PostJournalCommand` carries positive `Money` magnitudes with explicit sides and IRR. Resolve active posting leaves and, where required, matching financial parties. A control account and its party positions are projections of the same lines; add up posting accounts only for a trial balance. A posting cannot use a parent as a shortcut. `AccountingDate` is the effective business date; `PostedAtUtc` is the actual posting instant. Sequences permit gaps.

## Integration boundary

An application handler coordinates its own persistence port and `IFinancialPostingService`. The trusted adapter sets the source, event, reference and retry key; do not bind them wholesale from a caller. Example for a future confirmed receipt, assuming pre-resolved account IDs and validated provider evidence:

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

The snippet is illustrative; no Payments module is enabled. Use one database, identical connection configuration, sequential enlistment and the host transaction when available. On a conflict, abort the business transition. Do not catch a rejected posting and commit the other state. Never make an external request inside this scope. A future split across databases requires a durable pending state, outbox, deduplicating inbox and reconciliation before declaring financial completion.

## Illustrative mappings only

| Future source and event | Debit | Credit |
|---|---|---|
| Orders: purchase confirmation | 1210 Customer and 1120 PSP | 2110 Merchant and 2220 deferred fee |
| Payments: cleared receipt | 1110 | 1120 |
| Lending: repayment | 1110 | 1210 Customer |
| Settlement: completed payout | 2110 Merchant | 1110 |
| Orders: refund adjustment | 2110 Merchant and applicable fee adjustment | 1210 Customer or appropriate payable |
| Treasury: funding receipt | 1110 | 2140 FundingPartner |

Allocate each amount explicitly, supply the relevant party, and preserve the original event references. These examples are not approval of any accounting treatment. A full reversal swaps every line into a new open-period posting; it does not initiate a cash refund. No partial reversals or reversal chains.
