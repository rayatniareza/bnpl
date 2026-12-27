# RY shared design system

## Direction

Keep the existing RY wordmark and Vazirmatn. The Task 009 refinement uses deep ink and indigo as its primary palette, with mint for emphasis on dark surfaces. This is a working product palette for owner review, not a new approved corporate identity. Customer and Gateway retain a narrow reading flow; Merchant and Backoffice retain operational layouts. See [navigation](RY-navigation.md) for responsive behavior.

## Brand Palette

| Role | Token | Value | Use |
| --- | --- | --- | --- |
| Ink | `--color-ink` | `#19233B` | Body text, dark banners, Backoffice sidebar, personal credit |
| Primary | `--color-primary` | `#374BC3` | Primary actions and selected states |
| Deep | `--color-deep` | `#29388D` | Emphasis and active labels on light indigo |
| Brand soft | `--color-brand-soft` | `#E9EDFF` | Icon tiles, navigation, checkout selection and hover |
| Mint accent | `--color-accent` | `#B9EFDC` | Dark-surface brand detail, active rail marker, focus |
| Canvas / paper | `--color-canvas` / `--color-paper` | `#F5F7FB` / `#FFFFFF` | Page background and controls or panels |
| Muted / divider | `--color-muted` / `--color-line` | `#515C72` / `#DCE2ED` | Supporting copy and decorative separators |
| On-brand / subtle | `--color-on-brand` / `--color-subtle-on-brand` | `#FFFFFF` / `#DBE3FF` | Text on ink or facility surfaces |
| Corporate / welfare | `--color-facility-corporate` / `--color-facility-welfare` | `#24465B` / `#473B69` | Facility type treatments; always paired with a label |

Status is independent of brand selection. Success uses `--color-success-light`, with separate warning and danger surfaces. Inputs use a higher-contrast boundary than decorative separators. In the token contrast spot check, white on primary was **7.10:1**, muted on canvas **6.27:1**, mint on ink **12.23:1**, and the three status pairs were **6.15:1** or higher. These are selected color pairs, not a full accessibility audit.

## Sources and usage

- `frontend/packages/design-tokens/theme.css`: semantic surfaces, text, statuses, focus, disabled states, type roles, gaps, minimum control size, motion duration, and operational sidebar/content widths.
- `frontend/packages/ui/style.css`: shared controls, cards, status treatments, focus and reduced motion. Prefer existing components and explicit labels. Color is supplementary to status text.
- `frontend/packages/shell/style.css`: shared portal navigation and layout. Preserve RTL flow. Use direction isolation on canonical identifiers instead of changing their copied values.

Use the existing exact money utilities and explicit IRR/Toman labels. Do not infer a balance from a badge or color. Facility cards use the server's spendable balance separately from the limit, utilized, reserved, and blocked amounts. Product cards display the maximum eligible request, not the current balance or an approved limit. The application carries the server's exact integer Rial string without a free-form amount field. Toman displays retain tenths.

## Interaction Patterns

- Make the entire product card a link to one offer. Do not nest controls within it. Keep Quick Services compact and use text as well as an icon to identify its destination. Hide confirmed-empty financial sections rather than presenting empty cards; preserve a visible error and retry when a read fails.
- For identity images, distinguish local selection, measured transfer progress, waiting for server confirmation, and the saved private preview. Retry is explicit on failure. Never imply that uploading an image submits or approves KYC.
- Password fields keep one input node and position the visibility button inside its logical end with reserved input padding. Toggling changes presentation, not the credential value or submission state.
- Keep canonical tracking references isolated left-to-right within RTL content and allow long identifiers to wrap on narrow screens. Pair open and resolved states with visible text.

Merchant and Backoffice reuse `AccessLayout`: a split ink introduction and paper form on desktop, stacked on mobile, with white headings and a mint role label. Customer keeps its bottom navigation; Gateway uses a focused header rather than portal navigation. Screenshot coverage and remaining integration checks are recorded in the [Task 009 checkpoint](../tasks/RY-BNPL-009-progress.md).
