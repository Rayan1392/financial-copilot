# Tasks: Feature 199 Phase 1 — Technical Overview and First Screener

Status: **Gate B approved by the owner 2026-12-14 19:42 UTC** (card «Approve with recommendations», together with F204 phase 3 PR 168). Daily timeframe first; weekly, indices and monthly pivots are decided from the coverage report (OQ-493).

## Feature Folder

`199-technical-analysis/phase-1-overview-screener`

## Before Starting

- [x] Gate B approval recorded on this line by the owner (2026-12-14 19:42 UTC, card; recommendations accepted).
- [x] Phase 0 done: B11 universe classification, C3 coverage report reviewed, OQ-493 answered (weekly, votes, indices). (2026-12-14: daily + weekly all classes, monthly pivots, indices later; close outside the day's range is a fact flag.)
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
- [x] A1. `TechnicalSeries` (daily, weekly from daily) with validity per bar from flags; basis close/last. (`Domain/.../Technical/Engine/TechnicalSeries.cs`; a bar without O/H/L uses its close and keeps its defect flag; B7 decides ok/degraded/unreliable per vote window.)
- [x] A2. 15 MA votes, 11 oscillator votes with TradingView parameters and vote rules; warm-up and converging marks. (`RatingEngine`; `Ta` primitives with Pine semantics, EMA/RMA seeded with the SMA.)
- [x] A3. Engine indicators ATR, MFI, OBV, Bollinger (+ bandwidth), RVOL, Supertrend. (`EngineIndicators`)
- [x] A4. Rating (group means, summary, labels) and coverage rule (OQ-487, config `RatingSettings.GaugeCoverageShare` 0.8).
- [~] A5. Pivots (5 kinds, weekly/monthly periods; daily greyed outside tomorrow's band). Levels done (`Pivots`, Shamsi months); greying daily pivots by tomorrow's band is done with the card (D2).
- [x] A6. MA crossover detector: occurred/confirmed (OQ-488 config), distance %. (`MaCrossovers`, periods 2–250, standard pairs incl. golden cross.)
- [ ] A7. Golden reference set: offline-computed values for ~20 symbols × all indicators (fixture files), plus the owner's
      TradingView screenshots compared in a report. Replace `TechnicalRatingVotes.MinimumBars` estimates with the
      engine's real warm-up.
      [~] 2026-12-14: independent Python reference `tests/fixtures/technical-engine/reference.py` → `golden.json`
      (synthetic 420-bar series with limit, flat and zero-volume days; all 26 votes and values, ATR, MFI, OBV, Bollinger at
      12 bars; `TechnicalEngine199Tests`, 1e-6 relative). `MinimumBars` now equals the engine's warm-up (test): Stochastic
      18, Ichimoku 52 (values as of the bar, not displaced), Stochastic RSI and Bull Bear Power 50 (trend SMA 50).
      Assumptions to check against the owner's TradingView screenshots: CCI on the typical price (hlc3), trend filter =
      close vs SMA 50, Ichimoku not displaced. Left: real-symbol fixtures (needs prod bars) and the screenshot report.

### B. Inputs
- [x] B1. Engine input reader over the adjusted-bar store; confirmed InsCode links joined (old code first, factor
      continuity checked; a mismatch drops the join and is reported). (`Application/.../Technical/Engine/TechnicalInputReader.cs`;
      old bars rescaled by the new code's first factor; skipped joins: old code not built, overlap, jump > 25%.)
- [~] B2. Eligibility per instrument and day from B11 (config thresholds, halt rule of PR 164); halt length to the card. Each snapshot stores B11 eligibility and the
      longest halt on its run date (`Eligible`, `HaltMarketDays`); eligibility for past dates comes with the history backfill (C2).

### C. Snapshot job
- [x] C1. Migration: `TechnicalSnapshotRuns`, `TechnicalDailySnapshots`, `TechnicalSignals`. (`Feature199TechnicalSnapshots`;
      one current row per key by filtered unique index; rating columns copied out of the JSON payload for the scanner.)
- [x] C2. Worker job after the EOD trade sync and adjusted-bar refresh; idempotent per (date, versions); bounded
      parallelism; per-symbol isolation; generations and "as published" view; backfill of snapshots for the stored history
      (needed by "within N days" and the radar). Done: `TechnicalSnapshotRunner` after `AdjustedBarRefreshWorker` behind
      `TechnicalSnapshots__Enabled` (default off), one instrument at a time (sequential = bounded), per-instrument scope and
      failure, unchanged input writes nothing, new versions supersede (generation + 1), crossings of the last 60 bars
      stored and superseded on state change. History: admin `POST snapshots/run?historyDays=N` (≤ 260; button «اجرا با ۶۰ روز گذشته»)
      builds the daily snapshot of each earlier trading day from the bars up to that day only (`BuildDailyHistory`, no look-ahead);
      eligibility/halt are today's (B11 has no history). Weekly history and per-day eligibility come later.
- [~] C3. Admin sub-tab «اجرای اسنپ‌شات» (runs, counts, failures, rerun one date). Sub-tab «اسنپ‌شات‌ها»: runs with
      counts and failures, run all, one instrument's current snapshots and rebuild; rerun of a past date waits for the backfill.

### D. Overview
- [x] D1. `TechnicalOverviewQuery` (rows only) and answer payload. `TechnicalOverviewCard` from the current daily/weekly Close snapshots, crossings of the last 30 days and the last two bars; one Persian text (`TechnicalOverviewTextComposer`); snapshot payload now stored as `TechnicalSnapshotPayload`. Pivots shown: Classic monthly only (OQ-493). 2026-12-15 (owner): Classic monthly, weekly and daily as card tabs, monthly default; the picture keeps monthly only; daily levels from the newest closed session, weekly from the newest week once its Wednesday is in (AlgorithmVersion 199.1.1).
- [x] D2. Web card per `mockups/` (light, dark, phone, low coverage): three gauges with "n از m رای", engine indicators, pivots, recent crossovers, data notes (incl. halt warning), disclaimer. Daily/weekly switch; a gauge without the coverage rule shows no needle and keeps the vote count.
- [x] D3. Telegram picture via the F191 renderer (`mockups/f199-card-telegram.png`). `AnswerPictureKind.TechnicalOverview`; web «دانلود تصویر» and Telegram share `technicalOverviewPicture` (daily, no switch); caption = title, date, disclaimer.
- [x] D4. Routing «تحلیل/وضعیت تکنیکال X» → overview behind `TechnicalAnalysis__OverviewEnabled` (OQ-479); off = today. Gate-routed capability `technical_overview`, 1 credit (OQ-478); compose `TECHNICAL_OVERVIEW_ENABLED` (default false).
- [~] D5. Left for later: the «آخرین» basis switch and the live-price line of the mockup (snapshots hold Close only), snapshot backfill for past dates.

### E. Guide
- [x] E1. Public guide page (method, labels, coverage rule, limits, disclaimer); link from every surface. `/technical-guide` (content `src/lib/technical-guide/content.ts`), linked from the card's disclaimer; noindex and kept out of the sitemap/llms/help corpus until slice I.

### F. Scanner contract change (with Feature 204 phase 3)

Agreed with the F204 thread on 2026-12-14. F204's part is `specs/204-sapio-data-mcp/phase-3-scanner/`; its tasks 1–7 are tagged with the F slice each one lands in.
- `SignalConditions` and `ExpressionConditions` are new **optional collections on `ScannerQueryPlan`**, added the same way `SalesGrowth` was. `ScannerCondition` stays non-polymorphic, so old and saved plans stay byte-identical (F6).
- An expression is stored as the parser's canonical printed form plus the language version, never as raw user text.
- The `TA_*` registry is owned by F199. `FilterLanguage` derives its `ta.*` names from it, so there is one list. Phase 1 allows only lag `[n]` on snapshot fields; windows over them come after the snapshot history backfill (C2) is verified. A missing snapshot gives `missing_data`, never 0. Crossovers are expressed only as `SignalCondition`.
- Expressions read adjusted bars from `IAdjustedBarStore` by default; raw bars are available on request. For a past as-of day the series is rescaled so the as-of bar equals its raw value. `value` (rials) is never adjusted.
- F199 owns the shared explain-why shape (term, value, unit, passed). F204 maps the evaluator's explain terms into it.
- [x] F0. Own engine first (card 2026-12-14, recommended option; owner answer pending): `TechnicalScreenQuery` over stored
  daily/weekly snapshots and crossings (`Application/FinancialData/Technical/Screen`). Typed conditions: rating per gauge
  (needle required, OQ-487), RSI14 level, MACD cross (vote change between stored snapshots), MA crossings (stored signals,
  window 1–20 bars, confirmed-only option), price above/below and near a standard SMA/EMA; AND of ≤ 4 conditions; daily +
  weekly = multi-timeframe; optional symbol scope (watchlist); ineligible rows left out and counted (rule 6); order =
  youngest event, summary rating, symbol (FR-5). Reader `EfCoreTechnicalScreenReader` (close basis, current rows).
  F1–F6 below (scanner contract, combined with fundamentals, AC-6) follow after F204 PR 179.
- [x] F0b. Combined fundamental + technical screen on the own engine (owner 2026-12-15: «own engine now, scanner
  later»; «مدام منتظر نباش»): `TechnicalScreenIntentRules.HasFundamentalPart`; the general scanner parser reads the
  question, technical clarification items dropped (`IsTechnicalTerm`), its symbols (≤ 1,000) scope the technical
  screen; card `FundamentalConditions`; `TechnicalScreenBillingPolicy` 3 credits held and settled (OQ-478); RSI level
  read after the RSI word. Typed contract (F1–F6) still to do.
- [x] F1. Verify how the metric registry can carry timeframe/basis/period parameters; register `TA_*` codes. The registry
  has no parameters, so the timeframe is in the code (`TA_RSI14` daily, `TA_RSI14_W` weekly) and the basis is the
  snapshot's (adjusted close). `Domain/Financial/Metrics/TechnicalMetricCatalog` owns the list (RSI14, three gauges,
  distance from SMA20/50/200, MFI14, ATR%, RVOL; daily + weekly), category `Technical`, period `LatestTradingDay`, no
  dependencies (the recalculation processor never computes them). Owner restarted slice F 2026-12-15 (priority list).
- [x] F2. `SignalCondition` kind in the plan, validator, parser output schema and executor (MA crossover types).
      Done 2026-12-15: `ScannerSignalCondition` + optional `ScannerQueryPlan.SignalConditions`; `ScannerSignalConditions`
      (validator, Persian clarification) maps to the screen's own `MaCrossCondition`, and `ScannerSignalEvaluator` runs
      `TechnicalScreenQuery.MatchAsync` (split out of `ExecuteAsync`), so the scanner and the technical screen use the same
      crossing rules; eligible only; explain-why = `ScannerTableRow.SignalExplanations`. The parser output schema is not
      changed: the chat keeps the technical screen's own path (owner 2026-12-15), the LLM plan emits signals in F204 phase 4.
- [x] F3. `ExpressionCondition` (F204) in the same plan change; shared explain-why. Done 2026-12-15 with F204 phase-3
      tasks 4–6: `ta.*` expression fields (lag only), `MarketExpressionRunner` shared by `screen_market` and the scanner,
      `ScannerTableRow.ExpressionExplanations`. The chat parser does not emit expression conditions yet (F204 phase 4).
- [x] F4. Technical metric source for the executor: `TechnicalMetricSource` reads the newest market date's current
  eligible snapshots (gauges only with a needle; missing = no value); `EfCoreScannerExecutionService` adds them as
  metric rows joined company ↔ `TradingInstruments.InstrumentCode`, so conditions, columns and ranking work unchanged.
  The combined screen (F0b) keeps the technical part on its own rules (TA_* conditions dropped from the scanner plan).
- [x] F5. Scopes: watchlist (033) and multi-timeframe; fund type when F187 is on. Watchlist: optional
      `ScannerUniverseScope.Symbols` (Persian/Arabic letters, ticker/TSE/company symbol); multi-timeframe: weekly `TA_*_W`
      codes, `ta.*_w` fields and weekly crossing conditions. [~] Fund type: the scanner universe is companies, so fund
      types wait until funds join it (F187 categories are used by the technical screen's universe already).
- [x] F6. Regression: every 007/008/094 test and the saved plans give identical results. The new plan members are optional
      collections at the end (old plans and JSON unchanged); unit suite 8877/8881 on 2026-12-15 with only the 4 baseline
      failures, every scanner, technical-screen and Data Tools test green.

### G. Ready filters and chat
- [x] G1. 094 catalog entries (rating, RSI levels, MACD cross, golden/death cross, above/below MA200, near MA). 12 `TA_*`
  ready filters (`TechnicalReadyFilters`, ExecutionKind `TechnicalSnapshot`), listed only while
  `TechnicalAnalysis__ScreenerEnabled` is on (compose `TECHNICAL_SCREENER_ENABLED`, default false); the "RSI / MACD" unsupported
  entry becomes "Ichimoku / Stochastic / CCI alone" then. Industry/instrument scopes rejected for now. Billing = the 094 tariff.
- [~] G2. Fixed phrasings (`TechnicalScreenIntentRules`, gate-routed capability `technical_screen`, 2 credits per OQ-478, web
  list card + Telegram text). Left: Semantic Intent Layer mapping (F196, off) and the «چه بپرسم؟» questions + product-guide
  topic, which go with slice I (public content at launch).

### H. Technical market radar (minimal)
- [x] H1. Daily counts per phase-1 family from `TechnicalSignals`, each opening its list; anomaly note. `TechnicalMarketRadarQuery`:
  12 families (golden/death cross, price × SMA200/SMA50 up/down, MACD cross up/down, RSI < 30 / > 70, rating strong
  positive/negative) on eligible rows of the newest date; each family's question is read by the G2 rules as the same
  conditions (test). Anomaly note for crossing families: ≥ 10 and ≥ 2 × the mean of the previous 20 market dates.
- [x] H2. Web page and Telegram entry. Shipped as a chat answer «رادار تکنیکال بازار» (capability `technical_radar`, free,
  `TechnicalAnalysis__RadarEnabled` / compose `TECHNICAL_RADAR_ENABLED`, default false): web card with one tile per
  family (tap = its list) and a Telegram/Bale text. Deviation: no separate web page; the chat card is the web surface.

### I. Launch
- [x] I1. Switches `TechnicalAnalysis__OverviewEnabled`, `__ScreenerEnabled`, `__RadarEnabled`; credits (OQ-478). All three in compose and `.env.example`, default false; card 1, screen 2 (empty free), radar free.
- [~] I2. CHANGELOG lines (Persian) when the owner turns them on; `docs/` page; handoff §4. Runbook `docs/technical-analysis.md` and the handoff switch rows done; CHANGELOG lines held until the switches go on; «چه بپرسم؟» questions, product-guide topic and `/technical-guide` in the sitemap/llms/help corpus go with the launch.

## Tests

- [ ] Golden tests per indicator (A7), vote rule table, coverage rule, warm-up, crossover states.
- [~] Snapshot idempotency, generation on new event, "as published" reproducibility, no look-ahead. (Idempotency,
      supersede/generation and signal state changes on SQLite and PostgreSQL; look-ahead tests come with the history backfill.)
- [ ] Scanner regression (F6); combined scan determinism; watchlist and multi-timeframe scopes.
- [ ] Frontend (Vitest): card, gauges greyed on low coverage, radar, admin sub-tab.
- [ ] Architecture tests.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green outside `specs/test-baseline.md`.
- [ ] No pending model changes; frontend lint/test/build green for touched files.
- [ ] Acceptance criteria in `user-story.md` checked; docs and handoff updated.
