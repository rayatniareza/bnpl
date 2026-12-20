# ADR-008: Cross-Module Communication

**Status:** Accepted for RY-BNPL-001; durable delivery deferred.

**Context:** A successful local call is not a guarantee that downstream work survives a crash.

**Decision:** Use in-process public interfaces for queries and commands. Keep domain events private. When durable integration becomes necessary, publish versioned events from a transactional outbox and deduplicate through a consumer inbox. Define recovery before enabling a financial workflow.

**Considered alternatives:** Reading another schema couples releases. A broker adds infrastructure without solving the commit-to-publication gap. In-memory dispatch alone can lose events.

**Consequences:** Synchronous dependencies must remain acyclic. Consumers must tolerate duplicates, retry and replay. Reporting may lag. No distributed delivery guarantee is implied.

**Implementation references:** `backend/src/Modules`, [contract dependencies](../architecture/module-catalog.md), [future reservation flow](../architecture/overview.md#communication-and-recovery).
