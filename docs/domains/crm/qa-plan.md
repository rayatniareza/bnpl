# CRM QA plan

This plan defines future execution on the company test workstation, not a report of executed tests. Full QA is **not run by RY-CRM-001**. Preserve outstanding MVP gates in the [handoff](../../reports/RY-CRM-001-report.md) and owner contract gates in [release scope](release-scope.md). Use isolated test environments and synthetic records only; no real providers.

## Workstation assignments

| Task | Entry criteria and execution | Required evidence / exit |
|---|---|---|
| RY-QA-CRM-001: CRM Foundation Acceptance | Approved R1 candidate with migrations and owner fixtures. Backend unit/architecture and real PostgreSQL integration, frontend Vitest and Playwright. Test two customers and scoped/unscoped operators, create in both apps, claim with simultaneous agents, triage/reply/wait/resolve/reopen/close/cancel, refresh and re-login for persisted threads, active category config, denied transitions, exact Customer 360 parity with owner snapshots incl. unavailable vs empty, authorized financial links and invalid/cross-customer links. Verify safe files and malicious/oversized/foreign upload/download rejection, notes invisible in all customer outputs. | Record exact commit and commands plus TRX/browser evidence, source-fixture comparison and concurrent claim outcome; independent runs or mocks alone do not pass R1. |
| Advanced CRM Acceptance (proposed ID must be reassigned; `RY-QA-CRM-002` now identifies the [Customer 360 workstation task](../../tasks/qa/RY-QA-CRM-002.md)) | Approved R2 candidate, then approved R3 candidate in separate recorded run. Repeat Foundation smoke on each. R2: register ordinary vs formal case, link same-customer only, restrict evidence, record review/notification, validate typed references and referral receipt/unknown/idempotent owner outcome, routing scope removal, Tehran SLA pause/resume/reopen/replay, channel history without secrets. R3: audience/publish/archive, manual templates, metric golden cohorts/freshness, survey isolation and one response; approved adapters/AI only, using stubs and human-review/consent gates. | Exact SHA per run, critical PostgreSQL state/referral/clock assertions, frontend state and Playwright role journeys, results explicitly scoped to enabled slices. |
| RY-QA-CRM-003: CRM Security, Authorization & Full Regression | Approved release candidate and isolated company workstation stack. Run full suite and cross-scheme/origin/CSRF tests, per-action and per-object role matrix, cross-customer enumeration and uploads, deactivated operator/queue changes, internal note and audit payload isolation, idempotency/concurrency, secure file/content/retention/recovery and boundary checks. Run financial integrity fixtures for credit/reservation/capture/restoration, order/late receipt/refund, installments/repayment/allocation, settlement/payout, maker-checker and Ledger idempotency/balance/periods. Compare owner facts before/after CRM-only actions; legitimate owner operations retain existing outputs. | One uninterrupted supported regression on exact candidate SHA, security/error evidence and reconciliation/invariant assertions; no waiver of independent MVP/workstation approval, no acceptance when required tests fail, skip or block. |

For standalone checks follow [repository commands](../../testing/testing-strategy.md): `dotnet test backend/tests/RY.UnitTests`, `dotnet test backend/tests/RY.ArchitectureTests`, `dotnet test backend/tests/RY.IntegrationTests`, `pnpm test`, `pnpm e2e`. Apply reviewed migrations only to the explicitly identified isolated test database. Standalone passes supplement, not replace, QA-003's uninterrupted full run.

## Evidence and gate policy

For every run record: task/release scope, exact commit SHA, clean/dirty worktree status, OS/runtime/tool versions, environment class (never secrets), exact command, start/end outcome, failures, skips and reason, and links to artifacts. Do not summarize a partially successful run as a pass. Required gates must pass on one commit; unexplained skipped tests block acceptance. A test passing does not close an owner contract, product, security, or release approval gate. No deployment is authorized by this plan.

Keep evidence reproducible and privacy-safe. Do not include credentials, tokens, raw customer identifiers, personal data, attachment contents, unrestricted logs, or protected files in reports, screenshots, command arguments, or telemetry. Redact only presentation of sensitive data, not test assertions that prove isolation. Use explicit local/test PostgreSQL targets; inspect migration SQL before applying. Stop if target identity is ambiguous. Never weaken or skip security tests to obtain a green result.

## Required test layers

### Architecture and module boundaries

- Verify module registration/composition, dependency direction, owner-contract-only intermodule edges, and no CRM cross-schema SQL/FK/shared entities or source internals.
- Verify no Customer, Merchant, Admin or financial-owner behavior is accidentally implemented as CRM authority. No Ledger integration or financial write path is introduced.
- Verify public contracts are only those approved and required; UI HTTP DTOs are not published module contracts.

### Domain and application behavior

- Exercise all ticket lifecycle transitions and rejected transitions; reopen returns to `Open`; assignment and escalation do not alter status.
- Verify append-only message/history semantics, immutable public/internal audience, resolution requirements, category hierarchy/deactivation, optimistic concurrency and idempotent retry behavior where contractually defined.
- Verify R1 optional assignment and virtual unassigned listing without persisted queues/teams. For R2, verify queue/team membership and assignment scope, SLA milestone rules and escalations independently.
- Verify typed Case validation and lifecycle, same-customer ticket links, independent case/ticket state, restricted evidence access and referral-only behavior. Do not infer owner completion from case outcome.
- Verify all amount/date/status displays use authoritative owner values; CRM never derives financial balances or turns pending/unknown into success.

### Authorization, privacy and security

- Require explicit authorization metadata and the correct Admin or Customer scheme/origin on private APIs. Authenticate first; resolve current principal relationships server-side on every scoped request.
- Attempt cross-customer reads/writes, identifier substitution, enumeration, unauthorized section access, unauthorized internal-note/case evidence access, attachment guessing and stale membership access. Assert no data or counts leak.
- Verify lookup purpose/grant, masked candidates, no raw search terms in audit/logs, minimal field allowlists, permission distinctions, safe Problem Details and protected diagnostics.
- Test private object lifecycle, upload type/size validation, scanning outcome handling, message-inherited audience, access checks on every download and safe cleanup/recovery. No public object URL or audience change through metadata edits.
- Verify private browser responses are not persisted/cached across logout or principal changes; mutations are not blindly retried. Ensure no secrets/PII/free text enter logs, metrics, screenshots or notification payloads.

### Owner integration and failure semantics

- Stub/contract-test only approved published owner interfaces. Confirm relationship validation and bounded paging/filtering, owner ordering, timeouts and retry policy.
- Distinguish successful empty from unavailable and denied. Customers base-scope failure fails closed; other section failure cannot become empty/zero or trigger fallback to another customer.
- Verify section `asOfUtc` on successful sections and avoid claiming a cross-owner snapshot. Keep owner-provided states distinct (requested/approved/executed/failed; pending/unknown/success).
- For notifications/referrals, test stable identifiers, transactional intent or verified atomic local contract, post-commit delivery semantics, bounded replay and deduplication. Never claim in-memory dispatch guarantees delivery.

### Persistence, concurrency and operations

- Review generated migration SQL and module-owned mapping/indexes. Run only on a verified local/test database; verify migration apply and supported rollback/recovery path without destructive reset.
- Exercise PostgreSQL constraints, transaction boundaries, concurrent updates/version conflicts, duplicate requests, history/audit atomicity and attachment cleanup behavior.
- Verify UTC instants via `TimeProvider`, Asia/Tehran business-date/calendar handling and Jalali display at boundaries. Check query/page bounds and protection against unbounded fan-out.
- Verify sanitized structured logs, correlation, health/diagnostics authorization and no sensitive high-cardinality telemetry.

### Browser, localization and accessibility

- Browser-test Customer App ticket create/list/detail/public reply/attachment and Backoffice list/detail/internal note/assignment/transitions, plus R2 case/routing screens only when implemented and approved.
- Cover loading, successful empty, unavailable, denied, validation, stale/version conflict and retry-safe states. Ensure the UI never fabricates authentication, balance, eligibility or checkout success.
- Verify natural fa-IR copy, RTL layout, isolated Latin references, Jalali dates, exact IRR/Toman presentation using shared formatting, keyboard navigation/focus, labels/error association, responsive mobile and desktop widths, and browser console errors.
- Screenshots are captured from actual running applications, not mocks or design compositions, and must omit secrets/real PII. Store only under `artifacts/screenshots/RY-CRM-001/customer/` and `.../backoffice/`; include representative desktop/mobile states and annotate commit in the evidence report.

## Mandatory final regression

For an authorized release candidate, run the complete repository regression using the appropriate platform-specific invocation, including the project command where supported:

```bash
PLAYWRIGHT_CHANNEL=chrome ./scripts/test.sh
```

Also verify the applicable backend Release build, TypeScript strict checks, ESLint, all affected frontend production builds, PostgreSQL migrations/integration checks, architecture tests, security/permission isolation, financial integrity checks (confirm CRM adds no financial mutation), and browser console errors. Run the existing scripts as documented; do not replace them with narrower commands and claim full regression. If a command cannot run, report the exact blocker and mark the gate unverified. Target one uninterrupted successful mandatory regression with no failed or unexplained skipped tests.

These tasks are not authorization to execute during documentation work. Full QA is **not run by RY-CRM-001**; do not invent a tested commit, screenshot, command result, or acceptance claim.

## Visual evidence checklist

Capture actual implementation evidence for each approved surface and state that exists. Do not fabricate unavailable states as successful data; controlled test fixtures may demonstrate explicit empty/error states.

### Customer App

- Support entry point and signed-in ticket list (including successful empty state where available).
- Ticket creation form with validation, category and initial public message.
- Ticket detail with public thread, status/reference, reply composer and authorized attachment behavior.
- Representative unavailable/denied state without leaked record or count.
- Representative mobile and desktop widths, including keyboard focus where practical.

### Backoffice

- CRM navigation/workspace and authorized ticket list, including virtual unassigned view.
- Customer 360 summary and independently loaded sections with allowed/unavailable distinctions.
- Ticket detail showing public thread and clearly separate internal note, assignment and legal lifecycle action.
- Restricted access/error state with no sensitive data.
- For approved R2 scope only: typed case/evidence review, persisted queue/team, SLA and escalation screens.
- Representative mobile and desktop widths, with focus/keyboard path evidence.

Save only genuine screenshots under the paths above. Record the exact tested commit and browser/device viewport in the report. Visual evidence supplements, but never substitutes for, server-side authorization and behavior tests.
