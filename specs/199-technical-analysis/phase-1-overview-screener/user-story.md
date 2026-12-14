# User Story: Feature 199 Phase 1 — Technical Overview and First Screener

> **Status: Gate B approved 2026-12-14 19:42 UTC (owner card, with F204 phase 3).** Scope items marked *(checkpoint)* are fixed by the owner from the phase-0
> coverage report (OQ-493) before Gate B; the numbers go into §"Phase-0 Inputs" when the report is in. The scanner contract change is planned together with Feature 204 phase 3
> (`ExpressionCondition`, OQ-512).

## Feature Folder

`199-technical-analysis/phase-1-overview-screener`

## Layers / Area

Layers: database, backend, frontend, telegram-gateway (picture only)
Area: FinancialData, Scanner, AI, Telegram, Administration

## Priority

P1

## Complexity

XL (split into the slices of `tasks.md`; each slice is its own PR)

## Depends On

199 phase 0 (adjusted bars B5, flags B3–B4, requirement matrix B7, base volume B9, InsCode links B10, universe B11,
coverage C1–C3), 007/008 scanner parser and executor, 094 ready filters, 033 followed symbols, 191 Telegram pictures,
204 phase 1 (`FilterExpression`), 196 Semantic Intent Layer (optional, switch Off in prod)

## References

- `specs/199-technical-analysis/design-proposal.md` (Gate A rev 3): §1 (TradingView rules), §4.3 (validity per data
  requirement), §5 (rating, engine indicators, coverage rule, pivots, timeframes), §6 (MA crossovers), §11 (scanner
  integration, ranking, ready filters, radar), §12 (validation), §13–§13.1 (architecture, versioning), §15 (wording),
  §16 (credits), §18 (draft acceptance criteria)
- `specs/204-sapio-data-mcp/design-proposal.md` §5 and phase 3 (`ExpressionCondition`)
- Code: `ScannerQueryPlan` / `ScannerCondition` (`Application/Scanner/ScannerPlanContracts.cs`),
  `EfCoreScannerExecutionService`, 094 ready filters, `FilterExpression` (`Domain/Financial/MarketFilters`),
  `TechnicalBarBuilder` / `IndicatorDataRequirements` / `TechnicalRatingVotes` (`Domain/Financial/MarketPrices/Technical`),
  `IAdjustedBarStore`, `InsCodeContinuityService`
- Open questions: OQ-473, OQ-478, OQ-479, OQ-481, OQ-487, OQ-488, OQ-491, OQ-492, OQ-493

## Phase-0 Inputs (decided 2026-12-11..14)

- **Universe (OQ-477, B11):** normal board only; shares IRO1/IRO3/IRO7; equity, index, sector and leveraged funds; gold,
  silver and commodity funds (with «سینرژی»); indices separate; fixed-income, mixed and project funds out; a fund without
  an F187 category is listed but not analysed (owner 2026-12-14: no fix needed now). Production 2026-12-14: shares 724 of
  1,601 eligible, equity funds 156/165, commodity funds 36/39, indices 122, 43 funds without a category.
- **Eligibility (PR 164, owner option A):** one halt (≥ 5 untraded market days) is left out of the traded-day count; the
  card shows a halt warning («توقف N روزه»; data note when a long average still spans the halt, e.g. the war closure
  1404/12/06–1405/02/29 and فولاد's longer halt to 1405/05/17).
- **Price bands (B13):** per-market band periods sampled from TSETMC and applied by the owner, so `limit-close` flags are
  known for history; `limit-close` stays a fact flag (never invalidates).
- **Base volume (OQ-486):** latest value only; `below-base-volume` is a fact note, not a vote input.
- **Order book (B8):** deferred; no «صف» claims in phase 1.
- **Coverage (C3, OQ-493, owner 2026-12-14):** prod report 22:35 Tehran: eligible shares 724 (daily needle rule 98%, weekly 89%), equity funds 156 (94%/54%), commodity funds 36 (94%/42%); median 26 votes. Scope: daily and weekly for every analysed class, monthly pivots, indices in a later slice (no adjusted bars). «Close outside the day's range» (13% IRO1, 23% IRO7 bars, TSE closing-price rule) is a fact flag, not a defect.

## UI Mockups (for Gate B)

**Mockups approved by the owner 2026-12-14 19:40 UTC** (the card layout; Gate B for the plan is still pending).

`mockups/` (illustrative numbers, not real data): web light `f199-card-light.png`, dark `f199-card-dark.png`, phone
`f199-card-mobile.png`, low coverage (summary and MA needles hidden, "n از m رای" kept) `f199-card-low.png`, Telegram
picture `f199-card-telegram.png`; source `card.html`. Gauge geometry: five equal sectors, negative left, positive right,
needle at the rating value (−1…+1); a group below the coverage rule shows no needle.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want a TradingView-style technical summary of a symbol («وضعیت تکنیکال فولاد») and screeners that combine technical
conditions with the fundamental, valuation and sales conditions Sapio already has,
so that I can find and check candidates with one tool, with the same numbers everywhere and a clear statement of what
the data could and could not support.

## Business Context

Phase 0 built the data. Phase 1 is the first user-visible release: the overview card, MA crossovers, threshold filters,
combined scans and a minimal market radar (owner note 7: screener breadth and combined conditions come before more
indicators). Today «تحلیل تکنیکال X» goes to TahlilApp or a refusal (OQ-479) and the scanner has no technical metric.

## Scope

1. **Engine (domain, pure):** the 26 rating indicators with TradingView parameters and rules, the 6 engine indicators
   (ATR 14, MFI 14, OBV, Bollinger 20/2 with bandwidth, RVOL, Supertrend 10/3), pivots (Classic, Fibonacci, Camarilla,
   Woodie, DM), weekly series from daily bars (Saturday–Friday), validity per indicator from the B7 matrix, warm-up
   (value after `period` bars; EMA-type marked converging until `2 × period`).
2. **Rating:** votes −1/0/+1, group means, summary, labels «مثبت قوی · مثبت · خنثی · منفی · منفی قوی»; gauge needle only
   when each group has ≥ 80% of its applicable votes (OQ-487), otherwise «پوشش ناکافی اندیکاتورها»; missing votes never
   count as neutral.
3. **MA crossovers:** price × MA and MA × MA for SMA/EMA 5, 10, 20, 30, 50, 100, 200, golden/death cross (50 × 200),
   % distance from each MA; states *occurred* and *confirmed* (rule per OQ-488, both stored); other periods 2–250 on demand
   from stored bars, bounded and cached per (date, basis, period).
4. **History join:** confirmed InsCode links (B10) join the old code's bars before the new code's, in the engine input
   only (stored bars unchanged).
5. **Snapshot and signals:** an end-of-day job after the trade sync writes `TechnicalDailySnapshots` (one row per
   instrument, date, timeframe, basis, `AlgorithmVersion`, `DataVersion`: votes, values, ratings, coverage, pivots,
   validity) and append-only `TechnicalSignals` (crossover events with state and as-of). Generations per design §13.1:
   current view and "as published" view.
6. **Overview:** query + answer card on the web and as a Telegram picture (F191 path), with "n از m رای" per group, the
   six engine indicators, pivots, recent crossovers, data notes (limit-close days, below-base-volume, defects, a halt
   inside the window of a shown average), the
   disclaimer (§15) and a link to the guide page. Routing: «تحلیل تکنیکال X» / «وضعیت تکنیکال X» go to the overview
   (OQ-479).
7. **Scanner contract change (joint with F204 phase 3, OQ-492 / OQ-512):**
   - technical metric codes in the metric registry, each with timeframe and basis (`TA_RATING_SUMMARY`,
     `TA_RATING_OSC`, `TA_RATING_MA`, `TA_RSI_14`, `TA_MACD_HIST`, `TA_ADX_14`, `TA_DIST_MA_PCT(period, kind)`,
     `TA_RVOL`, `TA_ATR_PCT`, …) read from the snapshot, combined with existing metrics through AND and explain-why;
   - a new condition kind `SignalCondition {signalType, direction, state, timeframe, basis, withinTradingDays, params}`
     (phase 1 signal types: MA crossovers only);
   - F204's `ExpressionCondition {expression, universe, asOf}` added in the same change;
   - existing plans keep their meaning (additive change; 008/094 regression suite).
8. **Scopes:** whole eligible universe (B11), industry (existing), fund type (F187 when on), **my watchlist** (033), and
   simple multi-timeframe (the same condition on daily and weekly).
9. **Ready filters** (094 catalog): rating positive/negative, RSI levels, MACD cross, golden/death cross, price above/below
   MA200, near MA (≤ x%). Listed in Telegram menus and «چه بپرسم؟».
10. **Minimal technical market radar** («رادار تکنیکال بازار», `TechnicalMarketRadar`): daily counts per phase-1 signal
    family, each opening its list; anomaly note when a family fires on an unusual share of the market.
11. **Guide page** for the method, labels and limits; disclaimer on every surface.
12. **Admin:** snapshot job runs (summary, per-family counts, failures) as a sub-tab of «پوشش داده تکنیکال».
13. *(checkpoint)* weekly timeframe in v1, which votes ship, indices in the overview, monthly — fixed at OQ-493.

## Out Of Scope

Trend/structure, S/R zones, trend lines (phase 2); divergences (phase 3); patterns (phase 4); alerts and watchlist
monitoring through the 093 radar, LLM explanation text (phase 5); intraday updates (OQ-481: EOD + live-price line);
«صف» claims (B8 deferred); targets.

## Functional Requirements

1. Every indicator value equals a golden reference computed offline on the same input (1e-6 relative); a set of the
   owner's TradingView screenshots for TSE symbols is compared and differences explained (basis, adjustment).
2. An indicator whose window contains a defect that invalidates its data family (B7) has no value and its vote is
   missing; a fact flag never invalidates.
3. The snapshot is idempotent per (date, versions); a per-symbol failure does not stop the job; a late adjustment event
   recomputes the affected instruments as a new generation.
4. Chat and cards read stored rows only; on-demand MA periods are the only computation and are bounded (eligible universe
   × ≤ 3,000 bars).
5. A combined scan returns identical ordered results twice on the same snapshot, with explain-why per condition and
   declared tie-breakers (signal recency, quality, traded value).
6. Ineligible or degraded rows never enter default screener results; the reason is shown on the card.
7. The LLM (when the intent layer is on) only maps text to metric codes / signal types / parameters; the backend
   validates and executes.

## Data Model (new tables, `FinancialIngestionDbContext`)

- `TechnicalSnapshotRuns` (date, versions, status, counts, failures).
- `TechnicalDailySnapshots` (InsCode, TradingDate, Timeframe, Basis, AlgorithmVersion, DataVersion, Generation,
  SupersededAt, ratings, votes JSON, indicator values JSON, coverage, validity flags, pivots JSON).
- `TechnicalSignals` (Id, InsCode, TradingDate, Timeframe, Basis, SignalType, Direction, State, Params JSON, versions,
  Generation, SupersededAt).
- Metric registry rows for the `TA_*` codes (existing registry, new codes only).

## Acceptance Criteria (draft)

1. Golden tests pass for all 32 indicators and the five pivot kinds; the 26 votes and three ratings follow the TV rule
   table.
2. A gauge needle appears only when each group meets the coverage rule; the card shows "n از m رای".
3. No stored bar is altered; validity follows the B7 matrix; `limit-close` alone never invalidates.
4. No snapshot value or signal uses data or adjustment events after its as-of date.
5. After a new adjustment event the affected instrument gets a new generation; "as published" rows of earlier days stay
   unchanged and reproducible.
6. «سهم‌های P/E زیر ۶ که قیمتشان بالای میانگین ۲۰۰ روزه رفته» returns the same ordered list twice with explain-why per
   condition; an existing scanner plan returns the same result as before the change (regression).
7. «سهم‌های واچ‌لیست من که امروز طلایی‌کراس داشته‌اند» uses the followed symbols only.
8. The same condition on daily and weekly returns only symbols meeting both.
9. The disclaimer is on every card, picture, list and radar view; the guide page is public.
10. «تحلیل تکنیکال فولاد» answers with the overview card, not TahlilApp or a refusal, when `TechnicalAnalysis__OverviewEnabled`
    is on; with the switch off, today's behaviour is unchanged.

## Assumptions

- Phase-0 coverage is enough for daily SMA/EMA 200 on most eligible shares; weekly 200-period averages need ≥ 200 weeks
  and are expected to be missing for many symbols (the coverage rule decides the needle).
- The scanner's metric registry can carry timeframe and basis as parameters of a metric code without changing existing
  codes (to verify in slice F1).
- Credits (OQ-478) are config; proposal §16 (card 1, screener 2, combined 3, radar counts free).
