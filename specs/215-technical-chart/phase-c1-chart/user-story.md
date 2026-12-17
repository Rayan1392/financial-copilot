# User Story: Feature 215 Phase C1 — Sapio chart with indicators

## Feature Folder

`215-technical-chart/phase-c1-chart`

## Layers / Area

Layers: backend | frontend
Area: FinancialData (Technical) · cross-cutting (web, mobile PWA, Telegram and Bale Mini Apps)

## Priority

P1

## Complexity

L

## Depends On

199 phase 0 and phase 1 (adjusted bars, universe, index bars, engine, live price) — done and released (v1.105.0 … v2.4.0).

## References

- `specs/215-technical-chart/design-proposal.md` (approved at Gate A 2026-12-17; OQ-607 … OQ-616)
- `specs/199-technical-analysis/design-proposal.md` §4 (price basis, flags), §5 (indicators), §13.1 (versions)
- Domain: `Domain/Financial/MarketPrices/Technical/Engine/` (`Ta`, `EngineIndicators`, `RatingEngine`, `Pivots`, `TechnicalSeries`), `BarFlagRules.cs`, `TechnicalUniverse.cs`
- Application: `FinancialData/Technical/Bars/AdjustedBarContracts.cs` (`IAdjustedBarStore`), `FinancialData/Technical/Engine/TechnicalInputReader.cs` (InsCode history joins), `FinancialData/Technical/Overview/TechnicalOverviewCard.cs` (live price)
- Golden values: `tests/fixtures/technical-engine/golden.json`, `reference.py`
- Frontend: `src/frontend/src/components/app/telegram-mini-app-bridge.tsx` (already calls `expand()` and `disableVerticalSwipes()`), mobile routes `src/frontend/src/routes/m.*.tsx`, symbol card chips (`SymbolSnapshotFollowUpSuggestionService`, `symbol-prompts.ts`)
- Mockups: `mockups/` (desktop light/dark, phone, phone with sheet, Telegram Mini App; real فولاد bars from the Sapio MCP; library built-ins used only in the mockup)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to open an interactive candlestick chart of any symbol in my universe, switch timeframe and price basis, and add the indicators I use,
so that I can read the price action myself inside Sapio, with the same numbers that Sapio's technical card shows.

## Business Context

Users ask for "a TradingView chart" because TradingView has no Tehran symbols. Sapio already stores ten years of adjusted daily bars and computes the indicators for the gauge card; C1 puts that data on an interactive chart in every client (web, PWA, Telegram and Bale Mini Apps). Drawings, saved charts and Sapio's own analysis come in C2–C4 on the same chart.

## Scope

- Library spike (2 days, KLineChart vs Lightweight Charts) with a short report to the owner; the winner is used below.
- Chart data API: bars by timeframe (daily, weekly, monthly), basis (adjusted, raw), paged backwards; bar flags; today's bar from the live price during the session.
- Monthly series (Shamsi months) next to the existing weekly series.
- Chart adapter (frontend) and TypeScript indicator module held to the C# golden file.
- First indicator set: volume; SMA, EMA, WMA, HMA, VWMA (any period); Bollinger Bands; Ichimoku; Supertrend; pivots (monthly/weekly/daily, classic); panes RSI, MACD, Stochastic, StochRSI, CCI, ADX/DMI, Williams %R, MFI, OBV, ATR, Momentum, Awesome Oscillator, RVOL. Parameters, colour, visibility; max 5 panes on phone, 8 on desktop.
- Indicator choices of the last session are remembered on the device (local storage) until C2 brings saved charts.
- Routes: web `/chart/$symbol`, mobile `/m/chart/$symbol` (used by the Mini Apps), with symbol search, timeframe, basis, full screen.
- Entry points: symbol card chip «نمودار»; technical overview card link; watchlist rows; symbol menu.
- Switch `TechnicalChart__Enabled` (default false); with it off, no entry point is shown and the API answers 404.

## Out Of Scope

- Drawing tools, saved layouts, templates (C2).
- Sapio analysis layers, «تحلیل ساپیو» panel (C3/C4); the button is not shown in C1.
- Chart picture for the Telegram/Bale bot chat and the chat answer «نمودار X» (C3).
- Intraday timeframes (OQ-610, later feature). Public (signed-out) chart (OQ-616).
- More than the first indicator set (C2 list, OQ-609).

## Functional Requirements

1. `GET api/v1/charts/{insCode}/bars?tf=D|W|M&basis=adjusted|raw&before=yyyy-MM-dd&limit=n` returns oldest-first bars before the date (default: up to today), `limit` ≤ 1,500 (default 500 daily / 260 weekly / 120 monthly), each bar with date, Shamsi date, O/H/L/C, volume (null for indices), and flags (halt, limit close, close outside range, derived adjustment, missing O/H/L). Response has `hasMore`, `basis`, `dataVersion`, `generation`, `asOf`.
2. Weekly bars are Saturday–Wednesday weeks and monthly bars are Shamsi months, built from the same daily series as the card (`TechnicalSeries.ToWeekly`, new `ToMonthly`).
3. During the session the last bar is today's bar built from the live price (marked provisional); after the nightly build it is the stored bar.
4. Indices: bars from index values (open = previous value), no volume pane offered. Symbols outside the universe: raw basis only, with the note «این نماد در دامنهٔ تحلیل تکنیکال نیست؛ فقط قیمت خام».
5. The API requires a signed-in user (OQ-616), is rate-limited per user, has an ETag and a short server cache, a request timeout, and logs latency, rows and cache hits. No credit is charged (OQ-611).
6. Indicator values on the chart equal the C# engine for the same series (golden file; CI test fails on mismatch beyond 1e-6 relative).
7. Warm-up: indicator points before their minimum bars are not drawn; a halt gap is not interpolated.
8. Phone and Mini App: bottom bar «اندیکاتور / ترسیم (غیرفعال در C1) / چارت‌ها (غیرفعال) / تمام‌صفحه»; indicator list in a bottom sheet with tabs; pinch zoom and pan; drawing nothing yet, so no swipe conflict beyond pan (Mini App bridge already disables vertical swipes).
9. The chart library is loaded only on the chart routes (not in the main or telegram-image bundles).
10. Persian digits and Shamsi dates on axes and tooltips; the page is RTL, the canvas LTR (time runs left to right).

## Data / Schema

No migration. Reads `IAdjustedBarStore` current generation (needs a new read: bars before a date, limited) and index values; joins confirmed InsCode history links like `TechnicalInputReader`.

## Acceptance Criteria

- [ ] AC-1. فولاد daily, adjusted, opens in under 2 s on a mid-range phone with a warm cache (500 bars), and scrolling left loads older pages until 1395.
- [ ] AC-2. RSI 14, MACD 12/26/9, Stochastic 14/3/3, Ichimoku and SMA 50/200 on the chart equal the technical card's values for فولاد, خودرو and the total index on the same date and basis (spot check) and the golden test passes.
- [ ] AC-3. Weekly and monthly bars of فولاد match a hand check of two weeks and one Shamsi month (open = first day's open, close = last day's close, high/low/volume over the period).
- [ ] AC-4. In the Telegram and Bale Mini Apps on a phone, pan and pinch zoom do not close or scroll the Mini App.
- [ ] AC-5. With `TechnicalChart__Enabled=false` no entry point is shown and the API returns 404.
- [ ] AC-6. A halted stretch (فولاد 2026-02-25 … 2026-08-08) shows a gap marker, not a straight interpolated line, and indicators restart their warm-up only as the engine does.
- [ ] AC-7. Lighthouse/bundle check: the main bundle size does not grow by more than 5 KB gzip (library lazy-loaded).

## Assumptions

- The spike's winner is KLineChart (OQ-607); if Lightweight Charts wins, tasks 3.x change library only, the adapter keeps the same interface.
- Live price for today's bar comes from the same source as the card's live price line.
