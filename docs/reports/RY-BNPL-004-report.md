# RY-BNPL-004: Engineering report

## Delivery and evidence

Implemented the [Ledger module](../modules/ledger.md) and Persian Backoffice finance workflows. Local acceptance command `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` passed in **one uninterrupted execution** on 2026-12-20. Counts below are from that execution only. Locked restore, neutral module generation, Release build (zero warnings/errors), strict TypeScript, ESLint and all four production builds passed.

| Suite | Passed | Failed | Skipped |
|---|---:|---:|---:|
| Backend unit | 131 | 0 | 0 |
| Architecture | 6 | 0 | 0 |
| PostgreSQL and API | 53 | 0 | 0 |
| Frontend unit | 79 | 0 | 0 |
| Chrome Playwright | 40 | 0 | 0 |
| Total | **309** | **0** | **0** |

The 40 browser tests include the six-step finance journey and 39 prior workflows or regression cases. Integration evidence: `backend/tests/RY.IntegrationTests/TestResults/_users-MBP_2026-12-20_22_28_34_net10.0.trx`. TRX files and PNGs are ignored local artifacts.

## Baseline and repairs

Phase 003 combined focused reruns. This phase checked Docker memory/CPU, PostgreSQL fixture lifecycle and browser state. Test initialization now checks writable PostgreSQL. Each scenario clears its own connection pool and drops only its generated Testcontainers database. The previous database timeout was not isolated to one definitive cause. A baseline HTTP 429 was reproducible when several operators shared loopback traffic. Authenticated read/write limits now partition by verified identity and method class, anonymous limits by IP. Dedicated credential limits remain. The stabilized pre-Ledger run passed 244 tests uninterrupted.

During integration a reversal discrepancy UNION needed explicit UUID types. Fifty queued writers exceeded the default 30-second query budget; only lock acquisition now allows up to 55 seconds, still bounded by the ambient transaction deadline. No automatic financial retry was added. Browser tabs pause during deliberate API downtime and revalidate the records after readiness. A previous full attempt found ambiguous dashboard text; an exact original-label selector retained the URL assertion. The complete gate was rerun from the start. Docker initially timed out replacing a frontend container; `docker compose up -d --wait` recovered without resetting volumes.

## Accounting architecture

The development migration `20261220133000_InitialLedger` uses embedded SQL under `Infrastructure/Migrations/sql`. It applied alongside five existing module histories and `docker compose run --rm --no-deps migrate` completed again. Immediately after migration the database contained 40 chart definitions, zero journals and zero balance rows. No opening balance or accounting period was seeded. A post-test query showed one Ledger history row, zero nonzero projected positions and a valid latest integrity run. Browser fixtures retain synthetic history, not operational balances.

Only positive IRR posting magnitudes are accepted, with explicit debit or credit. Checked `Money` values and PostgreSQL bigint lines feed wider exact numeric totals. Party lines contribute once to the GL and separately to party positions. PostgreSQL keys, checks, range exclusion, transition and immutability triggers protect balanced finalization, prohibit late line insertion and enforce reversal uniqueness. Database-triggered projections follow successful posting. These controls are not protection against the database owner or superuser.

The transaction includes the journal, references, outcome, projections and audit. PostgreSQL advisory lock 804004 serializes competing mutations across processes. The unique trusted source, operation and retry key bind a command fingerprint to its committed result. Posted source-event uniqueness is separate. On ambiguous acknowledgement reconcile or replay the identical command, not a new business event. Correlation is diagnostic only. See [ADR 014](../adr/ADR-014-ledger-posting.md), [concurrency](../architecture/financial-concurrency.md) and [posting](../architecture/financial-posting.md).

Manual approval requires a different identity even for a SuperAdmin. Rejections preserve the reviewed record. A full reversal swaps the original lines in a new journal; the original stays Posted. No partial reversal, reversal of reversal, cash refund or retrospective rewrite. Periods use inclusive starts and exclusive ends; closing checks integrity under the posting lock. No reopening or automatic year-end entries.

## Synthetic financial cycle

The isolated A-G/J test asserted nine distinct source references. Capital and funding were followed by a 120,000,000 IRR split purchase, PSP clearing, a 114,000,000 IRR payable settlement, three separate 30,000,000 IRR repayments and illustrative recognition of 6,000,000 IRR. Historical customer receivable after one repayment was 60,000,000 IRR. The bank statement from settlement opened at 1,530,000,000 IRR.

| Account | Closing debit IRR | Closing credit IRR |
|---|---:|---:|
| 1110 Operating bank | 1,506,000,000 | 0 |
| 1120 PSP clearing | 0 | 0 |
| 1210 Customer receivable | 0 | 0 |
| 2110 Merchant payable | 0 | 0 |
| 2140 Funding partner payable | 0 | 500,000,000 |
| 2220 Deferred commission | 0 | 0 |
| 3110 Paid-in capital | 0 | 1,000,000,000 |
| 4110 Illustrative commission revenue | 0 | 6,000,000 |
| Closing totals | **1,506,000,000** | **1,506,000,000** |
| Period movements | **1,860,000,000** | **1,860,000,000** |

Trial difference: **0 IRR**. H and I separately verified reversal offsets for both GL and party positions, rejection of duplicate reversal and deterministic replay after lost acknowledgement. These examples do not represent actual business activity or approved accounting treatment.

## Concurrency and recovery

Fifty identical commands produced one 21 IRR posting. Fifty distinct commands against the same pair produced 50 journals, 100 lines and opposite 1,275 IRR positions. Ten simultaneous first-party postings produced one 55 IRR party position. Contending reversals and two approvals each produced one effective posting. A changed amount on the same key conflicted. Closing and suspension races produced valid serialized outcomes. Deterministic generated postings verified order-independent totals and reconstruction.

Isolated database fault triggers on header, line, projection, audit and deferred commit paths verified rollback and key reuse. Lost acknowledgement was simulated after durable commit and verified by replay, not by interrupting a real bank transfer. The browser test checked stored journal details and positions across API restart. See [scenario index](../testing/financial-test-scenarios.md).

## Performance

The final integration TRX measured 1,000 journals in 89.179 seconds, **11.21 journals/s**. Register page: 35.30 ms; GL page: 25.23 ms; party statement: 11.34 ms; trial balance: 10.81 ms. These are individual local observations, not latency percentiles or capacity promises. Query plans used account-code, journal-number, posted-time, source-event, idempotency, account-line and reversal indexes. A single-period LIMIT query chose a sequential scan on the small fixture. Serialized writes are a deliberate throughput constraint. Reassess with production-like distributions before changing lock granularity.

## Runtime and walkthrough

Verified HTTP 200 after restarts: [Customer](http://localhost:5173/login), [Merchant](http://localhost:5174/login), [Gateway](http://localhost:5175/checkout/invalid), [Backoffice Finance](http://localhost:5176/finance), [API](http://localhost:8080/api/v1/system/info), [Swagger](http://localhost:8080/swagger/index.html) and [readiness](http://localhost:8080/health/ready). Services were left running.

1. Use `./scripts/create-dev-admin.sh ry.owner` if needed. Enter a unique temporary password locally. The command provisions development roles without resetting an existing administrator. Sign in and complete any required password change.
2. In Backoffice Users create two distinct operators, one Accountant and one FinancialApprover. Use independent temporary credentials and separate browser profiles, rotating passwords at first login. Use a FinanceManager or the local administrator for configuration and verification. See the [permission matrix](../architecture/financial-periods.md).
3. Open an unused period and create two isolated synthetic posting leaves with no party requirement. Use a date inside that period. Do not edit operational accounts for a demonstration.
4. As Accountant enter equal positive debit and credit amounts, save and submit. Confirm balances are unchanged. As FinancialApprover review and approve; inspect both the GL and trial balance. Test rejection of an unbalanced draft separately.
5. Request a full reversal with a reason. Have the other operator approve. Verify both documents remain and the two synthetic positions net to zero. Export the GL workbook and inspect the labeled IRR and Toman columns.
6. Run integrity verification. Close only the dedicated demonstration period after review. Do not attempt to reopen it. The automated equivalent is `PLAYWRIGHT_CHANNEL=chrome pnpm e2e finance.spec.ts`.

Screenshots in `artifacts/screenshots/RY-BNPL-004/`: `voucher.png`, `posted.png`, `trial.png`, `integrity.png`.

## Remaining work outside this phase

The engine is ready for owner review before Phase 005. The chart, contra account selection and fee recognition examples need financial approval. Production requires least-privilege database roles separate from migrations, privileged recovery controls, backup restoration exercises, independent security and accounting review, representative load testing and verified legal reporting policy. Reports cap full exports at 10,000 rows. Trusted source calls are in-process only and cannot be invoked directly in an HTTP context. No underwriting, credit allocation, FX, provider settlement, real customer repayment, bank movement or automated revenue recognition was implemented. Phase 005 has not started.
