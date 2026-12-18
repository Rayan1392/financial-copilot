# Tasks: Feature 215 C3 — Chart structure

Status: Gate A approved by Kamran on 2026-12-17. Gate B approved by Kamran on 2026-12-17.

## Validation follow-up (2026-12-18)

[Evidence by criterion](validation-report.md). The replay and access tests passed. AC-09 is open pending a frozen analyst holdout. Synthetic tests do not establish precision or recall.

## Increment 2 verification (2026-12-18)

- Based on prod v2.6.0. Both gates reconfirmed by Kamran on 2026-12-18. No C2 implementation was found on develop at 4abd077f.
- 5.1 implemented for daily zones, proximity, breaks and retests. PostgreSQL and SQLite exercise revision matching. Keep analyst review separate from fixture correctness.
- 5.2 implemented for explicit single-symbol chart requests in V2. The shared messenger renderer is tested with a flat price series. Live Telegram and Bale delivery, including retries, remain open.
- 5.3 updated the runbook and Unreleased notes. Keep the structure switch off for public access until quality approval.
- In Chrome, the original marker adapter retained a disabled channel because KLineChart recursively merged arrays. The regression script exercises selection replacement and removal at 1366 and 390 CSS pixels. Run from src/frontend with node scripts/chart-structure-smoke.cjs after installing dependencies. This exercises the real adapter with synthetic bars. It does not substitute for the signed-in PWA and messenger WebViews.
- Analyst-labelled calibration and held-out examples are still missing. Do not count synthetic fixtures as AC-09 acceptance.

### Local verification evidence

- Focused backend: 78 passed. PostgreSQL 17: 2 passed, covering daily revision parity after a correction and concurrent reservation and settlement for one chart operation with a single ledger entry. The latter uses real billing services with the chart operation ID, not a live customer account.
- Full unit run: 9,606 passed, 21 failed. All 21 failing test names also failed against a clean v2.6.0 worktree (499 passed, 21 failed in the affected suites). This comparison does not imply a green full suite.
- Chart Vitest: 58 passed. Chrome viewport checks: marker visibility, each structure family, shrinking a three-layer selection to one and clearing to a pixel-identical baseline passed at both widths. Adapter ESLint passed. Full TypeScript check reported 39 errors outside the modified chart adapter.
- Remaining acceptance: labelled quality measures and owner review, authenticated full-page and messenger WebViews, live free-image retry and settlement verification. No change to public access defaults.

## Feature Folder

215-technical-chart/phase-c3-structure

## Before Starting

- [x] Record Gate A and link the [story and criteria](user-story.md).
- [x] Gate B approved by Kamran on 2026-12-17.
- [ ] Check current develop, concurrent C2 work, test baseline, existing billing and F199 pipeline contracts.

## Implementation Tasks

### 1. Increment 1 — Free marker preference first (AC-01–02)

- [x] 1.1 Add a versioned device preference, visible by default, with safe fallback for missing, corrupt or blocked storage. Keep it separate from the indicator collection.
- [x] 1.2 Wire desktop and mobile controls through the chart adapter. Redraw only the LimitClose triangles in kline-adapter.ts, preserving viewport and other marker drawing. Carry the preference through adapter recreation.
- [ ] 1.3 Verify independently with C3 disabled. Package as a small frontend-only change with Persian release note when visible.

Verification on 2026-12-17: 57 focused Vitest checks passed. An isolated canvas draw check verified both triangle colors, off/on and preservation of the live and halt labels. Browser and WebView acceptance remains open. The local cache lacks klinecharts 10.1.1 and npm registry DNS failed.

### 2. Increment 1 — Deterministic engine (AC-03–04, AC-09)

- [ ] 2.1 Freeze labelled calibration and held-out examples before tuning. Version the settings. Start with K=3 closed bars per side, 1.5 ATR(14) minimum reversal and 0.5 ATR total zone width. Resolve equal extrema deterministically and test insufficient history.
- [ ] 2.2 Implement pure F199 swing, trend and zone calculations. Record evidence, rejection count, recency and strength. Use confirmed touches, freeze geometry at confirmation and version later changes.
- [ ] 2.3 Fit lines through two anchors with a third distinct confirmation within 0.25 ATR. Require at least two distinct opposite-side touches for a parallel channel. Test close-based breaks, later retests and role changes. Persist confirmation separately from anchor time.

Implementation checkpoint (2026-12-17): StructureEngine, StructureGeometry and ZoneSummary consume the existing TechnicalSeries and shared Ta.Dmi. The first implementation fits the latest three consecutive same-side pivots, uses the first tied extremum, and skips windows crossing a halt or missing OHLC. The relative score uses touch and rejection counts with a 60-session decay scale, pending calibration. Eight synthetic xUnit cases passed against the Domain project, including every prefix of three 84-bar sequences. No analyst-labelled holdout has been identified. Leave AC-09 open until independent labels and scoring are available.

### 3. Increment 1 — Storage and operations (AC-05)

- [x] 3.1 Add EF mapping, migration, unique revision/object and event constraints and indexed current-result reads. Verify on PostgreSQL, including simultaneous retries.
- [ ] 3.2 Run after completed EOD sync. Rebuild late adjustments, publish atomically, isolate failures, report run counts and preserve last good revisions. Document migration and rollback.

2026-12-18 checkpoint: added EF mapping, migration 20261217204328, per-instrument transactional publication and the default-off switch in the shared API/worker settings. Model check passed. A SQLite smoke test verified replay, late adjustment, event persistence and rollback on injected object insert failure. PostgreSQL 17 integration tests passed (2/2, zero skipped): F215 concurrent replay, changed input and retained prior revision, plus the F199 snapshot regression. The scheduled worker itself still needs an end-to-end run.

### 4. Increment 1 — Chart delivery and validation (AC-06–09)

- [ ] 4.1 Add TechnicalAnalysis__StructureEnabled default off and an independent admin-first audience check intersected with C1 access. Protect both API routes and enforce revision matching.
- [ ] 4.2 Implement explicit paid activation, idempotent reservation/finalization and release on failure. Verify existing plan rules and prevent duplicate charging across devices.
- [ ] 4.3 Render independent layers with evidence in the adapter and responsive panel. Clear stale results on symbol or basis change. Defer browser and messenger WebView checks to final acceptance per Kamran.
- [ ] 4.4 Record quality results per family and owner acceptance before wider rollout.

Implementation checkpoint: added structure status and activation endpoints, explicit charge via the billing facade, revision checks, panel and rendering. Unit checks cover empty, inactive, stale and repeated requests and Tehran rollover with a fake ledger. Real wallet concurrency, unlimited and insufficient balance integration, access policy tests, and visual acceptance remain open. Initial panel limits: nearest four active zones, latest two intact lines and latest intact channel.

### 5. Increment 2 — Shared consumers (AC-08, AC-10)

- [ ] 5.1 Connect existing V2 screening to proximity, break and retest filters using the same published records. Verify symbol resolution and date alignment.
- [ ] 5.2 Add V2 chart answers and free base chart PNG rendering for Telegram and Bale. Verify missing data, retries and billing.
- [ ] 5.3 Update guides, switches, operational runbook and release notes at activation. Roll back analysis via its switch independently of marker visibility.

## Tests

- [ ] Run focused domain, worker, billing, API authorization, PostgreSQL and architecture tests. Run full Release solution tests against baseline.
- [ ] Run Vitest, typecheck, lint, web and telegram-image builds. Capture chart screenshots and mobile gesture results for both marker states and all layers.
- [ ] Proposed validation gate for AC-09: hold out 60 instrument/date windows split equally across rising, falling and ranging markets. Include at least 10 negative windows per family and at least 30 labelled positives per family, expanding the set if needed. Keep calibration instruments separate. Freeze analyst labels before scoring.
- [ ] Match predictions one-to-one by family and direction. Compare zone centers or line prices at both ends of the labelled span within 0.5 ATR(14) at the respective dates. Check both channel boundaries. Require at least 80% precision and 70% recall separately for zones, lines and channels, with zero premature confirmations. Report counts and examples. These are proposed targets pending Gate B.

### Final acceptance after implementation

- [ ] Run desktop browser, mobile PWA, Telegram and Bale WebView tests for AC-01, AC-02, AC-06 and AC-07 last.

## Definition Of Done

- [ ] Attach AC-01 through AC-10 evidence by increment, compare failures against the same base revision and verify no pending model changes.
- [ ] Document migration, switches, credit semantics and rollback. Record public-facing Persian changes in CHANGELOG when enabled.
