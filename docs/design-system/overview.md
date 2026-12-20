# RY interface system

`frontend/packages/design-tokens/theme.css` defines Tailwind theme colors, a 4px spacing scale, control and panel radii, surface shadows, typography, focus and stacking order. Use ink navy for structure, primary teal for actions, mint for soft emphasis, paper on canvas for content. Pair danger, warning and success with explicit text and icons. Do not put small white text on bright accent colors.

Vazirmatn Variable ships locally through Fontsource with Tahoma/Arial fallbacks. Vite copies its license to each build. Set `lang="fa-IR" dir="rtl"` at document level, prefer logical spacing and isolate Latin references with `bdi` or `dir="ltr"`. Format dates and Toman at the display edge only.

Use `@ry/ui` for controls, feedback, dialogs, tables and display primitives. Use `@ry/shell` for query providers and portal navigation. Review `/design-system` in development Backoffice. Provide a persistent label and error association for inputs, accessible names for icon controls, keyboard escape/focus return for overlays and semantic headings. Respect reduced motion. Check contrast and focus visibility before shipping.

Customer keeps bottom navigation; portals switch from a mobile drawer to a collapsible rail at 60rem. Checkout stays focused and centered. Test at 360, 390, 768, 1024 and 1440px. Scroll wide tables internally rather than widening the page. Display pending, failed, offline and unavailable states distinctly. Never infer backend health from the browser's network flag.
