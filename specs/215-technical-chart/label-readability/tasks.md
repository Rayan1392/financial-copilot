# Implementation plan
Gate A approved by Kamran on 2026-12-19.
Status: Gate B: Approved by Kamran on 2026-12-19

- [x] T1 Reproduce the screenshot on a synthetic fixture. Inspect KLineChart defaults and per-drawing overrides for preview and saved annotations. Inventory canvas and custom figures.
- [x] T2 Share explicit theme surface, contrast, typography and padding across label paths. Separate line ink and text. Refresh on theme changes (AC1, AC4).
- [x] T3 Format Persian numbers and bidi runs. Measure label extents, clamp to edges and stagger crowded labels without moving anchors (AC2, AC3).
- [ ] T4 Test both themes, extreme and matching line colors, formatting, bounding and saved drawings. Run chart regression tests and build (AC1–4).
- [ ] T5 Verify desktop and phone layouts in browser, including zoom, dense levels, edit and reload. Record screenshot evidence and distinguish real messenger checks. Update Unreleased after approval.

## Verification
Chrome fixtures at 390 and 1280 pixels rendered retracements and extensions across both themes and three line colors. Standalone local assertions passed for contrast (14.57 dark, 16.10 light), Persian number formatting, bounds and dense placement. Full Vitest and production build did not finish in this environment. Authenticated messenger checks remain open.
