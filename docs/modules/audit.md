# Audit

Audit owns `audit.events` and `audit.migration_history`. Identity and Customers call `RY.Audit.Contracts.IAuditWriter.WriteAsync`; they do not query or modify this schema. Audit has no dependency on either module.

## Recording an event

Pass the module, action, target type and target UUID. Outcome defaults to `Success`. Use fixed machine codes for outcome and optional reason, never user-entered messages. Codes start with an ASCII letter and contain only ASCII letters, periods, underscores and hyphens (96 characters maximum). This format check is not a substitute for using constants. Never pass credentials, OTPs, tokens, national identifiers, document content, filenames, URLs or request bodies.

The writer obtains UTC time from `TimeProvider`, prefers the authenticated identity ID and accepts an actor ID for flows such as initial sign-in. It distinguishes customer, admin, anonymous and non-HTTP system activity. The host response correlation UUID links events to logs; absent a valid ID the writer creates one. The current activity supplies the optional trace ID. The only request metadata retained is an allowlisted HTTP method.

## Consistency and integrity

The host opens an async-flowing, read-committed `TransactionScope` before authentication and buffers private responses until completion. Each module saves through its own EF context, sequentially using the same Npgsql connection settings and ambient transaction. Await the audit call before returning. Do not catch a failed audit write and return a normal result. An exception or a 5xx response rolls back the transaction. Expected denials below 500 can commit security events and failed-attempt counters, so check business preconditions before persisting changes. Administrative CLI mutations also require the host transaction wrapper.

There is no update or delete API. Events expose no public setters, reads are untracked, and both synchronous and asynchronous EF saves reject modifications and deletions. This is application-level append-only behavior, not protection against a database owner. Separate migration credentials from runtime access, restrict runtime access to select/insert, and protect backups and retention procedures before deployment.

## Read API

Both endpoints require the admin session policy and `audit.read`. Use the configured backoffice origin. Do not include personal data in query strings.

- `GET /api/v1/admin/audit-events` returns `{items,total,page,pageSize}`. Pages start at 1 (maximum 1,000,000); default size is 20, maximum 100. `total` counts filtered matches before paging.
- `GET /api/v1/admin/audit-events/{eventId}` returns one item or `404 audit.not_found`. Only this endpoint can include `traceId` and `sanitizedMetadata.requestMethod`, and only with `audit.read_sensitive`. Otherwise these fields are null.

Items contain `id`, `occurredAt`, `actorType`, nullable `actorId`, `module`, `action`, `targetType`, `targetId`, `outcome`, nullable `reasonCode` and `correlationId`. `search` matches a UUID exactly against event, actor, target or correlation IDs, or a case-insensitive substring of module, action, actor type, target type or outcome. Exact filters are `module`, `action`, `actorType`, `actorId`, `targetType`, `targetId`, `outcome` and `correlationId`. Filters intersect. Limit text to 96 characters.

Send ISO 8601 instants for inclusive `from` and exclusive `to`. For a Tehran business day, convert local midnight and the following midnight to UTC. `sort` accepts `occurredAt` (default), `action`, `module` or `outcome`; `direction` accepts `desc` (default) or `asc`. Event UUID breaks ties. New inserts can shift offset pages between requests. Invalid query bounds or sort options return `400 audit.invalid_query`.

`backend/tests/RY.UnitTests/AuditTests.cs` covers code restrictions, disclosure rules, append-only enforcement, filter intersections, range boundaries and stable sorting.
