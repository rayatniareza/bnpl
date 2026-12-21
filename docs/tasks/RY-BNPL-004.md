# RY-BNPL-004: Financial core and double-entry ledger

Phase 004 establishes the only financial posting authority. Scope covers hierarchical IRR accounts, opaque financial parties, effective accounting periods, manual maker-checker workflows, idempotent internal postings, full reversals, exact reporting, exports, integrity verification and controlled projection recovery. Backoffice is the only browser application with financial administration routes.

Acceptance requires real PostgreSQL constraints, concurrency and rollback tests, exact synthetic accounting scenarios, a bounded benchmark, Playwright finance workflows and a single passing uninterrupted `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh`. Focused reruns alone are not acceptance. See the [engineering report](../reports/RY-BNPL-004-report.md).

No real credit, orders, receipts, external transfers, refunds, collections, automated recognition, FX or certification. Do not start Phase 005 without owner approval.
