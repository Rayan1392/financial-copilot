# Tasks: C4.2 double tops and bottoms

Gate A approved by Kamran against 6521cd6d on 2026-12-19. Gate B approved by Kamran on 2026-12-19 against 7892e4f9.

## Feature Folder
215-technical-chart/phase-c4-2-double-patterns

## Before Starting
- [x] Verify remote develop 95951e55 and prod 56bb7cd6 contain native C4.1 focus. Keep C4.1 validation separate.
- [x] Obtain explicit Gate B and refresh upstream.
- [ ] Establish a clean same-base full solution comparison and obtain independent labels.

## Implementation Tasks

### 1. Geometry and timing (AC02-06)
- [x] Reuse the closed-period grouping from DivergenceRequest and confirmed swings from StructureEngine without changing C3 or C4.1 results. Freeze a pattern rule version.
- [x] Build a pure deterministic detector for both directions. Use exact threshold comparisons, bounded candidate lookup, confirmed intervening neckline and approved tie rules. Reject unreliable spans.
- [x] Implement the chronological state machine, including the boundary order in AC05. Keep any pre-availability invalidation from producing a later confirmation. Emit immutable transitions and replay fixtures.

### 2. Access, billing and API (AC01, AC07)
- [x] Add independent default-off detector settings and intersect with chart analysis access. Validate basis, revision, instrument and sufficient data before billing.
- [x] Expose the proposed status and scan contracts through ChartsController. Reuse ChartStructureBilling and its original operation key. Do not create a separate daily charge. Preserve C3 empty behavior.

### 3. Native chart and interaction (AC08-09)
- [x] Add typed server calls and a Persian list beside divergences. Disclose cost before activation. Keep filters local and ignore late responses after navigation.
- [x] Share viewport and older-history handling with C4.1. Use a separate transient price overlay group. Avoid an oscillator pane. Keep only one focus active, clean up on exit and restore the original view.
- [ ] Verify desktop and phone details, both themes, keyboard and touch. Keep unconfirmed, active and history counts separate.

### 4. Evaluation and release (AC10)
- [ ] Freeze labels and matching rules before scoring. Report TP, FP, misses, precision intervals, coverage and confirmation lag per family and timeframe. Report later returns separately. Record missing samples explicitly.
- [x] Document switches and rollback, update Persian Unreleased notes and index. Keep public switches disabled pending independent owner review.

## Tests
- [ ] Domain boundary matrix from AC02-05 and prefix replay on all timeframes, gaps, queues, adjustments and incomplete periods.
- [ ] PostgreSQL/API tests covering audience, empty scans, C3/C4.1/C4.2 concurrency, retries, linked devices, insufficient credit and midnight Tehran.
- [ ] Run Release regression, chart Vitest, ESLint, TypeScript, bundle guard, web and messenger builds against baseline.
- [ ] Last run Chrome mouse and touch, then authenticated PWA, Telegram and Bale separately. Verify real viewport restoration and absence of additional scans.

## Definition Of Done
- [ ] Link AC01-10 to evidence and record limitations. Distinguish implementation completion from permission to publish each detector.

## Verification on 2026-12-19

- AC01-06. Release focused unit run 22 passed including synthetic boundary, tie, breach, expiry and prefix cases. The pattern tests inject confirmed swings. Full real-series replay across all periods, adjustments, gaps and queues remains open. Interrupted evidence has a separate terminal history state.
- AC01 and AC07. 19 focused integration tests passed. A separate 30-test PostgreSQL run passed without skips, covering audience, structure, wallet and layout regressions. These runs overlap. Direct mixed C3/C4.1/C4.2 scans, empty-scan debit and concurrency across midnight remain to verify.
- AC08-09. Vitest passed 96 tests across 12 files on retry. ESLint reported no changed-source errors. TypeScript matches the earlier 39 diagnostics. Web client, SSR and both Telegram picture builds completed. Chrome with fixture data at 1280 and 390 CSS pixels covered selection, details, history filtering without another scan, older bars, breakout in view, no oscillator leakage and viewport restoration. Authenticated PWA, Telegram and Bale, both themes and cross-owner checks remain open.
- Release unit project: 9689 passed of 9713. After restoring missing tracked fixtures and rerunning all 24 failures, 13 passed and 11 remained. All 11 names appeared in the previous C4.1 run. This comparison does not establish a clean baseline.
- AC10. Offline scoring sanity cases for true positives, false positives and misses passed. No independently reviewed holdout or owner precision approval. Keep both switches disabled.
