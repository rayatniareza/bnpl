# RY-QA-CRM-003: Ticket Engine Workstation QA

**Exact checkpoint:** `7b434ac93036b00cf2c3db8bc75ba49f571b2c7b`. This checkpoint identifies the CRM-003 candidate under test; record `git rev-parse HEAD` and `git status --short --branch` before each run and verify the candidate contents match the checkpoint. Do not silently substitute another or uncommitted candidate. Record SDK and PostgreSQL versions and effective fixture configuration. Test CRM-002 independently at its own checkpoint. Do not treat either result as verification of the preserved MVP baseline.

Use the company QA workstation, pinned .NET 10 SDK and pnpm, Docker/Testcontainers with repository PostgreSQL fixtures, and synthetic accounts, principals and providers only. Verify both fresh migration and upgrade from the CRM-002 checkpoint's isolated database. Review generated SQL before applying it, confirm only `crm` is affected, capture before/after migration history and scope, and check running migration twice does not duplicate catalogs. Never run against production or shared environments.

```bash
dotnet build backend/RY.slnx -m:2 -p:RestoreLockedMode=true
dotnet test backend/tests/RY.UnitTests --filter 'FullyQualifiedName~CrmTicket|FullyQualifiedName~CrmCustomer360Tests'
dotnet test backend/tests/RY.ArchitectureTests --filter 'FullyQualifiedName~Boundaries'
dotnet test backend/tests/RY.IntegrationTests --filter 'FullyQualifiedName~Crm_|FullyQualifiedName~Migrations|FullyQualifiedName~Api_serves_safe_metadata_health_registry_and_docs'
pnpm exec vitest run --config frontend/vitest.config.ts frontend/apps/backoffice/src/Customer360.test.tsx
pnpm typecheck
```

| Verification | Required result |
|---|---|
| Persist and reload | Seed categories once; create, classify, claim, reply, add a note, resolve with public outcome and explicitly close. Reload after restart and verify stable reference, UTC order and preserved histories. Category deactivation preserves history and rejects new intake. |
| Invalid state and validation | Reject malformed bodies/keys, unsupported action/reference, unverified customer, unassigned start, missing resolution data and edits to terminal tickets. No side effects on failed operations. |
| Scope and authorization | Use separate customer UUIDs, lookup-only staff, ticket worker, scoped supervisor, and non-ready/suspended/unprovisioned destinations. Verify grants, scope and custody apply before listing, counting, reading or transferring; root cannot bypass customer scope. Verify origin, CSRF, Customer scheme denial and unchanged owner privileges. |
| Concurrency and duplicate attempts | Simultaneously claim one ticket with distinct eligible operators and separately mutate status at one version; only the winner commits. Replays with exact key/payload preserve one outcome; changed payload and stale versions conflict. Repeat after role revocation. Force Audit failure and confirm ticket, history and receipt roll back. |
| Confidentiality and integrity | Notes do not appear in public responses or customer-safe DTOs. Read-status/assignment results and general audit omit note content. Verify mask and custody in Customer 360, no missing-info placeholders, and compare populated owner financial fixtures before and after ticket changes. |

Capture command, exit result, exact SHA, scenario inputs using synthetic identifiers, expected vs actual, sanitized TRX/console and screenshot references, DB and Audit evidence and all deferred/skipped cases. No acceptance with unresolved authorization, cross-customer, note leakage, persistence, audit atomicity, or financial-integrity failures. Do not infer completion of full regression from filtered runs.
