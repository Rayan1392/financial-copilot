# Tasks: C4.1 chart divergences

Status: Gate A approved by Kamran against 2776dc0d. Gate B proposed for review.

## Feature Folder
215-technical-chart/phase-c4-1-divergences

## Before Starting
- [x] Verify develop at 2ca7f052, C3 Swing.Confirmed, daily StructureEngine, ChartStructureBilling and chart adapter boundaries.
- [ ] Obtain explicit Gate B before implementation. Refresh upstream and capture same-base .NET and frontend baselines. Locate labelled samples without assuming they exist.

## Implementation Tasks

### 1. Data and detection (AC02–05)
- [ ] Reuse ChartBars calendar and adjustment rules. Establish closed-period evidence using market sessions including holidays. Fail closed if finality is unknown. Use history before the visible viewport for warmup.
- [ ] Reuse C3 confirmed swing logic per series without changing daily C3 output. Freeze parameters and compare server indicator series against frontend golden fixtures. Distinguish MACD line and histogram. Require reliable MFI volume across its window.
- [ ] Pair consecutive same-side swings using bar indices. Resolve prior hidden trend from confirmed HH/HL or LH/LL before the second pivot. Implement strict comparisons, preview isolation and chronological lifecycle. Keep evidence and terminal dates revision-specific.
- [ ] Build an offline replay path before public exposure. Verify prefixes against full runs as of each date. Record corrections as separate revisions.

### 2. Access, API and billing (AC01, AC06–07)
- [ ] Add default-off global and detector gates to chart capabilities and enforce independently on the server. Resolve entitled instruments, validate version and reject raw requests before computation.
- [ ] Implement the story contract in the chart application and ChartsController. Compute from closed series on demand. Separate eligible-empty from unavailable, return partial availability and avoid caching authorization.
- [ ] Reuse ChartStructureBilling.ChargeAsync unchanged after successful evaluation and before returning evidence. Preserve its operation identity and retry chain. Preserve C3's early empty return. Prevent background reruns on refresh or midnight rollover.

### 3. Experience (AC05, AC08–10)
- [ ] Wire chart.functions.ts and use-chart-page.ts. Cancel stale requests on navigation. Add RTL controls adjacent to structure-panel.tsx with cost disclosure, active count, filters, evidence and Persian error recovery.
- [ ] Map dates through kline-adapter.ts, fetch missing history for focus, draw both panes and restore temporary state on exit. Ask before swapping a full pane. Never overwrite saved settings or drawings.

### 4. Validation and rollout (AC11)
- [ ] Report event counts, precision, misses, uncertainty, lag, coverage and subsequent returns separately by detector, direction and timeframe. Freeze evaluation rules before holdout scoring. Compare with analyst labels independent of algorithm output.
- [ ] Update chart runbook, specs index and Persian Unreleased notes. Keep switches off until owner review. Roll back by disabling affected detectors and clearing transient overlays without changing billing records.

## Tests
- [ ] Domain fixtures for AC02–05 including split adjustments, missing sessions, queues, incomplete periods and price/oscillator parity. Replay all prefixes.
- [ ] PostgreSQL/API tests for AC01 and AC06–07 covering C3-first, C4-first, simultaneous calls, linked clients, different owners, expired holds, midnight Tehran and failed scans.
- [ ] Vitest for AC08–10, C2.1–C2.3 and C3 regressions. Compare Release solution tests, lint, TypeScript, chart bundle guard, web and both messenger builds against baseline.
- [ ] Last run Chrome mouse/touch, then authenticated PWA, Telegram and Bale separately. Record unavailable checks explicitly.

## Definition Of Done
- [ ] Map AC01–11 to evidence, report unresolved risks, performance and rollout state. Separate code completion from permission to publish each detector. Without labelled review keep public exposure disabled.
