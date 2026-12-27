# RY shared design system

## Direction

Keep the existing RY wordmark and Vazirmatn infrastructure. The ink, teal, neutral canvas and paper surfaces form a single-brand light theme. This refinement is provisional for owner review, not a new approved corporate identity. Customer and Gateway emphasize a narrow reading flow; Merchant and Backoffice retain their operational portal layouts.

## Sources and usage

- `frontend/packages/design-tokens/theme.css`: semantic surfaces, text, statuses, focus, disabled states, type roles, gaps, minimum control size, motion duration, and operational sidebar/content widths.
- `frontend/packages/ui/style.css`: shared controls, cards, status treatments, focus and reduced motion. Prefer existing components and explicit labels. Color is supplementary to status text.
- `frontend/packages/shell/style.css`: shared portal navigation and layout. Preserve RTL flow. Use direction isolation on canonical identifiers instead of changing their copied values.

Use the existing exact money utilities and explicit IRR/Toman labels rather than styling formatted values ad hoc. The initial focused build passed; contrast, keyboard behavior and application-specific responsive verification are tracked in the [UX audit](RY-UX-audit.md).

Merchant and Backoffice now reuse the shell's `AccessLayout`: a split ink introduction and paper form on desktop, stacked on mobile. The introduction uses white heading text with a teal role label. Customer keeps its bottom navigation and a compact how-to panel; Gateway uses a focused branded header without an operations sidebar. Public before/after screenshots and remaining authenticated coverage are recorded in the [Task 009 checkpoint](../tasks/RY-BNPL-009-progress.md).
