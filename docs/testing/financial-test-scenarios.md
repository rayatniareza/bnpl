# Financial verification

Use `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` with the development stack running. Testcontainers provides real PostgreSQL. Do not use the development database for fault triggers, concurrency loads or benchmark fixtures.

| Source | Evidence |
|---|---|
| `LedgerDomainTests.cs` | Structural accounting checks, checked arithmetic, normal sides and workflow guards |
| `LedgerScenarios.cs` | A through G and J: 1 billion IRR capital, 500 million funding, split purchase, clearing, merchant settlement, three repayments, illustrative fee recognition and exact trial balance |
| `LedgerRecovery.cs` | H and I: reverse an isolated party posting, replay an unacknowledged committed outcome, inject statement and deferred failures |
| `LedgerConcurrency.cs` | Independent PostgreSQL sessions queued behind an advisory lock; wait for measured lock contention, release together and assert committed facts and balances |
| `LedgerGenerated.cs` | Deterministic generated postings, reconstruction, reversal, and a separate 1,000-journal run with timed reports and query plans |
| `LedgerSqlTests.cs` | Restricted writer and direct SQL checks, including invalid finalization and posted immutability |
| `frontend/tests/e2e/finance.spec.ts` | A through F: two operators, balanced/invalid drafts, reversal, closure, Excel comparison and integrity before/after restart |

The Chrome journey deliberately reserves an unused one-day historical period and synthetic posting leaves. It leaves reviewed records and a reversing pair with zero net position. It does not erase the audit trail or post to existing operational leaves. `PLAYWRIGHT_CHANNEL=chrome pnpm e2e finance.spec.ts` runs that journey alone. The fixture restarts the local API; avoid concurrent browser runs. The suite captures four finance screenshots under `artifacts/screenshots/RY-BNPL-004/` and records PostgreSQL timings and plans in the integration TRX.
