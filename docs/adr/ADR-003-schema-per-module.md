# ADR-003: PostgreSQL Schema per Module

**Status:** Accepted for RY-BNPL-001.

**Context:** Independent models must evolve in one PostgreSQL database without a global business context.

**Decision:** Give each implemented module a schema, EF context, migrations and schema-local history. Reference outsiders by ID through contracts. Run development migrations explicitly, not on normal API startup.

**Considered alternatives:** One shared context encourages foreign navigation properties. A database per module adds operational and consistency costs before isolation needs justify them.

**Consequences:** Review changes per owner and test migration replay. Shared credentials can still cross schemas; namespace isolation alone is not authorization. Build reporting projections instead of cross-module joins.

**Implementation references:** `IdentityDbContext`, `CustomersDbContext`, `./scripts/migrate.sh`, [persistence conventions](../architecture/overview.md#persistence-conventions).
