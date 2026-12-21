# Reference chart of accounts

This is a development engineering reference, not an approved reporting or revenue recognition policy. Financial review is required before operational use. The [seed](../../backend/src/Modules/Ledger/RY.Ledger/Infrastructure/Migrations/sql/chart.sql) installs 40 IRR account definitions only. Stable codes identify the accounts; rerunning the seed skips existing codes. It does not open a period or create parties, journals, or balances. Opening balances require approved balanced journals.

| Code | Name | Parent | Posting / party |
| --- | --- | --- | --- |
| 1000 | دارایی‌ها | root | No |
| 1100 | موجودی نقد و بانک | 1000 | No |
| 1110 | حساب بانکی عملیاتی | 1100 | Optional Bank |
| 1120 | وجوه در راه درگاه پرداخت | 1100 | Yes |
| 1130 | حساب واسط تسویه بانکی | 1100 | Yes |
| 1200 | حساب‌های دریافتنی | 1000 | No |
| 1210 | مطالبات از مشتریان | 1200 | Required Customer |
| 1220 | مطالبات از پذیرندگان | 1200 | Required Merchant |
| 1230 | مطالبات از سازمان‌ها | 1200 | Required Organization |
| 1240 | مطالبات از تأمین‌کنندگان مالی | 1200 | Required FundingPartner |
| 1300 | سایر دارایی‌ها | 1000 | No |
| 1310 | پیش‌پرداخت‌ها | 1300 | Yes |
| 1320 | ذخیره کاهش ارزش مطالبات | 1300 | Yes |
| 2000 | بدهی‌ها | root | No |
| 2100 | حساب‌های پرداختنی | 2000 | No |
| 2110 | بدهی به پذیرندگان | 2100 | Required Merchant |
| 2120 | بدهی به مشتریان | 2100 | Required Customer |
| 2130 | بدهی به سازمان‌ها | 2100 | Required Organization |
| 2140 | بدهی به تأمین‌کنندگان مالی | 2100 | Required FundingPartner |
| 2200 | سایر بدهی‌ها | 2000 | No |
| 2210 | وجوه دریافتی نامشخص | 2200 | Yes |
| 2220 | کارمزد تحقق‌نیافته | 2200 | Yes |
| 2230 | حساب واسط بازپرداخت | 2200 | Yes |
| 3000 | حقوق مالکانه | root | No |
| 3100 | سرمایه | 3000 | No |
| 3110 | سرمایه پرداخت‌شده | 3100 | Yes |
| 3200 | سود و زیان انباشته | 3000 | Yes |
| 4000 | درآمدها | root | No |
| 4100 | درآمد خدمات | 4000 | No |
| 4110 | درآمد کارمزد پذیرنده | 4100 | Yes |
| 4120 | درآمد خدمات سازمانی | 4100 | Yes |
| 4130 | درآمد خدمات اعتباری | 4100 | Yes |
| 5000 | هزینه‌ها | root | No |
| 5100 | هزینه‌های مالی | 5000 | No |
| 5110 | هزینه تأمین مالی | 5100 | Yes |
| 5120 | هزینه پردازش پرداخت | 5100 | Yes |
| 5130 | هزینه خدمات اعتبارسنجی | 5100 | Yes |
| 5200 | هزینه‌های اعتباری | 5000 | No |
| 5210 | هزینه کاهش ارزش مطالبات | 5200 | Yes |
| 5220 | زیان مطالبات سوخت‌شده | 5200 | Yes |

“Yes” means a posting leaf that prohibits a party. “No” indicates a non-posting parent. Assets (1) and expenses (5) normally carry debit balances. **1320 is a credit-normal contra-asset**. Liabilities (2), equity (3) and revenue (4) are credit-normal. The signed balance is debits minus credits. Invert that sign for credit-normal presentation; never take an absolute value to hide abnormal balances.

## Database boundary

The [schema](../../backend/src/Modules/Ledger/RY.Ledger/Infrastructure/Migrations/sql/schema.sql) and [guards](../../backend/src/Modules/Ledger/RY.Ledger/Infrastructure/Migrations/sql/enforcement.sql) belong only to Ledger. Account classification, code, hierarchy, party policy and posting flags are immutable. A parent has the same class and is exactly one level above its child. A party is identified by its source and external reference, not by a copied customer profile.

Periods use nonoverlapping half-open date ranges and cannot reopen. Line numbers are unique per journal. Only drafts accept line changes. Submission and posting validate the period, active leaves, party compatibility and exact equality of positive debit and credit IRR amounts. Manual posting requires a checker distinct from creator and submitter. Cancellation and rejection are terminal. A full reversal references a posted non-reversal, preserves account, party and amount by line number and swaps sides. Only one pending or posted reversal may target an original. Both postings remain in the books.

Only finalization updates projections, in the posting transaction. Each line contributes once to the account row (`party_id IS NULL`) and, if tagged, once to a separate party position. Never add those two views together. Required-party control totals must equal the sum of party positions; optional-party totals may also include untagged movements. Reconstruct from posted lines only, under transaction advisory lock `804004`, and verify before and after repair. Historical positions use accounting dates, not the current projection.

Use separate migration and application credentials. The ordinary writer needs schema usage, sequence usage, reads and operation-specific DML, not ownership, DDL, `TRUNCATE`, trigger creation, direct balance writes or `EXECUTE` on `ledger.rebuild_balances()`. Reserve rebuild for authorized maintenance. The trigger runs with fixed search path and owner rights; these guards do not protect against a superuser or schema owner. Ledger authenticates sources and actors in the application, not from caller-provided journal fields. See [posting](financial-posting.md), [concurrency](financial-concurrency.md) and [retry semantics](financial-idempotency.md).
