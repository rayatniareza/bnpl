# 05 — Feature coverage matrix

The machine-readable canonical set is [`data/capabilities.csv`](data/capabilities.csv). It has **35 hierarchical capability records** covering implemented slices and missing target platform areas. Each ID is stable (`CAP-001`..`CAP-035`). The capability inventory provides evidence paths, API/application association, dependencies, risk, priority and proposed backlog ID. Module-level detail is in `03-MODULE-INVENTORY.md`; process flows in `09-BUSINESS-PROCESS-INVENTORY.md`; product coverage in `11-CREDIT-PRODUCT-INVENTORY.md`.

## Status counts

| Dimension | Status | Count |
|---|---|---:|
| Implementation | IMPLEMENTED | 12 |
| Implementation | PARTIAL | 11 |
| Implementation | SIMULATED | 5 |
| Implementation | NOT IMPLEMENTED | 6 |
| Implementation | UNKNOWN | 1 |
| Implementation | NOT APPLICABLE | 0 |
| Verification | PASS | 0 |
| Verification | FAIL | 0 |
| Verification | BLOCKED | 1 |
| Verification | NOT TESTED | 34 |
| Readiness | READY | 0 |
| Readiness | NOT READY | 28 |
| Readiness | BLOCKED | 2 |
| Readiness | NOT ASSESSED | 5 |

Counts are row counts, not weighted percentages. No completion percentage is asserted. `PASS` is reserved for acceptance criteria actually verified in this audit; no tests/builds/runtime acceptance were executed. “Implemented” is source existence, not a feature-complete business journey.

## Hierarchical inventory convention

The data uses `Domain`, `Module`, `Submodule`, `Capability`, `Business Operation`, and `Acceptance Criteria` columns to support the requested hierarchy. Operations are explicitly enumerated within each capability record; financial critical operations have separate process/financial evidence. Target capabilities without discovered code are still included with NOT IMPLEMENTED rather than omitted. A single target domain can map to no module, one module, or multiple modules; this is not a proposed one-module-per-domain architecture.

## Reading the matrix

- `IMPLEMENTED`: source capability exists in bounded form. Verify separately; production can remain NOT READY.
- `PARTIAL`: some source exists but target behavior, integration, coverage, or journey has a documented gap.
- `SIMULATED`: operation relies on local or development simulation; do not claim external-world completion.
- `NOT IMPLEMENTED`: no implementation was found after source/domain inspection; this includes target commercial capabilities.
- `UNKNOWN`: evidence did not establish either implementation or absence.
- Verification and readiness columns are independent of implementation.

## Limitations

This matrix is a decision-support baseline and must be refined into acceptance-criterion-level stories before implementation. Route expansion and complete database table extraction remain open; references to API families are not proof that each operation is implemented or authorized correctly. Test definitions and old reports do not convert current records to PASS.
