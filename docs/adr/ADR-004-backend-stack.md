# ADR-004: Backend Technology Stack

**Status:** Accepted for RY-BNPL-001.

**Context:** Financial workflows need transactional persistence, inspectable HTTP contracts and diagnosable failures on a supported runtime.

**Decision:** Use C# on .NET 10 LTS, ASP.NET Core and built-in dependency injection. Use EF Core with Npgsql, FluentValidation, Serilog, OpenTelemetry, OpenAPI and local Swagger UI. Pin the SDK and centralize package versions.

**Considered alternatives:** Handwritten database access throughout would duplicate mapping and migration work. A custom dispatcher and dependency container would add conventions without a current need.

**Consequences:** Upgrade EF and its provider together. Review generated SQL and test against PostgreSQL. Instrumentation does not itself supply a telemetry collector.

**Implementation references:** `global.json`, `Directory.Packages.props`, `backend/src/Host/RY.Api`.
