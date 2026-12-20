# Authorization

## Request boundaries

The host selects exactly one context by route and checks its configured browser origin, including GETs. Browser ports do not isolate cookies. `Customer` and `Admin` use independent ASP.NET Core cookie handlers and protected tickets. Names are `ry.customer` and `ry.admin` locally; outside development the scheme configuration enforces Secure and a `__Host-` prefix. Both are HttpOnly, SameSite=Lax, host-only and scoped to `/`. Development HTTP is for local use only. The host does not expose these private endpoints outside explicitly enabled development mode.

For each mutation obtain `GET /api/v1/auth/{customer|admin}/csrf` in the matching browser context. Send its `token` as `X-CSRF-TOKEN` with credentials and the matching origin. Fetch a new token after authentication transitions. Anonymous OTP and login requests still require antiforgery protection. Authentication failures are 401 and permission failures 403, not browser redirects. API errors use Problem Details with `code` and `traceId`.

The ticket carries the identity ID and session ID, not an authoritative permission list. Validation checks the session owner, scheme, account type, suspension, revocation, idle deadline and absolute expiry. Last activity writes are coalesced for 15 seconds. The absolute deadline never slides. Current permissions are rebuilt from stored role memberships and the known catalog. Logging in rotates the existing local session for that scheme only. Password changes, suspension, role assignment and role edits revoke affected sessions. Expired and revoked sessions fail closed.

## Policies

`Customer` requires a live customer session. The customer identity GUID is not a customer profile GUID. Resolve the profile by the authenticated identity, then enforce resource ownership within Customers. Never trust a profile ID or permission sent by a client. `ICustomerAccess` lets Customers synchronize suspension and revoke or inspect customer sessions without using Identity tables.

`AdminSession` permits inspection of the current identity, logout and password change before a mandatory password reset. `Admin` and every named permission additionally require a completed password change. Permission checks use the `permission` claim, not role names or UI visibility. `ClaimTypes.NameIdentifier` identifies the actor and `sid` identifies the session. A customer never receives an administrative grant.

| Development role | Grants |
| --- | --- |
| SuperAdmin | Entire catalog |
| Administrator | Entire catalog except role creation, role editing and sensitive audit detail |
| CustomerSupport | Customer and KYC read only, no sensitive read or review |
| KycReviewer | Customer read, sensitive read, document and KYC read/review/decisions |
| OperationsOfficer | Customer read, suspension, activation and session management |
| Auditor | Customer, KYC and audit read without sensitive detail |

`RY.Identity.Domain.Permissions` is the canonical code and Persian label/description catalog. Roles grant the union of their permissions; unknown codes are denied. System roles are immutable through the API. A caller cannot grant permissions they lack, edit a role they hold, change their own roles or suspend themselves. Only a SuperAdmin may delegate SuperAdmin. A serialized active-root count protects the last active SuperAdmin from suspension or demotion. Stale versions return 409. Resource-specific controls such as assigned KYC reviewer and document access remain with their owning module.

## Directory API

All paths below are relative to `/api/v1/admin`. Multiple permissions in a row are cumulative. GET lists return `{items,total,page,pageSize}` with `page` starting at 1, `pageSize` up to 100, optional `search`, `sort` and `direction=asc|desc`. Users support `username`, `displayName`, `createdAt` and a `suspended` filter. Roles sort by `name`.

| Operation | Required permissions |
| --- | --- |
| GET `/users` or `/users/{id}` | `identity.users.read` |
| POST `/users` with username, displayName, temporary password and role names | `identity.users.create`, `identity.roles.assign` |
| PUT `/users/{id}` with displayName and version | `identity.users.update` |
| PUT `/users/{id}/roles` with roles and version | `identity.users.manage_roles`, `identity.roles.assign` |
| POST `/users/{id}/suspend` or `/activate` with reason and version | `identity.users.suspend` or `identity.users.activate` respectively |
| GET `/users/{id}/sessions`, POST `/users/{id}/sessions/revoke` | `identity.users.read` and `identity.sessions.read` or `identity.sessions.revoke` respectively |
| GET `/roles`, `/permissions` or `/permissions?details=true` | `identity.roles.read` |
| POST `/roles` with name and permissions | `identity.roles.create` |
| PUT `/roles/{id}` with name, permissions and version | `identity.roles.update` |

Authentication, provisioning, session revocation and directory mutations write through `IAuditWriter` in the host transaction. Never place passwords, OTPs, cookies, mobile numbers or free-text reasons in audit codes or logs. See [Identity](../modules/identity.md) for local operation and limits.
