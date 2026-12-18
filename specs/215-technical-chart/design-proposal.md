# Feature 215 — Sapio Chart: interactive price chart with indicators, saved layouts and Sapio's own analysis

| | |
|---|---|
| **Status** | **Gate A: Approved by Kamran on 2026-12-17** (decision card 15:18 UTC, «تأیید طبق پیشنهادها»: every OQ answered as recommended). Gate B is per phase; phase C1 plan in `phase-c1-chart/`. |
| Feature folder | `specs/215-technical-chart/` (provisional number; renumber at merge if taken) |
| Layers / Area | frontend, backend, database, telegram-gateway (pictures only) · FinancialData (Technical), Conversations |
| Priority / Complexity | P1 · XL (delivered in phases, §10) |
| Depends on | 199 (adjusted bars, universe, engine, snapshots, live price, index bars; phases 2 and 4 of its design are built *inside* this feature, §6), 033 (followed symbols / watchlists), 156 (symbol card chips), 191 (headless-Chromium pictures), 200/202 (Telegram and Bale Mini Apps) |
| Base | `develop` at `a29de0f` (v2.4.0), read 2026-12-17 |
| Open questions | OQ-CH-01 … OQ-CH-10 = OQ-607 … OQ-616 in `specs/open-questions.md` (answered at Gate A as recommended) |
| Requested by | Kamran, 2026-12-17: «برای پیاده سازی چارت تریدینگ ویو در ساپیو پلن کن…» — all indicators, save/load chart, Sapio analyses on the chart (patterns, support/resistance, channels) |

## 1. What the owner asked for

1. A TradingView-like interactive chart inside Sapio.
2. "All" indicator features (add, configure, remove indicators; oscillator panes).
3. Save and load charts (layouts: symbol, timeframe, indicators, drawings).
4. Sapio analyses the chart itself and draws the result: detected patterns, support and resistance, channels.
5. Same feature on the web app, the mobile PWA, and the Telegram and Bale Mini Apps (coordinator brief; owner UI rule: compact, tabs, not long stacked sections).

## 2. What already exists (verified in the repository)

| Need | Exists | Where |
|---|---|---|
| Daily OHLCV history since 1395, adjusted (dividends, capital increases via BUG-158 derived adjustments), raw basis | Yes | F199 phase 0: `Domain/Financial/MarketPrices/Technical/TechnicalBarBuilder.cs`, adjusted-bar store, switch `TechnicalBars__Enabled` (on) |
| Bar quality flags (limit close, halts, close outside range, derived adjustment) | Yes | `BarFlagRules.cs` |
| Universe (shares NO board, equity/commodity ETFs, gold, indices) | Yes | `TechnicalUniverse.cs`, admin «دامنهٔ نمادها» |
| Index bars (open = previous value, no volume) | Yes | F199 change index-gauges |
| Indicator math (SMA/EMA/RMA/WMA/HMA/VWMA, RSI, Stoch, StochRSI, CCI, ADX, AO, Momentum, MACD, Williams %R, Bull/Bear power, UO, Ichimoku, MFI, OBV, RVOL, pivots) with golden-value tests | Yes, server side (C#) | `Technical/Engine/Ta.cs`, `EngineIndicators.cs`, `RatingEngine.cs`, `Pivots.cs`; fixtures `tests/fixtures/technical-engine/golden.json`, `reference.py` |
| MA crossovers as dated events | Yes | `Engine/MaCrossovers.cs` |
| Live last price on the card | Yes | F199 PR 189 |
| Watchlists | Yes | `WatchlistsController` (F033) |
| Pictures rendered by headless Chromium in the API | Yes | `TelegramFinancialStatementImageRenderer`, `src/frontend/src/telegram-image/` |
| Swings, market structure, support/resistance zones, trend lines, channels | **No** — designed in F199 §7–§8 (phase 2), not built | — |
| Classic patterns (double top/bottom, flags, triangles, ranges) | **No** — designed in F199 §10 (phase 4), not built | — |
| Divergences | **No** — F199 §9 (phase 3), not built | — |
| An interactive price chart for users | **No** — the frontend has only `recharts` (line/bar charts), no candlestick chart | `src/frontend/package.json` |
| Intraday (minute) bars | **No** — only daily bars are stored | — |

So the data and the indicator math are ready. The chart surface, the saved-layout store and Sapio's structural analysis (S/R, trend lines, channels, patterns) are new work. The analysis part is exactly F199 phases 2 and 4: this feature builds them once, and the screener, the card and the chart all read the same stored results (one owner for each fact).

## 3. Charting library — the real decision (OQ-CH-01)

Checked on the web on 2026-12-17 (sources at the end).

| | **TradingView Advanced Charts** (Charting Library) | **TradingView Lightweight Charts v5** | **KLineChart v10** |
|---|---|---|---|
| Licence | Proprietary, free licence by application; source closed, GitHub access only after approval | Apache-2.0, open source (5.4.0, 2026-12-09) | Apache-2.0, open source (10.1.1), zero dependencies, ~40 KB gzip |
| Indicators | 100+ built in | **None built in** (we add them as series/panes) | ~25 built in (MA, EMA, BOLL, MACD, RSI, KDJ, CCI, DMI, OBV, SAR, VOL…), custom indicators by API |
| Drawing tools | 80+ built in | **None built in** (community plugins or our own primitives) | ~15 built in (lines, rays, segments, horizontal/vertical, price channel, parallel lines, Fibonacci, annotation, tag), custom overlays by API |
| Save / load | Built-in save/load API + adapter for our server | None (our own) | None (our own; overlays/indicators are serialisable) |
| Panes, touch, mobile | Yes | Yes (multi-pane since v5) | Yes (mobile supported) |
| Conditions | Registered legal entity (no individuals), **public web project, not for personal use; secondary sources say not behind a paywall**, dedicated domain owned by the licensee, live site reviewed, **TradingView logo must stay**. TradingView's own terms exclude Iran from its eligible territories and sanctions targets. | Attribution notice + link to tradingview.com on the page (the default logo option satisfies it) | Apache NOTICE only |
| Fit for Sapio | **Very unlikely to be granted**: Sapio is an Iranian product on `sapioai.ir`, behind sign-in and credits. Even if granted, a closed bundle we cannot patch, licence revocable, and an RTL/Persian UI we cannot fully control. | Best-known look ("TradingView" feel), very well maintained; we must build drawing tools and the indicator menu ourselves (large, especially touch drawing on phones) | Fastest route to "indicators + drawings + touch" out of the box; smaller community; documentation partly Chinese-first |

**Recommendation: KLineChart v10**, behind our own chart adapter and our own saved-layout format (§5), so the library can be swapped later. The first step of phase C1 is a two-day spike: the same screen built with KLineChart and with Lightweight Charts, tested in the PWA and inside the Telegram and Bale Mini Apps on a real phone (touch drawing, pinch zoom, vertical-swipe conflict with the messenger, Persian digits and RTL page around an LTR chart). If KLineChart fails the spike, we fall back to Lightweight Charts and build the drawing tools ourselves (C2 grows by roughly a third). Advanced Charts is not recommended: we can apply, but nothing in the plan should wait for it.

Note on the name: whichever library is used, we call it «نمودار ساپیو» in the product, not «تریدینگ‌ویو» (TradingView is a trademark; Lightweight Charts would still show its required attribution link).

## 4. Indicators — one set of numbers (OQ-CH-02)

The chart's indicator values must equal the gauge card's values for the same symbol, date and basis; otherwise users will see two different RSIs from Sapio.

- **Recommendation:** compute chart indicators in the browser (instant parameter changes, no server round trip per tweak) with a TypeScript port of `Ta.cs`, and test it against the **same** golden file the C# engine uses (`tests/fixtures/technical-engine/golden.json`). A CI test fails if the two disagree. The C# engine stays the owner for screener, card and analysis results.
- Library built-in indicators are not used where our engine has the indicator (their formulas differ in warm-up and smoothing). The library is a renderer.
- First indicator set (C1): volume, SMA/EMA/WMA/HMA (any period), Bollinger Bands, Ichimoku, Supertrend, VWMA, pivots (monthly/weekly/daily, as on the card); panes: RSI, MACD, Stochastic, StochRSI, CCI, ADX/DMI, Williams %R, MFI, OBV, ATR, Momentum, AO. That covers every indicator in the rating plus the engine extras. More (Parabolic SAR, Keltner, Donchian, Aroon, CMF, TRIX…) are added in C2 from a short list the owner approves (OQ-CH-03): "all indicators" of TradingView is 100+, many rarely used; we propose the 30 that Tehran traders use most and an "add on request" path.
- Each indicator has defaults, editable parameters, colour, and visibility; up to 5 panes on a phone, 8 on desktop (bounded so phones stay fast).

## 5. Saved charts (layouts)

- **Aggregate `ChartLayout`** (Conversations/user-owned data, not market data): owner user id, name, symbol (InsCode + display symbol) or "any symbol" template, timeframe, price basis (adjusted/raw), indicator list with parameters and styles, user drawings, Sapio-analysis layers on/off, schema version, created/updated, last opened.
- Stored as our own versioned JSON (`ChartLayoutDocument v1`), **not** the library's internal state. The adapter maps to/from the library. Drawing anchors are stored as (date, price), never pixels, so a layout survives a library change and a new adjustment generation (prices are re-mapped by the stored adjustment factor when the basis is adjusted; flagged if the bar no longer exists).
- Operations: autosave of the "last chart" per user and symbol; named layouts; templates (indicators only, apply to any symbol); duplicate, rename, delete; open from symbol page, watchlist and chat.
- Limits (bounded storage, release-it): max layouts per plan (OQ-CH-05), max 200 drawings and 15 indicators per layout, document ≤ 64 KB, validated on the server (schema, sizes, finite numbers).
- API (`api/v1/chart-layouts`): list (paged), get, create, update (optimistic concurrency by version), delete. Authorised per user (no cross-user reads).
- Out of scope now: sharing a layout by link, publishing ideas (OQ-CH-08, later).

## 6. Sapio's own analysis on the chart

This is F199 §7, §8, §10 (phases 2 and 4), built here because the chart is the first place where geometry is shown. The design in F199 stays; the summary:

- **Swings** (fractal pivots, K bars each side, ignore swings < 1.5 × ATR), confirmed only after K right bars (no repainting).
- **Support/resistance zones** from clusters of confirmed swing highs/lows (width 0.5 × ATR): zone [low, high], touches, first/last touch, strength score, role flip when broken. Chart: shaded band with strength label «حمایت قوی / مقاومت».
- **Trend lines** through ≥ 2–3 confirmed swings; **channels** = parallel lines fitted to swings (rising, falling, horizontal range). Chart: lines with touch markers; break and retest events marked.
- **Trend state** (up/down/range from structure + MA50/200 + ADX) as a small label on the chart.
- **Patterns** (phase C4): double top/bottom with neckline, flag/pennant, ascending/descending/symmetric triangle, rectangle; lifecycle «در حال شکل‌گیری → نزدیک به شکست → تأییدشده → باطل‌شده / منقضی», trigger and invalidation levels drawn. Head-and-shoulders and wedges later (F199 phase 6). Per F199 §12, no detector is shown to users before its event study and the owner's review of precision on an analyst-labelled sample.
- **Divergences** (RSI, MACD line, MACD histogram, MFI) drawn on price and indicator panes — optional in C3, else C4 (OQ-CH-06).
- Every object is a stored, dated, versioned record (`AlgorithmVersion`, `DataVersion` as in F199 §13.1) with its geometry; the chart asks `GET api/v1/charts/{insCode}/analysis?tf=&basis=&from=&to=` and draws what it gets. The same records feed screener conditions («نزدیک حمایت معتبر», «شکست کانال») and the card. Computed in the nightly snapshot run for the universe (bounded) and on demand for a symbol not yet computed today (cached for the day).
- **"Analyse this chart" button** «تحلیل ساپیو»: turns the analysis layers on and opens a short Persian explanation panel (deterministic text from the records; LLM wording only later and only from the records, F199 phase 5). Disclaimer as in F199 §15: analysis, not a buy/sell recommendation.
- Users can hide each layer (zones, lines, channels, patterns, divergences) and can copy a Sapio line into their own drawings to edit it; Sapio's original stays unchanged.

## 7. Data API for the chart

- `GET api/v1/charts/{insCode}/bars?tf=D|W|M&basis=adjusted|raw&before=&limit=` — paged backwards (≤ 1,500 bars per page), weekly/monthly aggregated from daily (Saturday–Wednesday weeks, Shamsi months, as on the card), bar flags included (halts, limit closes shown as markers), ETag + short cache; the current day's bar is appended from the live price during the session.
- Indices: same endpoint (no volume). Symbols outside the universe: raw bars only, with a note.
- Timeframes: daily, weekly, monthly only. **Intraday is not stored**; an intraday chart needs a new data collection (TSETMC intraday or our live poller), storage and cost — proposed as a later feature (OQ-CH-04).
- Bounded and observable: request timeout, per-user rate limit, payload size cap, latency and cache-hit metrics, no full-history load on open (first page = last ~2 years daily).

## 8. Screens (compact, tabs — owner UI rule)

- **Web** `/chart/{symbol}`: chart fills the page; thin top bar (symbol search, timeframe D/W/M, basis, indicators, drawings, layouts, «تحلیل ساپیو», full screen); right side panel with tabs «اندیکاتورها | ترسیم‌ها | تحلیل ساپیو | چارت‌های من» (collapsible).
- **Mobile PWA** `/m/chart/{symbol}`: full-screen chart, bottom bar with 5 icons (timeframe, indicators, draw, Sapio analysis, layouts); each opens a bottom sheet with the same tabs; landscape supported.
- **Telegram / Bale Mini Apps**: same mobile route; disable the messenger's vertical swipe-to-close while drawing (Telegram `disableVerticalSwipes`; Bale equivalent to check in the spike), expand to full height, back button closes sheets first.
- **Entry points**: symbol card chip «نمودار», technical overview card, watchlist rows, chat («نمودار فولاد» → answer card with a small preview + «باز کردن نمودار»), symbol menu.
- **Telegram/Bale bot chat** (no Mini App): «نمودار X» returns a PNG of the chart with Sapio's layers, rendered by the existing headless Chromium (same adapter, no interactivity) plus a button opening the Mini App.
- Mockups (web light/dark, phone, Mini App, Telegram picture) are made for the C1 Gate B package.

## 9. Credits and plans (OQ-CH-05)

Recommendation, for the owner to decide:
- Chart, indicators and own drawings: free for signed-in users (it is a habit-forming surface and costs us little: bars are cached).
- Sapio analysis layers: 1 credit per symbol per day (repeat opens the same day free), consistent with the 1-credit technical overview.
- Saved layouts: Free one indicator template only, no chart saves. Plus 10, Pro 20, Max 50 combined templates and named charts. Paid autosave is free and excluded (C2.2 owner revision 2026-12-18).
- Chart picture in Telegram/Bale: free, like other Telegram pictures (OQ-571 precedent).

## 10. Phases (one Gate A; each phase gets its own Gate B)

| Phase | Content | Switch |
|---|---|---|
| **C1 — Chart + indicators** | Library spike (2 days, outcome to owner), chart adapter, bars API, D/W/M, adjusted/raw, flags as markers, live last bar, TS indicator port with golden parity tests, indicator panel (first set §4), web + mobile + Mini App routes, entry points (card chip, watchlist, symbol menu) | `TechnicalChart__Enabled` |
| **C2 — Drawings + saved charts** | Drawing tools (trend line, ray, horizontal, vertical, parallel channel, Fibonacci retracement, rectangle, text, price range), `ChartLayout` aggregate + API + migration, autosave, named layouts, templates, plan limits, more indicators (owner's list) | `TechnicalChart__LayoutsEnabled` |
| **C3 — Sapio structure analysis** | F199 phase 2 engine: swings, structure, trend state, S/R zones, trend lines, channels, breaks/retests; stored records; analysis API; chart layers + «تحلیل ساپیو» panel; screener conditions on the same records; chart PNG for Telegram/Bale and chat answer «نمودار X» | `TechnicalAnalysis__StructureEnabled` |
| **C4 — Patterns (+ divergences)** | F199 phase 4 (and phase 3 if not in C3): event study, analyst ground-truth sample, precision review per detector, then double top/bottom, flags/pennants, triangles, rectangles; per-detector switches | `TechnicalAnalysis__Patterns__<name>` |
| **Later** | Intraday, shared layouts / ideas, alerts on drawings («وقتی قیمت به این خط رسید خبرم کن» via F093), head-and-shoulders and wedges, LLM narrative | — |

C1 and C2 are independent of the analysis engine and can ship first; C3 is the heaviest phase (new domain algorithms + validation).

## 11. Architecture

- **Frontend**: `src/frontend/src/components/chart/` — `ChartAdapter` interface (load bars, set indicators, add overlay, serialise drawings, events) with one implementation for the chosen library; `indicators/` (TS port of `Ta`) with golden tests; `layout-document.ts` (schema v1, migration functions); Sapio layers as custom overlays. The library is lazy-loaded only on the chart route (not in the main bundle or the telegram-image bundles unless needed — see the PR 235 guard).
- **Backend**: Application `FinancialData/Technical/Chart` (bars query, weekly/monthly aggregation shared with the card), `FinancialData/Technical/Structure` (swings, zones, lines, channels; Domain algorithms under `Domain/Financial/MarketPrices/Technical/Structure`), `Conversations`-side or a new `Charts` module for `ChartLayout` (user-owned aggregate, repository, use cases). Controllers stay humble.
- **Database**: `ChartLayouts` (jsonb document, version, limits), `TechnicalStructureObjects` (type, geometry jsonb, state, dates, versions). Migrations in C2 and C3.
- **Validation** (F199 §12): structure and pattern outputs reviewed against an analyst-labelled set before any switch goes on; values on the chart = card values (parity tests).

## 12. Risks

- "All TradingView indicators" is not realistic on any free library; we deliver a curated, tested set and add on request (OQ-CH-03).
- Touch drawing inside messenger WebViews is the riskiest UX; the C1 spike tests it first.
- S/R, channels and patterns are partly subjective; users will compare with their own drawings. Mitigation: show strength/touches, lifecycle states, «آزمایشی» label until the event study passes, and let users hide layers.
- Repainting kills trust: only confirmed swings, stored with dates; history view "as published".
- Mobile performance with 10 years of daily bars + many indicators: paging, bounded panes/indicators.
- Licence: Lightweight Charts attribution must remain; KLineChart Apache NOTICE must be kept in the bundle's licence file.

## 13. Draft acceptance criteria (finalised per phase at Gate B)

1. فولاد daily chart opens in under 2 s on a mid-range phone (warm cache) with 2 years of bars; scrolling back loads older pages.
2. RSI 14, MACD, Stochastic, Ichimoku and MA values on the chart equal the gauge card for the same date and basis (golden parity test + spot check on 3 symbols).
3. A user draws a trend line and a channel, saves a named layout, signs in on another device and opens it with the drawings on the same dates/prices.
4. Telegram and Bale Mini Apps: drawing a line does not close the Mini App.
5. «تحلیل ساپیو» on فولاد draws S/R zones, trend lines and a channel that an analyst marks as reasonable on the labelled sample (precision target set at C3 Gate B).
6. «نمودار فولاد» in Telegram returns a picture with the Sapio layers and a button that opens the Mini App.

## 14. Open questions (answered at Gate A, 2026-12-17, as recommended)

| ID | Question | Recommendation |
|---|---|---|
| OQ-CH-01 (OQ-607) | Charting library | KLineChart v10 after a 2-day spike against Lightweight Charts; Advanced Charts not pursued |
| OQ-CH-02 (OQ-608) | Where chart indicators are computed | Browser (TS port) with golden parity tests against the C# engine |
| OQ-CH-03 (OQ-609) | Indicator list | Rating + engine indicators in C1; ~30 most-used in C2; more on request |
| OQ-CH-04 (OQ-610) | Intraday charts | Later feature (needs new data collection); D/W/M now |
| OQ-CH-05 (OQ-611) | Credits and layout limits | Chart free; Sapio analysis 1 credit/symbol/day; Free one template only / Plus 10 / Pro 20 / Max 50 with free paid-plan autosave; Telegram picture free |
| OQ-CH-06 (OQ-612) | Divergences in C3 or C4 | C4, with patterns (same validation step) |
| OQ-CH-07 (OQ-613) | Phase order | C1 → C2 → C3 → C4; C3 may start in parallel with C2 |
| OQ-CH-08 (OQ-614) | Sharing layouts / publishing ideas | Later |
| OQ-CH-09 (OQ-615) | Product name in UI | «نمودار ساپیو» (no «تریدینگ‌ویو» wording) |
| OQ-CH-10 (OQ-616) | Who may open the chart | Signed-in users only (bars API authenticated); public SEO chart page later if wanted |

## Sources (read 2026-12-17)

- TradingView free charting libraries page (licence types, Advanced Charts conditions): https://www.tradingview.com/free-charting-libraries/
- Advanced Charts FAQ ("public websites only", own data feed): https://www.tradingview.com/charting-library-docs/latest/getting_started/Frequently-Asked-Questions/
- TradingView policies (eligible territory excludes Iran): https://in.tradingview.com/policies
- Advanced Charts not behind a paywall / attribution (secondary source): https://www.moneyflock.com/contents/articles/lovable-tradingview-charts
- Lightweight Charts v5 announcement (panes, plugins, 35 KB): https://www.tradingview.com/blog/en/tradingview-lightweight-charts-version-5-50837
- npm registry: lightweight-charts 5.4.0 Apache-2.0; klinecharts 10.1.1 Apache-2.0
- KLineChart overlays guide (built-in overlays, custom overlays): https://v9.klinecharts.com/en-US/guide/overlay
