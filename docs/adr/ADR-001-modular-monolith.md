# ADR-001: Modular Monolith

**Status:** Accepted for RY-BNPL-001.

**Context:** RY has 18 distinct business boundaries but no evidence that any requires independent scaling or deployment.

**Decision:** Deploy one ASP.NET Core API. Register modules explicitly, distinguish implemented foundations from planned modules and keep each owner's model private. Introduce a process boundary only for a demonstrated operational need.

**Considered alternatives:** Microservices require network failure handling and coordinated operations now. A single shared business model makes ownership and later extraction ambiguous.

**Consequences:** Calls stay local and deployment is simple. Modules share a failure domain and release cadence. Extraction still requires contract, data migration and recovery work.

**Implementation references:** `backend/src/Host/RY.Api`, `backend/src/Modules`, [module catalog](../architecture/module-catalog.md).
