# CRM and Customer Support

CRM is a workspace in Backoffice and a planned support section in Customer App, not a new portal, service, tenant model or third-party integration. It owns support work, not the underlying customer or transaction. Most pages below are the RY-CRM-001 design; RY-CRM-002 implements the narrow [read-only Customer 360 slice](customer-360.md). Neither is a statement of MVP acceptance.

| Design area | Specification |
|---|---|
| Capabilities, owners and baseline reuse | [Capability map](capability-map.md) |
| Boundaries, integration and Customer 360 | [Architecture](architecture.md) |
| Aggregates, ownership and processes | [Domain model](domain-model.md), [business processes](business-processes.md), [ticket state machine](ticket-state-machine.md) |
| Access, persistence and HTTP | [Permissions](permission-model.md), [database](database-design.md), [API](api-design.md) |
| Product surfaces | [Backoffice](backoffice-ui.md), [Customer App](customer-app-ui.md) |
| Delivery and evidence | [Releases](release-scope.md), [implementation backlog](development-backlog.md), [QA plan](qa-plan.md), [handoff report](../../reports/RY-CRM-001-report.md) |
