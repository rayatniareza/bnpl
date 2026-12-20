# ADR-005: Frontend Monorepo and Shared Packages

**Status:** Accepted for RY-BNPL-001.

**Context:** Customer, merchant, checkout and operational journeys need distinct navigation and independent builds but consistent Persian presentation and API behavior.

**Decision:** Use a pnpm workspace with four strict TypeScript React/Vite applications. Each owns routes, environment and layout. Consume shared packages through exports only. Share design tokens, UI, localization and transport, not business workflows.

**Considered alternatives:** A single role-switched SPA couples gateway delivery to backoffice changes. Separate repositories make coordinated API and accessibility fixes harder.

**Consequences:** A shared change must pass all affected builds and browser tests. No app-to-app imports. Only public values belong in browser configuration.

**Implementation references:** `pnpm-workspace.yaml`, `frontend/apps`, `frontend/packages/ui`, `frontend/packages/api-client`, `frontend/packages/localization`.
