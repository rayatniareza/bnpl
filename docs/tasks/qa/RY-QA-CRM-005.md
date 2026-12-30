# RY-QA-CRM-005: Customer Support Center QA

**Required Git commit:** `c6489b5ba1fddb7cad127e44d63bb80dea274e8f`. Status: committed candidate, workstation execution deferred; not accepted. Verify `git rev-parse HEAD`, clean `git status --short --branch`, tool versions and effective fixture configuration before execution. Use synthetic setup only; no real customer data, production/shared service, or external identity provider. See the [Release 1 QA index](RY-QA-CRM-R1.md).

## Synthetic setup and isolation

Use the repository-pinned toolchain and a disposable database/Testcontainers. Apply the existing migration chain on a fresh isolated database and separately validate the candidate against the CRM-004 schema. CRM-005 adds no migration. Confirm the CRM migration history is unchanged on upgrade and that a repeated migration does not duplicate seed data.

Use deterministic synthetic fixtures with two approved/verified customers and one non-approved customer, distinct persisted tickets/messages, and synthetic authenticated Customer session states. Record fixture IDs and approved-verification fixture provenance, never secrets. Reset to the same seed between scenario groups. Do not use a client-supplied verification flag or interpret development approval as external verification or credit eligibility.

## Repository checks

Run the following on the workstation, not during the handoff:

```bash
dotnet build backend/RY.slnx -m:2 -p:RestoreLockedMode=true
dotnet test backend/tests/RY.UnitTests --filter 'FullyQualifiedName~CrmTicket|FullyQualifiedName~CrmWorkspace|FullyQualifiedName~CrmCustomer360'
dotnet test backend/tests/RY.ArchitectureTests --filter 'FullyQualifiedName~Boundaries'
dotnet test backend/tests/RY.IntegrationTests --filter 'FullyQualifiedName~Customer_support'
pnpm exec vitest run --maxWorkers=1 --testTimeout=20000 --config frontend/vitest.config.ts frontend/apps/customer/src/Support.test.tsx
pnpm exec vitest run --maxWorkers=1 --config frontend/vitest.config.ts frontend/apps/customer/src/customer.test.tsx -t 'opens support from Profile'
pnpm typecheck
```

For live browser acceptance, start the isolated loopback Customer, Backoffice and API stack with repository tooling. Export the three separate authenticated storage-state files as `RY_CRM005_CUSTOMER_STATE`, `RY_CRM005_FOREIGN_CUSTOMER_STATE`, and `RY_CRM005_AGENT_STATE` (absolute paths outside the repository). Both customers require approved synthetic verification; the agent needs the owner customer's configured scope and ticket read, claim, manage, reply, internal-write, resolve and close grants. Never retain credential state in artifacts.

```bash
RY_CRM005_E2E=isolated-local-synthetic pnpm exec playwright test -c frontend/playwright.config.ts frontend/tests/e2e/crm005.spec.ts
```

## Required acceptance evidence

| Area | Deterministic check and expected evidence |
|---|---|
| Routes and authentication | Verify `/profile/support`, `/profile/support/new`, and `/profile/support/:id` through authenticated navigation and direct links. Unauthenticated deep links follow the existing login flow; protected data is not fetched before authentication. Confirm no bottom-nav addition. |
| Scope and verification | Own list/detail/create/reply succeed only for authenticated synthetic customer scope; foreign and missing ticket IDs are indistinguishable. Approved verification is resolved server-side. Non-approved, missing or malformed eligibility never creates a ticket and does not enumerate customer data. Caller-supplied IDs/verification/author fields cannot grant scope. |
| Public-only DTOs | Inspect wire responses and rendered UI for own public messages and safe lifecycle data only. Assert no internal notes, staff identity, assignment, internal timestamps/revisions/counters or other-customer data. No unread count, read receipt, notification claim or fabricated staff response appears. |
| Persistence and idempotency | Create and reply with stable operation keys; verify replay returns the same conversation or prior committed message, changed-payload key reuse is rejected, and failed persistence is never shown as success. Reload/restart. Race a closure against a new reply and verify the server uses current state without leaking the internal version or retrying automatically. |
| Lifecycle boundaries | Confirm unsupported reopen/transition actions are absent and rejected by the API if attempted. Verify terminal/otherwise non-replyable state cannot be bypassed through the customer message command. |
| Browser and accessibility | Test narrow and desktop view, RTL/fa-IR labels, isolated LTR ticket references, keyboard focus, loading/empty/error/denied states, draft retention on failed submission, session change and safe read retry. Mutation retry must require deliberate user action. Capture privacy-safe evidence only. |
| Boundary and side effects | Compare CRM persisted records/audit evidence before and after the synthetic customer workflow. Confirm no owner financial or unrelated customer state mutation and no private data in logs/cache/artifacts. |

For every command/scenario record candidate SHA and dirty status, tool versions, fixture seed/version, command and exit code, expected/actual, sanitized output, DB/audit evidence references, screenshots, failures and skipped checks. Do not report a pass without evidence. Scope bypass, verification bypass, private-data leak, false success, duplicate mutation or financial side effect blocks acceptance. Focused checks do not imply full regression.

## Review gates on the pinned candidate

- The integration fixture's second customer is not approved. Verification denial happens before ownership lookup; a `403` here is not evidence of cross-customer isolation. Separately verify exact unverified `403` and compare foreign versus missing detail, messages and reply responses with **two distinct approved customers** (expected indistinguishable `404`).
- The eligibility test reuses the default mobile, so the second OTP request can hit cooldown before it reaches operation-key assertions. Record the exact failing step; use distinct synthetic identities or approved fixture-clock control in a separately reviewed candidate. Do not patch this immutable checkout in place or mark failed or blocked tests as passed.
- Omitted topics require the active `other` category. Deactivating it can reject an otherwise valid first message even when the interface says topic selection is optional. Verify both active-default and inactive-default configurations; acceptance requires a documented, approved configuration invariant or a fix to reconcile validation with user guidance.
- Seed a pre-CRM-005 ticket with historical public-activity timestamps advanced by an internal-only transition. Verify that upgrade behavior is reviewed as a privacy risk, not treated as proof the old values were repaired. After a response is lost and the composer is unmounted, check history before re-sending; a new key is not a deduplicated replay.
