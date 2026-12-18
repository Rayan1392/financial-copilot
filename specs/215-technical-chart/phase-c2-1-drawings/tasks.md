# Tasks: Feature 215 C2.1 — Manual drawings

Status: Gate A: Approved by Kamran on 2026-12-18 — plan proposed, Gate B not approved

## Feature Folder

`215-technical-chart/phase-c2-1-drawings`

## Before Starting

- [x] Record Gate A and inspect both routes, ChartCanvas, chart series refresh and installed KLineChart 10.1.1.
- [ ] Record explicit Gate B approval before implementation. Recheck C1 contracts, current develop, relevant rules, baseline and open questions.

## Implementation Tasks

### 1. Session model and editing (AC01, AC03–06)

- [ ] Add independent TypeScript drawing types and a pure reducer under src/frontend/src/lib/chart. Separate drafts and selection from committed objects. Enforce finite coordinates, distinct anchors, channel width, lock and capacity.
- [ ] Key documents and bounded history by insCode, timeframe and basis in the shared chart page hook. Commit once on drag end. Cancel drafts and detach stale callbacks on context changes.
- [ ] Inspect revision semantics. Distinguish refresh, backfill and corrections using comparable closed bars. Preserve drawings on appends and temporarily missing history. Block stale undo after confirmed corrections.

### 2. Chart integration (AC01–05, AC07)

- [ ] Extend ChartAdapter and ChartCanvas with application-owned commands and events. Keep all library-specific imports in kline-adapter.ts. Map segment, rayLine, horizontalStraightLine, verticalStraightLine, parallelStraightLine and fibonacciLine.
- [ ] Reconcile manual objects by stable ID on load and adapter recreation. Isolate their group from C3. Read back actual overlay state after overrides. Suppress event feedback during restoration. Dispose handlers on teardown.
- [ ] Verify endpoint direction, price formatting and Persian Fibonacci labels. Customize drawing labels within the adapter if the stock renderer cannot meet AC02.

### 3. Interaction (AC03, AC06–08)

- [ ] Share tool state across the desktop rail and mobile tray. Add point hints, pointer mode, finish/cancel, session warning and accessible edit controls. Keep the price pane separate from indicator panes.
- [ ] Wire keyboard shortcuts outside editable fields, touch selection and handles, lock and visibility. Restore pan and pinch navigation after completion and cancellation.

## Tests

- [ ] Vitest: reducer limits, invalid input, history, reversed retracements, context isolation, missing bars, adjustment and refresh fixtures.
- [ ] Component and adapter tests: replay without duplicate events, cleanup, unchanged viewport and C3 layers, no paid calls, keyboard focus and lazy bundle guard.
- [ ] Chrome: exercise all six tools with real click, drag and touch events at desktop and phone widths. Compare anchors after backfill, refresh and theme changes. Re-run C3 smoke checks.
- [ ] Last, record real PWA, Telegram and Bale results separately for gestures, both themes, and safe areas. Mark unavailable environments unverified.

## Definition Of Done

- [ ] Attach evidence for AC01–08. Check npm run lint, npm run test, npm run typecheck, npm run build and npm run build:telegram-image against the baseline. Run the repository Release regression check and record any differences from specs/test-baseline.md.
- [ ] Update specs/README.md, docs/technical-analysis.md and relevant README guidance. Add a Persian Unreleased entry to CHANGELOG.md. Record issues, decisions and C2.2 deferrals in the relevant registers.
- [ ] Confirm no API, database or billing change. Leave release and tagging outside this plan.
