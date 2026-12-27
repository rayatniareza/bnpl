# RY-BNPL-006-008 Backend Completion Report

**Status: IN PROGRESS — do not deploy or close.** Full UI implementation and visual/browser acceptance are deferred as directed. Backend requirements remain open and the mandatory final regression has not been run after the latest code changes.

## Current implemented slices

- Orders/Payments: merchant credential lifecycle and local webhook receiver, checkout/purchase confirmation, reservation expiry/cancellation recovery, immutable payment evidence, PSP deposit, late-receipt recovery, manual unknown-outcome resolution request/worker, item-based refunds with cumulative integer allocation, and authorized cash retry using distinct payment attempts and cash holds.
- Lending/Collections/Notifications: Tehran/Jalali installment scheduling and repayment allocations, principal restoration through the Credit public contract, refunds and payable corrections, overdue collection cases/history, and local recipient-scoped inbox/read tracking.
- Settlement/Treasury/Ledger: payable claims, maker-checker payout batches, synthetic internal/external funding and allocation, durable attempt-scoped operating-cash holds, cash-hold visibility, and payment evidence applied to Ledger only in scoped workers.
- Reconciliation: bounded CSV/XLSX intake, compatibility for legacy two-column implicit-IRR CSV plus explicit three-column IRR, idempotent confirmation, six aggregate controls, Credit movement/draw/reservation integrity findings, organization/program facility position totals, and auditable discrepancy investigation/resolution which does not alter source evidence or create balancing journals.

## New additive migrations in this continuation

- Orders `20261224113352_RefundLineItems`: persist item claims so quantity and amount allocation survive retries.
- Orders `20261224123606_RefundCashAttempts`: durable cash-attempt/retry history and backfill for in-flight refunds.
- Reconciliation `20261224121645_StatementDiscrepancyCases`: discrepancy cases and append-only investigation/resolution action history.
- Payments `20261224125959_ManualPaymentResolution`: ordered provider-attempt history and persisted manual outcome requests.

Migration history count assertions are updated to Orders 5, Payments 3, Reconciliation 2. Focused integration tests migrated isolated PostgreSQL successfully. The original database/volume was not targeted.

## Focused evidence since the previous checkpoint

- Release build: passed with 0 warnings and 0 errors after the latest implementation slice.
- Item refund integration: 1/1 passed; three-unit line with a one-rial discount returns 39,999,999 then 80,000,000 IRR, rejects the fourth unit, reverses commission cumulatively, restores principal once and consumes the matching cash hold.
- Reconciliation golden-path integration: 2/2 passed for settled and unsettled variants; unsupported USD statement currency is rejected, a mismatch is investigated/resolved with two audit-history actions, original discrepancy status remains unchanged, and the 120m IRR golden-cycle financial controls still pass.
- Cash retry integration: 2/2 passed for success and terminal failure variants; failure preserves payable and releases only the failed attempt hold; authorized retry creates a distinct Payment intent and hold and completes exactly once.
- Unknown payment resolution integration: 1/1 passed; resolution request is persisted before worker execution, duplicate request replays, conflicting outcome is rejected, worker emits `RY-OPS` evidence, and purchase confirmation then commits once.
- Combined focused integration selection: 7/7 passed for refund retry, item refunds, unknown-outcome recovery and the golden settlement workflow. After adding the Credit reconciliation snapshot, the two golden settlement variants passed again (2/2). Separate reconciliation workbook unit test: 2/2 passed. Release build passed with 0 warnings/errors.
- Before these changes the last complete check had architecture 7/7, PostgreSQL integration 102/102, unit 152/152 and frontend checks passed; its Playwright stage could not launch 46 tests because pinned Chromium was absent. Those counts are historical only, not the final gate.
- Post-addendum locked .NET restore succeeded. The unfiltered Release backend rerun passed architecture 7/7, PostgreSQL integration 105/105 and unit 152/152: **264 passed, 0 failed, 0 skipped**, with no backend filter. This is a checkpoint, not the final gate after all acceptance gaps are closed.
- Subsequent focused checks verified a shared-program reservation race (two persisted facilities; 490,000,000 IRR reserved at both organization and program scope), a late provider receipt superseding a queued conflicting resolution (one consumption and one journal), and legacy statement compatibility (workbook/reconciliation unit tests 3/3). The existing isolated Compose stack was healthy, configuration and `git diff --check` passed, and all four frontend builds, TypeScript and lint passed. No browser tests ran for this checkpoint; they are deferred by the addendum.

## Unresolved acceptance and blockers

1. **Collections-to-Credit restriction policy:** existing docs/contracts do not define a delinquency threshold, scope/amount to block, authorization/maker-checker path, or safe release conditions. Collections must not mutate Credit private persistence. A Credit-owned public contract and approved policy are still required; no policy has been invented.
2. **Organization and transaction-level reconciliation:** Reconciliation returns Credit's transaction movement/draw/reservation integrity findings and organization/program aggregates. A separate PostgreSQL race verifies the Credit contract with two organization-scoped facilities and synthetic eligibility facts. The integrated HTTP golden path does not yet include organization-scoped purchases, and the report does not claim a one-to-one mapping between Credit movements and Ledger journals.
3. **Additional recovery matrix:** worker interruption/restart, late/conflicting receipts after manual resolution, and concurrent competitors across payout/refund/funding/manual posting still need explicit automated PostgreSQL coverage for the full addendum matrix.
4. **Full final regression:** the locked .NET restore and unfiltered Release test run passed at this checkpoint. The final gate must still be run after remaining implementation and acceptance tests, including a clean build, isolated Compose health, frontend compatibility and `git diff --check`.
5. The environment is macOS despite earlier task wording about Windows. No Windows execution evidence is claimed.

## Deferred UI scope

Gateway, Merchant Portal, Customer Portal and Backoffice full UI work; responsive/visual/accessibility polish; complete Playwright acceptance; four-app demo and screenshots are deferred. Preserve all existing frontend source, dependencies and browser tests. No external financial provider, callback destination or messaging service was contacted.
