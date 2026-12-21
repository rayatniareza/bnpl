# RY-BNPL-005: Credit, risk and product engine

Phase 005 adds development-only product versioning, a deterministic risk recommendation, individual and corporate credit applications, administrative decisions, and operational credit facilities. It also establishes trusted reservation, capture and principal-restoration contracts for later orchestration. Credit capacity is neither outstanding contractual debt nor an accounting balance.

Acceptance requires persisted and authorized Customer App and Backoffice flows, real PostgreSQL concurrency and recovery tests, exact synthetic scenarios, a verified unchanged Ledger, and an uninterrupted `PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh` run. See the [engineering report](../reports/RY-BNPL-005-report.md) for execution evidence and limitations.

No live underwriting, external credit bureau, payment processing, settlement or contractual installment generation. A product preview is illustrative, and a development approval is not a real financing agreement. Phase 006 is not authorized by this task.
