# Customers

`RY.Customers` owns business profiles, onboarding, manual verification, private document metadata and content, and customer activity in `customers`. Identity owns authentication, verified mobile identifiers and sessions. Audit owns the cross-module event log. There are no foreign-schema reads, navigations or credentials in Customers.

`CustomersModule.Register(services, postgres)` registers the EF context, application services, storage and `ICustomerProvisioner`. `CustomersModule.MapEndpoints(app)` maps private endpoints in the development host only (`DevelopmentAuth:Enabled=true`). The host enforces application origin, authorization, no-store, transaction and antiforgery requirements. Use the appropriate authenticated session and `X-CSRF-TOKEN` for writes, including multipart uploads. Use synthetic data only.

## Self-service

All paths below are relative to `/api/v1/customers/me`. The customer is selected from the authenticated identity, never from an input customer ID.

| Method and suffix | Result |
| --- | --- |
| `GET` | Profile, customer number, account and KYC status, version and onboarding |
| `PUT /profile` | Validate provided fields and return updated profile |
| `GET /onboarding` | Completed and missing fields, percentage and next action |
| `GET /kyc` | Current application or `NotStarted` |
| `POST /kyc` | Open a draft or new revision |
| `PUT /kyc/draft` | Edit draft personal information using the profile fields |
| `POST /kyc/submit` | Freeze the complete draft and current document references |
| `GET /kyc/history` | Versions newest first, excluding staff-only notes |
| `GET /documents` | Current metadata for both sides, if present |
| `POST /documents` | Multipart `documentType` and one `file`; returns new version metadata |
| `GET /documents/{id}` | Private image bytes, including owned historical versions |

Example profile body for synthetic tests:

```json
{
  "firstName": "نام",
  "lastName": "آزمایشی",
  "nationalId": "0013546783",
  "birthDateJalali": "۱۳۷۰/۰۱/۰۱"
}
```

Use `birthDate` (Gregorian `YYYY-MM-DD`) **or** `birthDateJalali`, not both. Optional `email`, `postalCode`, `province`, `city`, `address` accept empty strings to clear. Omitted or null fields preserve existing data. Omit an unchanged national ID instead of resending the masked value. Send the last `version` to reject stale profile or draft writes. A draft version is the application version token, not the profile token or the revision ordinal `applicationVersion`.

## Backoffice

Paths below are relative to `/api/v1/admin`. The `Admin` policy and the relevant permissions are required. No route accepts a caller-selected reviewer or arbitrary target status.

| Routes | Permissions in addition to Admin |
| --- | --- |
| `GET /customers`, `POST /customers/search`, `GET /customers/{id}`, `GET /customers/{id}/activity`, `GET /customers/metrics` | `customers.read` |
| `POST /customers/{id}/suspend` or `/activate` | `customers.read` and `customers.suspend` or `customers.activate` |
| `GET /customers/{id}/sessions`, `POST /customers/{id}/sessions/revoke` | `customers.read` and `identity.sessions.read` or `identity.sessions.revoke` |
| `GET /kyc/applications`, `GET /kyc/applications/{id}` | `customers.kyc.read` |
| `POST /kyc/applications/{id}/assign`, `/approve`, `/reject`, `/request-changes` | `customers.kyc.read` and respectively `customers.kyc.review`, `.approve`, `.reject`, `.request_changes` |
| `GET /documents/{id}` | `customers.documents.read` |
| `POST /documents/{id}/approve`, `/reject`, `/request-replacement` | `customers.documents.read` and `customers.documents.review` |

Use `?sensitive=true` only on customer or KYC detail, with `customers.read_sensitive`. Access is audited. Administrative summaries mask mobile and national ID; the customer's own national ID is also masked. Use `POST /customers/search` for name or exact mobile searches. Mobile searches additionally require `customers.read_sensitive` and are audited without the search value. Never put personal information into a URL. GET searches use the customer number. Detail history and documents require their corresponding read permissions.

Customer and application lists return `{items,total,page,pageSize}`. Send `page` (1-based), `pageSize` (1 to 100, default 20), `status`, `kycStatus`, `search`, `from`, `to`, `sort`, `direction` (`asc` or `desc`). Gregorian dates are inclusive Tehran business dates. Customer sort keys: `createdAt`, `customerNumber`, `status`; queue: `submittedAt`, `status`, with optional `assignedReviewerId`. A unique ID breaks ties. Activity supports pagination, date range, action search and `occurredAt` sorting. Metrics count profiles, registrations since Tehran midnight, submitted or under-review customers, approved customers, and suspended accounts. KYC and suspension counts can overlap.

Actions accept `{reason,version}`. Suspension, activation, session revocation, rejection and correction require a nonblank reason. Final KYC decisions can include `internalReviewNotes`; `reason` is customer-visible for document and KYC decisions. Assignment needs no body. Refresh after each review action to get the next version. On `409` reload state and reconcile instead of automatically retrying. Validation failures use `400` with field keys, never echoed values. Foreign customer document IDs return `404`.

See [lifecycle](../architecture/customer-lifecycle.md) and [KYC](../architecture/kyc-workflow.md). Unit coverage lives in `backend/tests/RY.UnitTests/Customer*.cs`. PostgreSQL and HTTP scenarios are in `backend/tests/RY.IntegrationTests`.
