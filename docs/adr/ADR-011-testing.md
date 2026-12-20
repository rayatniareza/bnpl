# ADR-011: Testing and Architecture Enforcement

**Status:** Accepted for RY-BNPL-001.

**Context:** Compilation alone cannot catch a dependency violation inside an assembly, a broken migration or a false connected state in a browser.

**Decision:** Use xUnit for unit, architecture and integration suites. Inspect actual dependencies with nonempty targets. Test migrations twice, schema ownership, API behavior and dependency failure against real PostgreSQL. Use Vitest and Testing Library for shared behavior and Playwright for four-app smoke coverage.

**Considered alternatives:** EF InMemory misses relational behavior. Browser-only tests identify symptoms too late. Review alone cannot reliably guard every module edge.

**Consequences:** Integration runs require database infrastructure and browser runs require a live stack. Report unavailable checks separately from passes. Boundary changes must update tests and the catalog together.

**Implementation references:** `backend/tests/RY.ArchitectureTests`, `backend/tests/RY.IntegrationTests`, `frontend/tests/e2e`, [testing strategy](../testing/testing-strategy.md).
