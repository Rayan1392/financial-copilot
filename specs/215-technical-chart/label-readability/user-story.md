# Feature 215 — Readable chart annotations
Gate A approved by Kamran on 2026-12-19.
As a chart user I can distinguish each percentage and price on desktop and phone regardless of drawing color or theme.

## Acceptance criteria
- AC1 Text contrast at least 4.5:1 against its actual background. Use 13px semibold Persian text and a 4px gap from the guide.
- AC2 Use Persian digits, decimal and grouping separators. Keep price and percentage order stable in RTL and preserve precision.
- AC3 Keep labels within chart bounds and check crowded levels, hover, selection, editing and theme changes.
- AC4 Preserve drawing colors, saved documents, geometry and calculations. No backend changes.
