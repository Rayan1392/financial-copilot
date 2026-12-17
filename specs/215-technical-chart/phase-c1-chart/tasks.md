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

- [ ] 2.1 Domain: `TechnicalSeries.ToMonthly()` (Shamsi months, same rules as weekly) + tests.
- [ ] 2.2 Application `FinancialData/Technical/Chart/ChartBarsQuery`: basis, timeframe, paging (`before`, `limit` bounds), InsCode history join, index series, outside-universe raw-only, today's provisional bar from live price, flags → chart flag list; contracts as plain records.
- [ ] 2.3 `IAdjustedBarStore.ReadCurrentBeforeAsync(insCode, before, limit)` + EF implementation and index check (query plan on the 2M-row table).
- [ ] 2.4 API `ChartsController` `GET api/v1/charts/{insCode}/bars` (signed-in policy, rate limit, ETag, 2-minute cache during session / until nightly after close, timeout, structured logs); symbol → InsCode lookup endpoint reused from search.
- [ ] 2.5 Switch `TechnicalChart__Enabled` (`TECHNICAL_CHART_ENABLED` in .env template), 404 when off; capability flag for the frontend.

### 3. Frontend: indicators module

- [ ] 3.1 `src/frontend/src/lib/chart/indicators/` TypeScript port of `Ta` primitives and the C1 indicator set (pure functions, no library types).
- [ ] 3.2 Golden parity test (Vitest) reading `tests/fixtures/technical-engine/golden.json`; extend `reference.py`/golden with indicators the card does not use yet (HMA, VWMA, Supertrend, ATR, Ichimoku lines) and the same cases in the C# tests.
- [ ] 3.3 Indicator catalog (name fa/en, params with bounds, default colours, pane or overlay, minimum bars).

### 4. Frontend: chart

- [ ] 4.1 `ChartAdapter` interface + implementation for the chosen library (lazy import), theme from CSS variables (light/dark), Persian digits, Shamsi axis labels, flags as markers, gap markers on halts.
- [ ] 4.2 Data loader with backward paging and today's bar refresh (poll the bars endpoint each 60 s in session only, stop when hidden).
- [ ] 4.3 Web route `/chart/$symbol`: top bar (symbol search, D/W/M, basis, indicators, full screen), side panel tabs (اندیکاتورها active; ترسیم‌ها/چارت‌های من shown as «به‌زودی» — or hidden, owner's call at Gate B), compact per owner UI rule.
- [ ] 4.4 Mobile route `/m/chart/$symbol`: bottom bar + bottom sheet tabs, landscape, panes ≤ 5; Mini App back button closes the sheet first.
- [ ] 4.5 Device-local memory of indicator choices per user (localStorage, versioned key).
- [ ] 4.6 Bundle guard test: library not imported by the main entry or the telegram-image bundles (extend `telegram-image/__tests__/bundle-imports.test.ts`).

### 5. Entry points

- [ ] 5.1 Symbol card chip «نمودار X» (snapshot chips + symbol menu `symbol-prompts.ts`) opening the chart route (no chat message, no credit).
- [ ] 5.2 Technical overview card link «نمودار»; watchlist row action (web + mobile).
- [ ] 5.3 Guide: one short section in `/technical-guide` and the product guide topic.

### 6. Launch

- [ ] 6.1 Verify AC-1 … AC-7 on prod data with the switch on for admins only (owner), then for all.
- [ ] 6.2 CHANGELOG Added line (Persian) when the owner turns the switch on.
- [ ] 6.3 `docs/technical-analysis.md` runbook: switch, API, cache, limits.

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
