# ADR-010: Security and Authentication Foundation

**Status:** Accepted baseline; authentication planned for RY-BNPL-002.

**Context:** Multiple browser surfaces will handle sensitive data. Today there is no authenticated business workflow. A development login bypass would be a production risk.

**Decision:** No mock login. Restrict CORS to configured origins, validate configuration, bound requests, redact secrets and limit diagnostics to development. Require HTTPS in deployment. Never cache private financial responses or trust a client-supplied return URL.

For 002 prefer ASP.NET Core Identity with same-origin API routing per app and host-only `Secure`, `HttpOnly`, `SameSite=Lax` session cookies. Avoid broad domain cookies and browser storage of bearer secrets. Require framework antiforgery tokens in a custom header for unsafe browser requests and validate origins. CORS and SameSite alone are insufficient. Keep GET requests free of mutations.

**Considered alternatives:** Browser-persisted bearer tokens increase exposure to script compromise. Sharing a parent-domain session expands trust across applications.

**Consequences:** Plan server-side revocation, session renewal after login or privilege change, idle and absolute expiry, logout invalidation and protected shared framework keys across replicas. Check authorization per resource. Gateway returns must not depend on third-party cookie availability.

**Implementation references:** `backend/src/Host/RY.Api`, `backend/src/Modules/Identity`, `frontend/packages/api-client`, [task boundaries](../tasks/roadmap.md).
