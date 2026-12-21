# ADR 014: Immutable journals and serialized posting

**Status:** Accepted for Phase 004.

**Context:** Multiple API instances must agree on duplicates, reversal claims, mutable account eligibility and period closure.

**Decision:** Use one module-owned posting path, explicit PostgreSQL transactions, a transaction advisory lock, constrained journal transitions and derived balance projections. Use shared IRR Money for lines and exact wider database totals for aggregates. Integrate through contracts and Audit in the same commit.

**Considered alternatives:** Application-only checks do not protect direct SQL. Process locks do not coordinate replicas. Partitioned account locks introduce difficult ordering across period close, rebuild and first-time party positions. Asynchronous projections cannot guarantee read-after-commit balances.

**Consequences:** Writes queue at a database-wide ledger lock. Measure before sharding locks. Reversals preserve both sides of the history. Human-readable journal numbers may have gaps. Production approval of accounting policy is separate from verifying the engine.

**References:** `RY.Ledger/Contracts`, `Infrastructure/Migrations/sql`, [posting](../architecture/financial-posting.md), [concurrency](../architecture/financial-concurrency.md).
