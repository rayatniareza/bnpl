# RY-CRM-001 handoff

## خلاصه مدیریتی

طراحی مرکز پشتیبانی خانه اعتبار برای پنل عملیاتی و بخش پشتیبانی اپ مشتری مستند شد. مرکز پشتیبانی مالک درخواست‌ها، گفتگوها و سوابق رسیدگی است؛ اطلاعات مشتری و داده‌های مالی در ماژول‌های فعلی باقی می‌مانند. نسخه نخست بر نمای یکپارچه مشتری و رسیدگی به درخواست‌ها تمرکز دارد. کد برنامه و محیط استقرار تغییر نکرده‌اند و آزمون جامع اجرا نشده است. آغاز مرحله بعد منوط به تأیید مالک محصول و توافق با مالکان ماژول‌ها درباره دسترسی‌ها و قراردادهای خواندن داده است.

## Baseline and scope

| Evidence | Observation |
|---|---|
| Initial `git status --short --branch --untracked-files=all` | `main...origin/main [ahead 2]`; no staged, unstaged or untracked changes reported. |
| Initial `git rev-parse HEAD` and `git log -1 --stat` | `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b`, existing `Pre-CRM Baseline` commit. The commit SHA is the source anchor, not test evidence. |
| Refs and branch strategy | Existing local `main` / one worktree at start; left refs unchanged. Once approved, use a dedicated `feature/ry-crm` branch from the recorded SHA (or repo-approved equivalent), carry these docs as a separately reviewed change, and branch implementation slices off the approved design. Preserve newer MVP work by reviewed integration, not by resetting or force-pushing. No commit, tag, branch or push made. |
| Environment | Read-only discovery including local listener inventory; no service, volume, deployment, provider or migration actions. |

## Design and reuse

The [CRM spec index](../domains/crm/overview.md) links the 14 English design artifacts. Proposed `Crm` module owns support records and private attachment lifecycle in PostgreSQL `crm`; versioned Admin and Customer endpoints expose separately scoped DTOs. Existing Identity, Customers, Merchants, Organizations, Credit, Products, Risk, Orders, Lending, Payments, Settlement, Collections, Notifications and Audit supply the approved facts/services detailed in the [capability map](../domains/crm/capability-map.md). No authoritative balance, ledger write, refund execution or second customer master. Backoffice adds permission-filtered CRM workspace routes; Customer adds an authenticated `/support` experience within its existing shell. Full inventories and phased implementation/test stories are in the index.

Implementation sequence: approve the design and owner slices, start 002 and 003 as dependency permits, then 004/005; follow foundation acceptance with R2 operating workflows, then R3 governed content and analytics. Relative complexity: R1 High, R2 Very High, R3 High; see the [dependency roadmap](../domains/crm/release-scope.md) and [task backlog](../domains/crm/development-backlog.md).

## Decisions requiring approval

| Decision | Proposed default or unresolved question | Gate |
|---|---|---|
| R1 360 field contract and privacy | Approve owner-by-owner data/relationship and audience matrix, pool scope, lookup identifier policy, masking and sensitivity grants. No blank sections passed as complete. | Before 002 implementation |
| Foundation operations | Confirm category labels, priority policy, who claims/overrides, reopen duration, manual versus automated closure, handoff expectations and in-app copy. | Before 003/004/005 |
| Evidence and records | Approve attachment formats/size/count/scanner and storage, retention durations, purge/backup, legal holds and restricted audit scope. | Before attachment implementation / R1 acceptance |
| Formal complaints and disputes | Confirm regulatory thresholds, evaluation/reviewer independence, disclosure windows, handoff-only outcome policy, source-owner authorization and referral contract. | R2 |
| Routing, calendars, analytics | Approve team scopes, capacity/priority rules, SLA hours/holidays and pause policy, metric thresholds and CSAT scale/cohort. | Before corresponding R2/R3 slices |
| External channels and AI | Approve consent, contact preferences, delivery provider processing, data residency/retention, redaction and human review; no automatic sending or decisions. | Separate R3 authorization |

## Verification and readiness

Documentation checks: 16 requested artifacts, relative links and heading anchors, Markdown fence balance and trailing whitespace checked. Six Mermaid fenced diagrams were identified, not render-tested. `git status` showed only the new documentation files and `git rev-parse HEAD` matched the source baseline; the tracked diff against HEAD remained empty.

Source discovery only; baseline audit and inventories are historical evidence, not proof of runtime behavior. The [audit test coverage](../audits/RY-BNPL-AUDIT-001/17-TEST-COVERAGE-AUDIT.md) documents a failed mandatory run and later subset runs, not current uninterrupted acceptance. The audit reports 0 PASS / 0 FAIL / 1 BLOCKED / 34 NOT TESTED across capability records; CRM CAP-031 is not implemented/tested/assessed in that inventory. Preserve the [audit release gates](../audits/RY-BNPL-AUDIT-001/19-PRODUCTION-READINESS.md): uninterrupted current verification, secure production config/routes, TLS, artifacts, provider/KYC readiness, data recovery/retention, security, and financial/legal approval. The existing [roadmap release gate](../tasks/roadmap.md) is not superseded. No builds, full regression, PostgreSQL integration, Playwright, provider or financial integrity tests were run for RY-CRM-001; see the separate [workstation QA plan](../domains/crm/qa-plan.md).

**RY-CRM-002:** Specified for scope review, not authorized or runnable end-to-end from current contracts. Start only after Product Owner approval and the Customers/Identity scope, field classification and finance-owner read contracts for the first approved slice are agreed. Treat outstanding MVP acceptance separately; do not start implementation automatically.
