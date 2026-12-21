# Risk

Risk evaluates explicit facts against typed, versioned development policies. It owns neither credit approval nor credit capacity, and it has no connection to Ledger, external bureau data, or model-based scoring.

## Lifecycle and storage

- `IRiskPolicyQuery` exposes approval and current effectiveness by version ID. Effective windows are UTC and half-open: `[effectiveFrom, effectiveTo)`. Suspended or retired policies, and suspended or retired versions, do not qualify. Inside an ambient transaction, a lookup locks the policy row for share until completion, serializing eligibility decisions with policy changes.
- Policy versions are editable only while Draft. Submit moves a version to PendingApproval. Approval requires a different actor from the preparer and submitter and rejects overlap with another active version of the same policy. Approved rules, dates and approval evidence are immutable; status may change without rewriting historical terms. Aggregate revision checks prevent concurrent lost updates.
- Migration `20261220195000_InitialRisk` creates `risk.policies`, `risk.assessments` and database guards that prevent rewriting approved terms or changing assessment evidence. `risk.migration_history` is independent of other modules. Development migration idempotently adds `RY-DEV-BASELINE`; production receives no reference policy. Policy and assessment mutations are disabled outside Development.

## Decisioning

`IRiskAssessmentService.AssessAsync` takes validated identifiers, a positive integer Rial amount, and typed current facts from its trusted caller. Assessments record the exact policy version, product version, outcome, rules, minimal input snapshot, timestamp, environment and correlation ID. Assessment and Audit persistence participate in the host's ambient transaction. No personal identifiers beyond internal record IDs and no documents are stored in the input snapshot. Reassessment appends a new result rather than overwriting evidence.

All 18 initial rules are mandatory definitions. Configuration can change order, the handling of missing data and optionally tighten applicable amount ceilings, but cannot remove rules or make a false mandatory condition pass. The most restrictive recommendation wins. Unknown inputs are recorded as `InsufficientData` and cannot produce a positive recommendation amount. `MaximumEligibleLimitRial` reports the computed numeric ceiling, not an entitlement. The system assigns no score or probability of default.

## Operations

The `/api/v1/admin/risk` group requires the Admin policy and an operation-specific permission:

| Route | Permission |
| --- | --- |
| `GET /policies`, `GET /policies/{id}` | `risk.policies.read` |
| `POST /policies`, `POST /policies/{id}/versions`, `PUT /policies/{id}/versions/{versionId}`, `POST .../submit` | `risk.policies.manage` |
| `POST .../approve`, `POST .../suspend`, `POST .../resume`, `POST .../retire` | `risk.policies.approve` |
| `GET /assessments`, `GET /assessments/{id}` | `risk.assessments.read` |
| `POST /simulate` | `risk.simulate` |

Assessment lists accept `applicationId`, `page` (1-based), and `pageSize` (1 to 100). The detail route includes the minimized fact snapshot. Rial fields are decimal strings over HTTP. Drafts take `effectiveFrom`, optional `effectiveTo`, and optional typed `rules`; omitted rules initialize the default set for a new draft and retain the set when editing. A rule contains `ruleCode`, `evaluationOrder`, `missingOutcome` (`RequireInformation`, `RequireReview`, or `Ineligible`), and optional `maximumAmountRial` for numeric rules only.

Simulation takes `riskPolicyVersionId`, `productVersionId`, `requestedAmountRial`, and either `customerId` or `scenario` (`Eligible`, `MissingInformation`, `Ineligible`). Customer facts are read from Credit via `IRiskSimulationFactsProvider`, never accepted from the browser. The named scenarios evaluate fixed synthetic facts, not actual product or customer records. Simulation intentionally allows draft and inactive policy versions for comparison; its non-binding output is never persisted as an assessment or used to change applications, credit facilities or journals. Customer simulations do not infer an organization entitlement where no program has been selected.
