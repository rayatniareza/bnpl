# ADR-012: Single-Brand Business Architecture

**Status:** Accepted for RY-BNPL-001.

**Context:** One company operates RY. A person may be a consumer, an employee and a merchant representative. Multiple funding partners do not imply multiple platform operators.

**Decision:** Model merchants, organizations, employment, delegation and funding agreements as explicit business relationships. In future workflows verify the caller's permission and current relationship to the requested resource. Scope list queries and writes server-side. Share one RY identity and design system.

**Considered alternatives:** Generic tenant middleware, per-company databases and white-label deployments model the wrong boundary. A global role alone cannot establish access to a specific branch.

**Consequences:** No ambient tenant ID or per-tenant branding. Test denied cross-organization access, expired membership and multiple valid relationships before exposing business records. Revisit only if the operator model changes.

**Implementation references:** `frontend/packages/design-tokens`, `frontend/apps`, [Identity, Merchants and Organizations boundaries](../architecture/module-catalog.md).
