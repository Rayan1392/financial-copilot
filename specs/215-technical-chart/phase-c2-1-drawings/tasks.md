# Tasks: Feature 215 C2.1 — Manual drawings

Status: Gate B: Approved by Kamran on 2026-12-18

## Feature Folder

`215-technical-chart/phase-c2-1-drawings`

## Before Starting

- [x] Record Gate A and inspect both routes, ChartCanvas, chart series refresh and installed KLineChart 10.1.1.
- [x] Record explicit Gate B approval before implementation. Recheck C1 contracts, current develop, relevant rules, baseline and open questions.

## Implementation Tasks

### 1. Session model and editing (AC01, AC03–06)

- [x] Add independent TypeScript drawing types and a pure reducer under src/frontend/src/lib/chart. Separate drafts and selection from committed objects. Enforce finite coordinates, distinct anchors, channel width, lock and capacity.
- [x] Key documents and bounded history by insCode, timeframe and basis in the shared chart page hook. Commit once on drag end. Cancel drafts and detach stale callbacks on context changes.
- [x] Inspect revision semantics. Distinguish refresh, backfill and corrections using comparable closed bars. Preserve drawings on appends and temporarily missing history. Block stale undo after confirmed corrections.

### 2. Chart integration (AC01–05, AC07)

- [x] Extend ChartAdapter and ChartCanvas with application-owned commands and events. Keep all library-specific imports in kline-adapter.ts. Map segment, rayLine, horizontalStraightLine, verticalStraightLine, parallelStraightLine and fibonacciLine.
- [x] Reconcile manual objects by stable ID on load and adapter recreation. Isolate their group from C3. Read back actual overlay state after overrides. Suppress event feedback during restoration. Dispose handlers on teardown.
- [x] Verify endpoint direction, price formatting and Persian Fibonacci labels. Customize drawing labels within the adapter if the stock renderer cannot meet AC02.

### 3. Interaction (AC03, AC06–08)

- [x] Share tool state across the desktop rail and mobile tray. Add point hints, pointer mode, finish/cancel, session warning and accessible edit controls. Keep the price pane separate from indicator panes.
- [x] Wire keyboard shortcuts outside editable fields, touch selection and handles, lock and visibility. Restore pan and pinch navigation after completion and cancellation.

## Tests

- [x] Vitest: reducer limits, invalid input, history, reversed retracements, context isolation, missing bars, adjustment and refresh fixtures.
- [ ] Component and adapter tests: replay without duplicate events, cleanup, unchanged viewport and C3 layers, no paid calls, keyboard focus and lazy bundle guard.
- [ ] Chrome: exercise all six tools with real click, drag and touch events at desktop and phone widths. Compare anchors after backfill, refresh and theme changes. Re-run C3 smoke checks.
- [ ] Last, record real PWA, Telegram and Bale results separately for gestures, both themes, and safe areas. Mark unavailable environments unverified.

## Definition Of Done

- [ ] Attach evidence for AC01–08. Check npm run lint, npm run test, npm run typecheck, npm run build and npm run build:telegram-image against the baseline. Run the repository Release regression check and record any differences from specs/test-baseline.md.
- [x] Update specs/README.md, docs/technical-analysis.md and relevant README guidance. Add a Persian Unreleased entry to CHANGELOG.md. Record issues, decisions and C2.2 deferrals in the relevant registers.
- [x] Confirm no API, database or billing change. Leave release and tagging outside this plan.

## Verification record (2026-12-18)

- AC01–02: Valid and invalid anchors and reversed Fibonacci levels covered by unit tests. Chrome with synthetic candles and the real adapter completed six tools with mouse and emulated touch. Visual direction, parallelism and Persian labels still need a device check.
- AC03: Desktop endpoint drag and undo, lock, delete guard and visibility checked by scripts/drawing-smoke.cjs. A separate React harness checked selection, locking, unlocking and dashed style at 1280 and 390 CSS pixels.
- AC04–05: Fixture coverage for backfill, refresh, context isolation and corrected history. React harness switched theme and instrument and returned to the original document. Exact pixel alignment after live refresh, zoom and backfill remains unverified. Only overlapping closed candles can establish a correction.
- AC06: Capacity and deletion tested. Persistence is deferred to C2.2. Reloading discards this page's in-memory documents.
- AC07: Manual overlays have their own group. No API contract, schema or billing changes. End-to-end credit, viewport and C3 coexistence checks remain open.
- AC08: Chrome desktop and emulated phone passed the drawing and editor checks. Installed PWA, Telegram and Bale are unverified, including safe areas and pinch after cancellation.
- Frontend verification used an isolated dependency install with the changed sources. 73 tests passed in 8 focused suites. Changed TypeScript files passed ESLint. Full frontend test and lint results are outstanding.
