# RY-CRM-R1-HANDOFF report

## خلاصه مدیریتی

نسخه نخست CRM برای آزمون مستقل روی ایستگاه شرکت ثبت شد، اما هنوز پذیرش نشده است. نسخه پایه MVP و نقاط ثبت قبلی بدون تغییر باقی ماندند. شاخه CRM روی مخزن راه دور مشاهده نشد؛ روش انتقال تاریخچه گیت و ترتیب آزمون‌ها مستند شده است. این مرحله شامل اجرای آزمون جامع یا اعمال مهاجرت پایگاه داده نبود.

## Checkpoint and evidence

| Item | Result |
|---|---|
| Branch at entry | `feature/ry-crm` at CRM-004 `fd5c4b655061dde135409f800526816bbcdbe927`; pending CRM-005 source, tests and docs, plus an unrelated unstaged archive deletion. Index initially empty. |
| Candidate | Selectively committed 25 reviewed CRM-005 files as `c6489b5ba1fddb7cad127e44d63bb80dea274e8f`. The docs-only handoff and QA pin corrections are separate working changes, not part of the candidate. |
| Previous commits | Verified commit objects and ancestry: MVP `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b`, CRM-001/002 `b0230ad3fdf493f68080e66bbf74b6ddfb44e22e`, CRM-003 `7b434ac93036b00cf2c3db8bc75ba49f571b2c7b`, and CRM-004 `fd5c4b655061dde135409f800526816bbcdbe927`. Local `main` remains the MVP commit. |
| Archive | `docs/audits/RY-BNPL-AUDIT-001.zip` deletion was neither staged nor reverted; no archive change in the candidate. |
| Remote availability | Read-only `git ls-remote` returned `main` at `4c70341e461113e173203434324fd6164e2cac41` with no `feature/ry-crm` branch. Observed `main` does not contain the MVP. Transfer the full-history bundle and separate handoff packet through the approved internal channel as documented in the QA index; no transfer, push, tag or merge was performed. |

## Review and disposition

Reviewed [CRM-001](RY-CRM-001-report.md), [CRM-002](RY-CRM-002-report.md), [CRM-003](RY-CRM-003-report.md), [CRM-004](RY-CRM-004-report.md), and [CRM-005](RY-CRM-005-report.md), the pending CRM-005 change, and the four workstation specs. Prior reports describe their historical worktrees and focused checks. The QA index supersedes their older candidate-status wording. The current review found two test-fixture problems (unverified second caller in cross-customer checks and reused mobile subject to OTP cooldown) and one no-topic intake limitation when `other` is inactive. These are explicit [CRM-005 acceptance gates](../tasks/qa/RY-QA-CRM-005.md#review-gates-on-the-pinned-candidate), not code fixes or executed test results.

Workstation sequence: verify MVP independently, then run CRM-002, CRM-003 migration/engine, CRM-004 Backoffice, and CRM-005 cross-app checks on their exact pins, followed by consolidated regression/evidence review on the CRM-005 candidate. The [QA index](../tasks/qa/RY-QA-CRM-R1.md) specifies toolchain, migration and synthetic permission profiles, retrieval and expected evidence. The [Release 1 status](../domains/crm/release-1-status.md) records deferred owner reads, scope governance, intake and reopening decisions, attachments/retention, typed references, unread indicators, legacy activity privacy and send reconciliation.

Verified Git status, commit ancestry, remote advertised refs, and diff/documentation consistency only. No regression, PostgreSQL integration, Playwright, provider operation or migration was executed. No new feature or financial-workflow change was made during handoff. **Release 1 is not accepted.**
