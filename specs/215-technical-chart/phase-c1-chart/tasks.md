# Tasks: Feature 215 Phase C1 — Sapio chart with indicators

Status: **Gate B approved by Kamran on 2026-12-17 15:22 UTC** (card «تأیید طبق پیشنهادها»: hide ترسیم/چارت‌های من until C2; default daily adjusted ~2 years with MA 20/50/200 + volume + RSI; admins first, then all).

## Feature Folder

`215-technical-chart/phase-c1-chart`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (2026-12-17).
- [x] Depends On done: F199 phase 0 and phase 1 released.
- [ ] Read `user-story.md`, the design proposal and F199 §4–§5.
- [x] No open question blocks this phase (OQ-607 … OQ-616 answered at Gate A).

## Implementation Tasks (one PR per group, switch off until 6)

### 1. Spike (owner checkpoint)

- [x] 1.1 Throw-away branch: same screen with KLineChart 10 and Lightweight Charts 5 on real فولاد bars; test web, PWA, Telegram and Bale Mini Apps on a phone (pan, pinch, long-press, RTL page, Persian digits, 10 years of bars, 6 panes).
- [x] 1.2 Short report with screenshots/video and a recommendation; owner confirms the library (only if KLineChart loses does the plan change). Done 2026-12-17: `spike-report.md`, KLineChart kept (it won; no plan change). Real messenger WebViews checked at launch (AC-4).

### 2. Backend: chart bars

- [x] 2.1 Domain: `TechnicalSeries.ToMonthly()` (Shamsi months, same rules as weekly) + tests. (`TechnicalTimeframe.Monthly`; weekly and monthly share one grouping method.)
- [x] 2.2 Application `FinancialData/Technical/Chart/ChartBarsQuery`: basis, timeframe, paging (`before`, `limit` bounds), InsCode history join, index series, outside-universe raw-only, today's provisional bar from live price, flags → chart flag list; contracts as plain records.
- [x] 2.3 ~~`IAdjustedBarStore.ReadCurrentBeforeAsync`~~ not needed: the query reads the joined series once through `TechnicalInputReader` (≤ 3,000 bars, the engine's own read) and keeps it in a bounded memory cache (`MemoryChartSeriesCache`, 300 instruments, 5 minutes), then pages in memory. Same numbers as the engine by construction.
- [x] 2.4 API `ChartsController` `GET api/v1/charts/{insCode}/bars` (signed-in policy, rate limit, ETag, 2-minute cache during session / until nightly after close, timeout, structured logs); symbol → InsCode lookup endpoint reused from search.
- [x] 2.5 Switch `TechnicalChart__Audience` = Off | Admins | All (`TECHNICAL_CHART_AUDIENCE`, default Off; matches the Gate B rollout «admins first, then all»), 404 when the caller is outside it; `GET api/v1/charts/status` for the frontend.

### 3. Frontend: indicators module

- [x] 3.1 `src/frontend/src/lib/chart/indicators/` TypeScript port of `Ta` primitives and the C1 indicator set (pure functions, no library types). `ta.ts`, `indicators.ts`; Ichimoku cloud drawn displaced by displacement − 1 as on TradingView (engine values stay undisplaced), projection past the newest bar not drawn in C1.
- [x] 3.2 Golden parity test (Vitest) reading `tests/fixtures/technical-engine/golden.json`; extend `reference.py`/golden with indicators the card does not use yet (HMA, VWMA, Supertrend, ATR, Ichimoku lines) and the same cases in the C# tests. Golden gained BB20Lower, Supertrend10-3, Ichimoku conversion/span B, MACD signal, Stochastic/StochRSI %D, ±DI (existing values unchanged); C# now also checks BB lower and Supertrend; Vitest `__tests__/golden-parity.test.ts` compares 34 golden values at 1e-6.
- [x] 3.3 Indicator catalog (name fa/en, params with bounds, default colours, pane or overlay, minimum bars).

### 4. Frontend: chart

- [x] 4.1 `ChartAdapter` interface + implementation for the chosen library (lazy import), theme from CSS variables (light/dark), Persian digits, Shamsi axis labels, flags as markers, gap markers on halts. Done: `lib/chart/adapter.ts` (interface, dynamic import) + `kline-adapter.ts` (KLineChart 10.1.1 custom indicators whose calc runs the golden-checked TS module; Persian digits, Shamsi axis/tooltip, «توقف» gap marker on PostHalt bars, triangles on LimitClose, live price line, Ichimoku cloud fill); theme from CSS variables resolved to rgb for old WebViews (`theme.ts`).
- [x] 4.2 Data loader with backward paging and today's bar refresh (poll the bars endpoint each 60 s in session only, stop when hidden). Done: `use-chart-series.ts` (server fns `chart.functions.ts`; 60 s refresh of the newest bar with limit 1, only while visible).
- [x] 4.3 Web route `/chart/$symbol`: top bar (symbol search, D/W/M, basis, indicators, full screen), side panel tabs (اندیکاتورها active; ترسیم‌ها/چارت‌های من shown as «به‌زودی» — or hidden, owner's call at Gate B), compact per owner UI rule. Done: standalone `routes/chart.$symbol.tsx` (no app sidebar, full width); side panel shows only «اندیکاتورها» (other tabs hidden per Gate B).
- [x] 4.4 Mobile route `/m/chart/$symbol`: bottom bar + bottom sheet tabs, landscape, panes ≤ 5; Mini App back button closes the sheet first. Done: `routes/m.chart.$symbol.tsx`; the sheet pushes a history entry so the Mini App/system back button closes it first; `/chart/X` ↔ `/m/chart/X` in `experience/path-map.ts`.
- [x] 4.5 Device-local memory of indicator choices per user (localStorage, versioned key). Done: `indicator-memory.ts`, key `sapio.chart.indicators.v1`; device-local, not per user (deviation: a shared device keeps one set; C2 saved charts are per user).
- [x] 4.6 Bundle guard test: library not imported by the main entry or the telegram-image bundles (extend `telegram-image/__tests__/bundle-imports.test.ts`). Done: `lib/chart/__tests__/bundle-guard.test.ts` (only kline-adapter imports klinecharts; adapter only by dynamic import). Build: library in its own chunk, 66 KB gzip.

### 5. Entry points

- [x] 5.1 Symbol card chip «نمودار X» (snapshot chips + symbol menu `symbol-prompts.ts`) opening the chart route (no chat message, no credit). Done as a link, not a backend chip (a chip sends a chat message): «نمودار» on the symbol card header (`ChartLink` slot, picture view untouched), «نمودار X» first in the desktop symbol menu and the mobile symbol sheet; all hidden unless `GET charts/status` says enabled.
- [x] 5.2 Technical overview card link «نمودار»; watchlist row action (web + mobile). Done: «نمودار تعاملی» on the technical overview card; watchlist rows open the symbol sheet, which carries the chart row.
- [x] 5.3 Guide: one short section in `/technical-guide` and the product guide topic. Deferred to launch (6.x): the guides are public, so the section ships with the switch going to All. Done at launch (2026-12-18): `/technical-guide#chart`, product guide «تحلیل تکنیکال» step, help corpus regenerated.

### 6. Launch

- [ ] 6.1 Verify AC-1 … AC-7 on prod data with the switch on for admins only (owner), then for all.
- [x] 6.2 CHANGELOG Added line (Persian) when the owner turns the switch on. Owner set All by 2026-12-18 15:10 UTC; Added line under [Unreleased].
- [x] 6.3 `docs/technical-analysis.md` runbook: switch, API, cache, limits. Section «Sapio chart» in `docs/technical-analysis.md`.

## Deviations from the plan (implementation)

- Today's price is sent as a live price line (`live`), not as a provisional candle: the live quote has no open/high/low (FR-3).
- Symbols without adjusted bars answer `NoBars` (404) instead of a raw-only chart (FR-4): every instrument in the technical universe has adjusted bars; others are not charted in C1.
- Switch is `TechnicalChart:Audience` (Off/Admins/All) instead of a boolean, for the admins-first rollout.
- All C1 groups ship in one branch/PR (`claude/project-thread-6gvr4a`, PR 255) instead of one PR per group: this session can push only that branch.

## Decisions Asked At Gate B (recommendation in brackets)

| Question | Recommendation |
|---|---|
| Show «ترسیم / چارت‌های من» tabs as «به‌زودی» in C1 or hide them | hide until C2 (no dead buttons) |
| Default view on open | daily, adjusted, last ~2 years, MA 20/50/200 + volume + RSI |
| Who sees it first | admins for a day, then all signed-in users |

## Tests

- [ ] Unit: `ToMonthly`, `ChartBarsQuery` (paging bounds, index, outside universe, provisional bar), controller auth/404.
- [ ] Integration: bars endpoint against PostgreSQL test DB (paging, ETag).
- [ ] Frontend: golden parity, catalog bounds, adapter mapping, bundle guard.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build`, `npm run build:telegram-image` green; `npm run typecheck` adds no error beyond the baseline.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated: `specs/README.md`, `docs/technical-analysis.md`.
- [ ] CHANGELOG line under `## [Unreleased]` when the switch goes on.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
