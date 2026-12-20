# ADR-009: API Response and Error Conventions

**Status:** Accepted for RY-BNPL-001.

**Context:** Four callers need to distinguish unavailable dependencies, rejected input and unexpected failures without parsing localized strings.

**Decision:** Version application endpoints under `/api/v1/`. Keep probes outside that prefix. Use normal success DTOs and HTTP status codes. Centralize API failures as RFC 9457 Problem Details with a stable `code`, `traceId` and field errors when applicable. Distinguish invalid requests (400), unauthenticated (401), forbidden (403), missing (404), conflicts (409), rate limits (429), unexpected failures (500) and unavailable dependencies (503).

**Considered alternatives:** Returning 200 with a failure flag misleads HTTP clients. Raw exceptions leak internals and couple the UI to server wording.

**Consequences:** Document non-success responses in OpenAPI. Clients localize by code, distinguish transport failures and never blindly retry financial writes. Keep secrets and stack traces out of responses.

**Implementation references:** `backend/src/Host/RY.Api`, `frontend/packages/api-client`, `/swagger`, `/health/ready`.
