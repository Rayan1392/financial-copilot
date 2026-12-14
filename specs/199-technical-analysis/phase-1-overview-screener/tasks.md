# Tasks: Feature 199 Phase 1 — Technical Overview and First Screener

Status: **Gate B approved by the owner 2026-12-14 19:42 UTC** (card «Approve with recommendations», together with F204 phase 3 PR 168). Daily timeframe first; weekly, indices and monthly pivots are decided from the coverage report (OQ-493).

## Feature Folder

`199-technical-analysis/phase-1-overview-screener`

## Before Starting

- [x] Gate B approval recorded on this line by the owner (2026-12-14 19:42 UTC, card; recommendations accepted).
- [ ] Phase 0 done: B11 universe classification, C3 coverage report reviewed, OQ-493 answered (weekly, votes, indices).
- [x] Owner answers: OQ-473, OQ-478, OQ-479, OQ-481, OQ-487, OQ-488, OQ-491, OQ-492 (Gate B card, recommendations).
- [x] Joint plan with Feature 204 phase 3 for slice F agreed (one contract change), 2026-12-14.

## Decisions Asked At Gate B (recommendation in brackets)

| Question | Recommendation |
|---|---|
| OQ-473 default basis | closing price; «آخرین» selectable on the card |
| OQ-479 «تحلیل تکنیکال X» route | Sapio overview, behind `TechnicalAnalysis__OverviewEnabled` |
| OQ-481 intraday | no; EOD snapshot + live-price line |
| OQ-487 gauge coverage | ≥ 80% of each group's votes |
| OQ-488 confirmed crossover | 2 closes beyond or ≥ 1% (config), both states stored |
| OQ-478 credits | card 1, screener 2, combined with fundamentals 3 (as OQ-513), radar counts free |
| OQ-491 legal check | owner, before switches go on in prod (not blocking the build) |
| OQ-492 scanner change in phase 1 | yes (joint with F204 phase 3) |
| OQ-493 scope | from the coverage report: weekly, votes, indices, monthly |

## Slices (one PR each, in order; switches stay off until slice I)

### A. Engine (domain, no I/O)
- [ ] A1. `TechnicalSeries` (daily, weekly from daily) with validity per bar from flags; basis close/last.
- [ ] A2. 15 MA votes, 11 oscillator votes with TradingView parameters and vote rules; warm-up and converging marks.
- [ ] A3. Engine indicators ATR, MFI, OBV, Bollinger (+ bandwidth), RVOL, Supertrend.
- [ ] A4. Rating (group means, summary, labels) and coverage rule (OQ-487, config).
- [ ] A5. Pivots (5 kinds, weekly/monthly periods; daily greyed outside tomorrow's band).
- [ ] A6. MA crossover detector: occurred/confirmed (OQ-488 config), distance %.
- [ ] A7. Golden reference set: offline-computed values for ~20 symbols × all indicators (fixture files), plus the owner's
      TradingView screenshots compared in a report. Replace `TechnicalRatingVotes.MinimumBars` estimates with the
      engine's real warm-up.

### B. Inputs
- [ ] B1. Engine input reader over the adjusted-bar store; confirmed InsCode links joined (old code first, factor
      continuity checked; a mismatch drops the join and is reported).
- [ ] B2. Eligibility per instrument and day from B11 (config thresholds, halt rule of PR 164); halt length to the card.

### C. Snapshot job
- [ ] C1. Migration: `TechnicalSnapshotRuns`, `TechnicalDailySnapshots`, `TechnicalSignals`.
- [ ] C2. Worker job after the EOD trade sync and adjusted-bar refresh; idempotent per (date, versions); bounded
      parallelism; per-symbol isolation; generations and "as published" view; backfill of snapshots for the stored history
      (needed by "within N days" and the radar).
- [ ] C3. Admin sub-tab «اجرای اسنپ‌شات» (runs, counts, failures, rerun one date).

### D. Overview
- [ ] D1. `TechnicalOverviewQuery` (rows only) and answer payload.
- [ ] D2. Web card per `mockups/` (light, dark, phone, low coverage): three gauges with "n از m رای", engine indicators, pivots, recent crossovers, data notes (incl. halt warning), disclaimer.
- [ ] D3. Telegram picture via the F191 renderer (`mockups/f199-card-telegram.png`).
- [ ] D4. Routing «تحلیل/وضعیت تکنیکال X» → overview behind `TechnicalAnalysis__OverviewEnabled` (OQ-479); off = today.

### E. Guide
- [ ] E1. Public guide page (method, labels, coverage rule, limits, disclaimer); link from every surface.

### F. Scanner contract change (with Feature 204 phase 3)

Agreed with the F204 thread on 2026-12-14. F204's part is `specs/204-sapio-data-mcp/phase-3-scanner/`; its tasks 1–7 are tagged with the F slice each one lands in.
- `SignalConditions` and `ExpressionConditions` are new **optional collections on `ScannerQueryPlan`**, added the same way `SalesGrowth` was. `ScannerCondition` stays non-polymorphic, so old and saved plans stay byte-identical (F6).
- An expression is stored as the parser's canonical printed form plus the language version, never as raw user text.
- The `TA_*` registry is owned by F199. `FilterLanguage` derives its `ta.*` names from it, so there is one list. Phase 1 allows only lag `[n]` on snapshot fields; windows over them come after the snapshot history backfill (C2) is verified. A missing snapshot gives `missing_data`, never 0. Crossovers are expressed only as `SignalCondition`.
- Expressions read adjusted bars from `IAdjustedBarStore` by default; raw bars are available on request. For a past as-of day the series is rescaled so the as-of bar equals its raw value. `value` (rials) is never adjusted.
- F199 owns the shared explain-why shape (term, value, unit, passed). F204 maps the evaluator's explain terms into it.
- [ ] F1. Verify how the metric registry can carry timeframe/basis/period parameters; register `TA_*` codes.
- [ ] F2. `SignalCondition` kind in the plan, validator, parser output schema and executor (MA crossover types).
- [ ] F3. `ExpressionCondition` (F204) in the same plan change; shared explain-why.
- [ ] F4. Technical metric source for the executor (snapshot reads, eligible universe, ranking tie-breakers).
- [ ] F5. Scopes: watchlist (033) and multi-timeframe; fund type when F187 is on.
- [ ] F6. Regression: every 007/008/094 test and the saved plans give identical results.

### G. Ready filters and chat
- [ ] G1. 094 catalog entries (rating, RSI levels, MACD cross, golden/death cross, above/below MA200, near MA).
- [ ] G2. Fixed phrasings in the parser; Semantic Intent Layer mapping when on (F196).

### H. Technical market radar (minimal)
- [ ] H1. Daily counts per phase-1 family from `TechnicalSignals`, each opening its list; anomaly note.
- [ ] H2. Web page and Telegram entry.

### I. Launch
- [ ] I1. Switches `TechnicalAnalysis__OverviewEnabled`, `__ScreenerEnabled`, `__RadarEnabled`; credits (OQ-478).
- [ ] I2. CHANGELOG lines (Persian) when the owner turns them on; `docs/` page; handoff §4.

## Tests

- [ ] Golden tests per indicator (A7), vote rule table, coverage rule, warm-up, crossover states.
- [ ] Snapshot idempotency, generation on new event, "as published" reproducibility, no look-ahead.
- [ ] Scanner regression (F6); combined scan determinism; watchlist and multi-timeframe scopes.
- [ ] Frontend (Vitest): card, gauges greyed on low coverage, radar, admin sub-tab.
- [ ] Architecture tests.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green outside `specs/test-baseline.md`.
- [ ] No pending model changes; frontend lint/test/build green for touched files.
- [ ] Acceptance criteria in `user-story.md` checked; docs and handoff updated.
