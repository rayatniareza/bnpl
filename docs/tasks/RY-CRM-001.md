# RY-CRM-001: CRM and Customer Support architecture and domain design

**Product:** Khane Etebar (RY BNPL). **Priority:** High. **Parent:** BL-015 / WP-24 / WP-37. **Type:** design specification; development laptop. **Status:** documentation handoff pending Product Owner approval; no implementation authorization.

Specify a secure integrated Backoffice CRM and Customer App support section. CRM owns tickets and support operations; reuse source modules for customer identity and authoritative finance. Preserve single-operator modular-monolith boundaries and exact IRR/Toman presentation. Deliver domain/module dependencies, lifecycle, authorization, logical persistence, HTTP and UI inventories, independent engineering stories and test-workstation QA scopes via the [specification index](../domains/crm/overview.md).

The immutable Pre-CRM Baseline is `8d673d5a7da85c42976f4d8c1e9cd08dba112d4b`; see the [handoff report](../reports/RY-CRM-001-report.md) for branch strategy, actual evidence, open decisions and 002 readiness. Do not start implementation without Product Owner approval. No migrations, application changes, provider calls, environment changes or full regression under this task.
