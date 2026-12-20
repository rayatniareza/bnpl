# ADR-002: Clean Architecture and Dependency Direction

**Status:** Accepted for RY-BNPL-001.

**Context:** Independent business rules must survive changes in HTTP and storage without an empty project per layer.

**Decision:** Use one assembly per representative module with internal layers. Presentation calls application features, application depends on domain, and infrastructure implements inward-facing ports. Publish only registration and contracts. Keep the kernel free of framework and module dependencies.

**Considered alternatives:** Separate layer assemblies give stronger compiler checks but multiply projects. Endpoint-to-DbContext handlers bypass application boundaries.

**Consequences:** `internal` protects assembly boundaries, not layers. Enforce namespace dependencies and acyclicity in tests. Review public surfaces when adding a feature.

**Implementation references:** `backend/src/Modules/Identity/RY.Identity`, `backend/src/Modules/Customers/RY.Customers`, `backend/tests/RY.ArchitectureTests`.
