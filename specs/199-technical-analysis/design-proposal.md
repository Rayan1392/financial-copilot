# Feature 199 — Sapio Technical Analysis: Overview, Screener, Assistant (TSE/IFB)

Status: Gate A: Approved by Kamran on 2026-12-11

| | |
|---|---|
| **Status** | **Gate A: Approved by Kamran on 2026-12-11** (revision 3; decision card 15:37 UTC). Gate B is per phase; phase 0 plan in `phase-0-data/`. Revision 3 folds in the owner's 7 notes on revision 2 (§0.1). Revision 1: `design-proposal-rev1.md`. |
| Feature folder | `specs/199-technical-analysis/` (provisional number; renumber at merge if taken) |
| Layers / Area | database, backend, frontend, telegram-gateway (pictures only) · FinancialData, Scanner, AI |
| Priority / Complexity | P1 · XL (delivered in phases, §14) |
| Depends on | 093 (personal market radar, for phase-5 alerts), 169 (adjusted prices, trading states, O/H/L columns), 008/094 (scanner + governed ready filters), 033 (followed symbols / watchlist), 159/191 (gauge cards, Telegram pictures), 187 (fund categories, for "leveraged funds"), 189/196 (free-form routing, Semantic Intent Layer) |
| Base | `develop` at `fbe7363` (v1.94.0), read 2026-12-11 |
| Open questions | OQ-473 … OQ-494 (in `specs/open-questions.md`) |
| Requested by | Kamran, 2026-12-11: TradingView "Technicals" gauges + a customer's list; revision 2 from the owner's expert review (same day) |

## 0. Revision 2 — expert review and what changed

The owner forwarded a senior TSE technical analyst's review. Each point was checked against the repository and data.

| # | Review point | Verdict | Where |
|---|---|---|---|
| 1 | Three axes: Technical Overview, Technical Screener, Technical Assistant; screener matters most commercially | **Accepted.** Structure of the whole proposal; screener moved earlier. | §2, §14 |
| 2 | TradingView rating unchanged; add ATR, MFI, OBV, Bollinger, RVOL, Supertrend outside the rating; «مثبت قوی…منفی قوی» labels | **Accepted.** Rating stays byte-for-byte TV rules; the six are "engine indicators". Volume-based ones carry the volume-adjustment caveat (§4.5). | §5 |
| 3 | Not only closing price; pluggable price basis; use real H/L and last price for breaks/levels/patterns; no clamping; limit price ≠ proof of queue | **Accepted, all.** `PriceBasis` is part of every computation key; clamping removed (inconsistent bars are flagged, never edited). Queue: we **cannot prove** a queue on past days because no order-book history exists; the honest label is «بسته‌شدن در سقف/کف دامنه», and we start storing an end-of-day level-1 book so «صف» becomes provable going forward. | §4.1–§4.3 |
| 4 | 2 years is too short (weekly MA200 ≈ 4 years); 5+ years; monthly in roadmap; no fake-complete gauge | **Accepted with a data caveat.** Target 5 years; whether TSETMC `TradeOneDay` serves that far back, with O/H/L, is unverified and is the first probe of phase 0. `AdjustedPriceService.MaxTradingDays` (750) must rise. Gauge needle only above a vote-coverage threshold. | §4.4, §5.3, §14 |
| 5 | Trend and market structure (HH/HL, MSS, S/R breaks, channels, pullbacks, consolidation), high priority; "in a trend" ≠ "new trend started" | **Accepted.** New phase 2, ahead of divergences. Trend = structure + MA + ADX; state vs. event separated. | §7 |
| 6 | Historical support/resistance as zones, separate from pivots | **Accepted.** Own capability with zone width, strength score, and distance screeners. | §8 |
| 7 | All four divergence types; multi-indicator confluence; MACD line vs histogram distinct; chart with the pivots | **Accepted.** Hidden types implemented but off in default screeners until the event study (OQ-484). | §9 |
| 8 | More patterns (triangles, H&S, channels, ranges); four states incl. «نزدیک به شکست»; conditional target later | **Accepted** as long-term scope; ordered by definability. Conditional target as a later, owner-gated option. | §10 |
| 9 | MA crossovers in the first public release; two-MA crosses, golden/death, % distance; parametric periods; occurred vs confirmed | **Accepted.** Standard periods precomputed; custom periods computed on demand within bounds. | §6 |
| 10 | Combined screener with existing Scanner (fundamental, sales, valuation, funds, watchlist); not an island | **Accepted, strongly.** Technical data enters the existing scanner as metric codes **and** a new typed signal condition. This is a real extension of `ScannerCondition` (today numeric threshold only). | §11 |
| 11 | Deterministic backend; LLM only parses/explains; three-way validation; no repainting/look-ahead/survivorship bias; thresholds are hypotheses; executability in back-tests | **Accepted.** Thresholds become versioned config with "hypothesis" status until calibrated; event study models next-day entry, queues, halts, costs; delisted symbols included. | §12 |
| 12 | «رادار تکنیکال بازار» | **Accepted.** A minimal radar (counts per signal type, drill-down) is almost free once the daily snapshot exists, so it ships with the first screener; alerts and watchlist monitoring later. | §11.4, §14 |
| 13 | Phasing 0→5 | **Accepted with one change:** MA crossovers + threshold screeners + minimal radar in phase 1 (with the gauges), as the review itself asks in point 9. | §14 |

### 0.1 Revision 3 — owner's notes on revision 2 (2026-12-11, 15:07 UTC)

| # | Note | Verdict | Where |
|---|---|---|---|
| 1 | A flag is not invalidity; judge each indicator by the data it needs, not a global flag share | **Accepted.** The 10% rule is replaced by a per-indicator data-requirement matrix; `limit-close` is a fact, never a defect. | §4.3 |
| 2 | 5-year history and adjusted-data quality are the main risk; EMA warm-up of 3×period means ~600 weeks for weekly EMA200; measure coverage before fixing v1 scope | **Accepted.** Warm-up rule revised (3×period was wrong for long periods); phase 0 ends with a coverage report and a **scope checkpoint** before phase 1 is planned. | §4.4, §14 |
| 3 | Fundamental + technical combinations and simple multi-timeframe filters from the first scanner release, not phase 5 | **Accepted.** Both are in phase 1 (they were in §11 already; §14 wrongly listed "combined answers" in phase 5 — fixed). | §11, §14 |
| 4 | Pattern validation: recall as well as precision | **Accepted.** Analyst-labelled ground truth set marked independently of the detector; detector enabled only above agreed precision **and** recall. | §12 |
| 5 | Reproduce results after new adjustment data / historical corrections, keeping data and algorithm versions, without corrupting signal history | **Accepted.** `DataVersion` next to `AlgorithmVersion`; recomputation writes a new generation and never edits what was published. | §13.1 |
| 6 | Gold funds and market indices | **Accepted with limits.** Gold/commodity ETFs in the phase-1 universe. Indices: overview and index-only screens; stored index history has no open and no volume, so volume indicators and VWMA are "not applicable" (coverage rule handles the rating). | §4.7 |
| 7 | Business priority: screener, discovery and radar over more indicators and rare patterns | **Accepted.** Stated as a planning rule; wedge and head-and-shoulders moved after radar/alerts. | §2, §10, §14 |

Additions of my own (not in the review): end-of-day order-book capture for queue evidence (§4.2); historical band reconstruction limits (§4.2); TradeOneDay depth probe and survivorship-safe instrument catalog (§4.4); adjusted-series precomputation instead of on-the-fly for 5 years × 800 symbols (§13); a data-quality score per symbol-day that every signal carries (§4.6); regulatory exposure of publishing signals at scale (§15).

## 1. What TradingView computes (read 2026-12-11)

Source: [TradingView Technical Ratings](https://www.tradingview.com/support/solutions/43000614331/).

- **MA group (15 votes):** SMA/EMA 10, 20, 30, 50, 100, 200; Hull 9; VWMA 20; Ichimoku (9, 26, 52). MA vote: Buy if MA <
  price, Sell if MA > price. Ichimoku Buy: Span A > Span B, Base > Span A, Conversion > Base, price > Conversion; Sell
  mirror.
- **Oscillators (11 votes):** RSI 14, Stochastic 14,3,3, CCI 20, ADX 14, Awesome Oscillator, Momentum 10, MACD
  12,26,9, Stochastic RSI 3,3,14,14, Williams %R 14, Bull Bear Power 13, Ultimate Oscillator 7,14,28, each with the rule
  table on that page.
- **Score:** votes −1/0/+1; group = mean; Summary = mean of groups. Strong Sell < −0.5 ≤ Sell < −0.1 ≤ Neutral ≤ 0.1 <
  Buy ≤ 0.5 < Strong Buy.
- **Pivots** (Classic, Fibonacci, Camarilla, Woodie, DM) are a separate table, not in the rating.

Reading: the MA gauge is essentially a trend-state meter (15 correlated votes); the oscillator gauge is mostly neutral
by construction. Summary is a deterministic, explainable snapshot, not a forecast.

## 2. Product shape: three axes on one engine

| Axis | User question | Output |
|---|---|---|
| **Technical Overview** | «وضعیت تکنیکال فولاد»، «حمایت‌های فولاد کجاست؟» | Per-symbol card: gauges, indicators, trend/structure, S/R zones, recent signals, chart with geometry |
| **Technical Screener** | «سهم‌هایی که خط روند نزولی را شکسته‌اند»، «کمتر از ۵٪ تا مقاومت» | Ranked lists over the eligible universe, combinable with fundamental, valuation, sales, fund and watchlist conditions; the market radar |
| **Technical Assistant** | «سهم‌های P/E زیر ۶ که روند نزولی را شکسته‌اند و حجمشان بالا رفته» | Chat: LLM resolves intent and parameters only (F196 Semantic Intent Layer), backend executes the scanner, LLM may explain only numbers present in the payload |

All three read one deterministic engine and one daily snapshot, so the same question gives the same numbers in every
surface.

**Planning rule (owner note 7):** when capacity is short, screener breadth, combined conditions and the radar come
before more indicators or rarely used patterns.

## 3. Current state in the repository

| Need | Today | Gap |
|---|---|---|
| Daily bars | `DailyInstrumentTrades`: `ClosingPrice`, `LastTradedPrice`, `PriceYesterday`, `PriceFirst/Min/Max` (F169), volume, value, from TSETMC `TradeOneDay`/`TradeLastDay` | Direct feed only since **2026-08-04** (≈ 85 trading days); older rows only from the StockMarketDB bridge, coverage unverified; O/H/L null before F169. |
| Adjustment | `IAdjustedPriceService` (F169): TSETMC `AdjPrice` factors, backward as-of, no look-ahead; `MaxTradingDays = 750` | Close only; 750 < 5 years (~1,200 days); recomputed per request. |
| Band and status | `InstrumentTradingStates` (upper/lower limit, status) since F169 | No band history before F169. |
| Order book | Latest `BestLimitsAllIns` used for options only; no history (OQ-170) | No evidence of a queue on any past day. |
| Base volume | Not stored | Needed for the close-reliability flag where the rule applies. |
| Shares count | `TradingInstruments.TotalShares` (+ observed-at) since F177 | Needed to classify adjustment events for volume. |
| Scanner | 007/008 parser/executor (`ScannerCondition` = metric + operator + numeric threshold), 094 governed ready filters; catalog says "RSI / MACD / Ichimoku: no governed canonical technical metric" | No technical metrics; no event/signal condition kind; no timeframe. |
| Watchlist | Followed symbols (Feature 033, `WatchlistSymbols`) | Usable as a screener scope. |
| Fund types | F187 classification (switch off) | "Leveraged funds" scope depends on F187 being on. |
| Routing | «تحلیل تکنیکال X» → TahlilApp analysis technical topic (BUG-020) or fixed refusal (OQ-091) | Must change (OQ-479). |
| LLM intent layer | F196 Semantic Intent Layer, `SEMANTIC_INTENT_MODE=Off` in prod | Technical Assistant depends on it or on fixed phrasings. |

## 4. Tehran market data model

### 4.1 Price basis (review point 3)

`PriceBasis` is an explicit parameter of every indicator, signal and snapshot key:

| Basis | Meaning | Default use |
|---|---|---|
| `AdjustedClosing` | «قیمت پایانی» (volume-weighted; official reference; band base) | Rating, oscillators, MAs, divergences |
| `AdjustedLast` | Last trade of the session | Breaks/confirmations shown side by side with closing; user-selectable in screeners |
| `High` / `Low` (adjusted, real trades) | Extremes | Swings, S/R zones, trend lines, patterns, "touched" events |

A breakout therefore has two facts: **touched** (High crossed the level) and **confirmed** (close basis beyond the level
by the confirmation rule). Users choose closing or last as confirmation basis (default closing; OQ-473). Last price
gets the same adjustment factor as closing.

### 4.2 Price band, queues and limit closes (review point 3, my addition)

- A close at the band limit **is not** proof of a queue. Labels:
  - «بسته‌شدن در سقف/کف دامنه» — close = limit (fact from price + band).
  - «صف خرید/فروش» — only when the end-of-day order book shows unmatched volume at the limit on one side.
- **No order-book history exists**, so «صف» is impossible for past days. Proposal: phase 0 adds an end-of-day level-1
  book capture for shares and ETFs (one `BestLimitsAllIns` read after the close, best bid/ask price and volume),
  ~1,000 rows/day. Queue evidence then accumulates from that day on (OQ-485).
- **Band history before F169 is unknown** and band rules changed over the years (±2…±5%, base-market and reopening
  rules). For old days the limit is inferred as "close equals max/min trade and |change| equals the band in force"
  only when the band in force is known from config; otherwise the bar gets `limit-unknown` and is not labelled.
- Effects on indicators are stated, not corrected: during limit runs oscillators lag the real pressure.
- Flags: a pole of a flag is measured in % and in number of limit closes.

### 4.3 Bar consistency — flag, never edit; validity per data requirement (review point 3, owner note 1)

Revision 1 proposed clamping the close into [Low, High]; withdrawn. Data is never edited. Each bar carries flags of two
kinds:

- **Fact flags** (describe the market, never reduce validity): `limit-close`, `queue-evidence`, `post-halt`,
  `below-base-volume` (affects only how close was formed, see below), `zero-trade-day`.
- **Defect flags** (missing or suspect data): `missing-ohlc`, `missing-last`, ~~`close-outside-range`~~ (a fact flag `close-outside-day-range` since 2026-12-14: TSE's closing-price rule on low volume),
  `volume-unadjusted`, `provisional-adjustment`, `limit-unknown`.

Each indicator, signal and detector declares the **fields it needs** and therefore the **defects that invalidate it**:

| Consumer | Needs | Invalidated by defects in its window |
|---|---|---|
| SMA, EMA, Hull, MACD, Momentum, RSI, Stoch RSI, price×MA crosses | close (basis) | `provisional-adjustment` crossing the window; missing close |
| Stochastic, CCI, Williams %R, ADX, AO, BBP, UO, ATR, Supertrend, Ichimoku, pivots | high, low, close | `missing-ohlc` (above the indicator's own tolerance), `provisional-adjustment` |
| VWMA, MFI, OBV, RVOL, volume confirmations | volume (+ H/L/C for MFI) | `volume-unadjusted`, plus the H/L defects for MFI |
| Swings, lines, zones, patterns | high, low, close | `missing-ohlc` near a swing, `provisional-adjustment`, series split at long halts |
| Breakout confirmed on last price | last | `missing-last` on the confirmation day |

Tolerance per consumer (hypothesis, config): the number of defective bars it may skip (e.g. RSI over 14 bars: 0 defects
for "ok", ≤ 1 for "degraded"; a 200-bar MA: ≤ 2% defects). `below-base-volume` days are valid for every indicator; they
are only reported, and S/R/pattern detectors may weight such closes lower (hypothesis to test). Result per value: ok /
degraded / unreliable with the reasons.

### 4.4 History depth, catalog and survivorship (review points 4, 11)

- **Target 5 years** (≈ 1,200 trading days) daily bars for shares and ETFs, more if available.
- **Unverified:** whether `TradeOneDay(date, flow)` serves 5-year-old dates with O/H/L for all flows. Phase 0 starts
  with a probe (a few dates per year, each flow) and a coverage report; the backfill depth is decided from it
  (OQ-476). Fallbacks if it does not: StockMarketDB bridge rows, or a per-instrument history endpoint (to be found).
- Backfill: resumable cursor per (flow, date), one call at a time, existing client timeouts/retries, dry-run first.
- **Survivorship:** instruments that were delisted or merged stay in the catalog (`IsActive=false`) and in the backfill,
  and the event study includes them. Symbol renames and market transfers: identity by `InsCode`; whether a market
  transfer changes `InsCode` is to be verified in phase 0 and, if so, linked.
- **Warm-up (revised, owner note 2):** revision 2's "3 × period" rule would need ~600 weeks (≈ 11.5 years) for weekly
  EMA200, which no source will give. Revised rule, per indicator, as TradingView does: an SMA/EMA has a value once it
  has `period` bars (EMA seeded with the SMA of the first `period` bars); EMA-type values are marked **converging**
  until `2 × period` bars, which is shown on the card and excluded from default screeners for that indicator only.
  Consequence to accept: weekly SMA/EMA200 need ≥ 200 weeks (≈ 4 years) just to exist; with less history those two
  votes are missing and the coverage rule (§5.3) decides whether the weekly gauge has a needle.
- **Scope checkpoint (owner note 2):** phase 0 ends with a coverage report per universe class (shares, ETFs, gold
  funds, indices): share of symbols with ≥ 1, 2, 4, 5 years of usable daily bars, O/H/L completeness, adjustment-event
  verification rate, and how many of the 26 votes are computable daily and weekly. Phase 1 scope (weekly timeframe,
  which votes, monthly) is fixed only after the owner reviews it (OQ-493).

### 4.5 Corporate actions and volume

Prices: the F169 backward adjustment is the single rule, extended to O/H/L/C/Last. Volume: divided by the factor only
when the event changed the share count (`TotalShares` change around the ex-date); otherwise unadjusted and flagged for 20
days. `AdjPrice` does not say the event type, and `TotalShares` history starts with F177, so **older volume is
unadjusted** for capital increases: OBV, MFI, VWMA, RVOL are flagged near old capital-increase dates. Rights are separate
instruments, out of scope.

### 4.6 Data-quality score

Every snapshot row and signal carries `quality` (ok / degraded / unreliable) and its flags, so screeners can exclude
degraded rows by default and the card can say why.

### 4.7 Gold funds and market indices (owner note 6)

- **Gold and other commodity ETFs** are exchange-traded with daily bars like shares (price band, volume): in the phase-1
  universe. NAV vs price is out of scope; the technical analysis is on the traded price.
- **Indices** (total index, equal-weight, IFB index, industry indices): `DailyIndexSnapshots` stores value, high, low
  and change, **no open and no volume**, and the history depth before the direct feed is unverified (in the phase-0
  probe). So: price-based indicators, trend, S/R and patterns run; VWMA, MFI, OBV, RVOL and volume confirmations are
  "not applicable" (not "missing"); the rating's coverage counts only applicable votes and the card says so. No band,
  queue or adjustment logic applies. Indices are a separate scope in screeners (never mixed into share lists) and get
  their own radar line («شاخص کل در روند …»). Phase 1 if the probe shows enough history, otherwise phase 2.

### 4.8 Calendar, halts, eligibility

- Trading week Saturday–Wednesday; indicators run on stored trading days. Weekly = Jalali Sat–Wed week; monthly =
  Jalali month.
- A halt longer than N trading days (hypothesis 20) splits the series for swings, lines, patterns and S/R; MAs continue
  with a `post-halt` flag.
- Eligibility (hypotheses, config): traded ≥ 45 of last 60 days; median daily value ≥ floor; not suspended now. Ineligible
  symbols get a card without needle and with the reason, never silent omission.
- Base volume: store it daily from TSETMC where it is published; only apply the flag on days the rule was in force for
  that instrument (rule periods as config, owner-supplied; OQ-486).

## 5. Indicators and gauges (Technical Overview)

### 5.1 Rating — TradingView rules unchanged

26 votes, same parameters and thresholds, so results are comparable with TradingView. Labels «مثبت قوی · مثبت · خنثی ·
منفی · منفی قوی» (accepted by the review). Votes shown as «مثبت/منفی/خنثی».

### 5.2 Engine indicators outside the rating

ATR 14, MFI 14, OBV, Bollinger Bands 20/2 (incl. bandwidth for squeeze), RVOL (volume ÷ 20-day median of same basis),
Supertrend 10/3. Used by trend, breakout confirmation, divergences, consolidation and screeners. Never in the rating.

### 5.3 No fake-complete gauge (review point 4)

Per group, the card shows "n از m رای" (m = votes applicable to the instrument; for indices the volume-based VWMA vote is not applicable). The needle is drawn only if each group has ≥ 80% of its votes (hypothesis;
OQ-487); otherwise the gauge is greyed with «پوشش ناکافی اندیکاتورها». Missing votes are never counted as neutral.

### 5.4 Pivots

Classic, Fibonacci, Camarilla, Woodie, DM on weekly and monthly periods; daily pivots shown greyed when outside
tomorrow's band. Pivots are labelled «سطوح محاسباتی» to keep them apart from historical S/R zones (§8).

### 5.5 Timeframes

Daily and weekly in v1; monthly on the roadmap once ≥ 5 years are verified (OQ-475).

## 6. Moving-average crossovers (review point 9) — first public release

- Price × MA (SMA/EMA), MA × MA, Golden/Death cross (50×200), % distance of price from each MA.
- **Occurred** (first close beyond) vs **confirmed** (hypothesis: 2 consecutive closes beyond, or close beyond by ≥ 1%,
  or ≥ 0.25 ATR — rule chosen per OQ-488). Both are stored; screeners filter by either.
- Parametric periods: standard periods (5, 10, 20, 30, 50, 100, 200) precomputed in the snapshot; any other period
  2–250 computed on demand from stored adjusted bars for the eligible universe, cached per (date, basis, period). Bounds
  keep cost fixed (~800 symbols × ≤ 1,200 bars).

## 7. Trend and market structure (review point 5) — phase 2

- **Swings:** fractal pivots with K bars each side (hypothesis K=3 daily, 2 weekly), ignoring swings < 1.5 × ATR from the
  previous opposite swing. A swing exists only after its K right bars (no repainting).
- **Structure:** sequence of confirmed swings labelled HH/HL/LH/LL.
- **Trend state** (uptrend / downtrend / range) = combination, not a single slope: structure (last two swings HH+HL /
  LH+LL), price vs MA50/MA200 and MA200 slope, ADX ≥ 20 for "trending" vs range. Disagreement → «خنثی/نامشخص».
- **Events** (dated, stored once): market structure shift (close beyond the last HL in an uptrend / last LH in a
  downtrend), **new uptrend started** (MSS followed by the first confirmed HL) — distinct from "is in an uptrend"; trend
  line break (up and down lines through ≥ 2–3 confirmed swings); channel exit (parallel lines fitted to swings); S/R zone
  break (§8); pullback/retest (price returns within the zone/line after a break and closes back on the break side);
  consolidation (Bollinger bandwidth and range width in the lowest percentile of the symbol's own year) and its exit.
- Each event: touched/confirmed, basis, RVOL at the event, quality, and the geometry for the chart.

## 8. Historical support/resistance zones (review point 6) — phase 2

- Zones from clusters of confirmed swing highs/lows (and prior breakout levels) within a width of 0.5 × ATR (hypothesis).
- Zone = [low, high], touches, first/last touch, rejections, volume at touches, age; **strength score** from those.
  "Valid" zone = score ≥ threshold (OQ-489 for the definition shown to users).
- Role flip: a broken resistance becomes support.
- Answers/screeners: nearest support/resistance and % distance; «نزدیک حمایت معتبر» (within x% or y ATR);
  «کمتر از ۵٪ تا مقاومت»; «مقاومت مهم شکسته شد» (confirmed in the last N days).

## 9. Divergences (review point 7) — phase 3

- Types: regular bullish/bearish, hidden bullish/bearish. Indicators: RSI 14, **MACD line** and **MACD histogram** as two
  distinct sources, MFI 14 (volume caveat §4.5).
- Built on the confirmed swings of §7 (same pivots for price and indicator, aligned within ±1 bar). Distance between
  pivots 5–60 bars (hypothesis). Invalid once price closes beyond the second pivot.
- Confluence: one divergence record per indicator; a "multi-indicator" flag when ≥ 2 sources share the same price
  pivots. Combinable with any other condition in the screener (§11).
- Chart: price and indicator panes with both pivots and connecting lines.
- Hidden divergences computed and visible on the card; in screeners after the event study approves them (OQ-484).

## 10. Classic patterns (review point 8) — phase 4

Lifecycle: «در حال شکل‌گیری» → «نزدیک به شکست» (close within x% or 0.5 ATR of the trigger line; hypothesis) →
«تأییدشده» (confirmed close beyond trigger) → «باطل‌شده» (invalidation level crossed) — plus «منقضی» when it neither
breaks nor fails within a time limit. Every state change is a stored, dated event; nothing is rewritten.

Order by definability and expected value (owner note 7: rare/subjective ones after radar and alerts):

Phase 4: 1. double top/bottom (incl. neckline); 2. bull/bear flag and pennant (pole in % and limit closes);
3. ascending/descending/symmetric triangle; 4. rectangle/consolidation range and channels (shared with §7).

Phase 6 (after phase 5): 5. head and shoulders / inverse; 6. rising/falling wedge (most subjective; «آزمایشی»).

Each detector exposes its geometry, trigger level, invalidation level and distance to trigger. A **conditional classic
target** («هدف کلاسیک الگو، در صورت تأیید؛ تضمینی نیست») is a later option per detector, owner-gated (OQ-480).
No detector is enabled for users before its event study (§12).

## 11. Combined screener and market radar (review points 10, 12)

### 11.1 Integration with the existing scanner (not an island)

- **Numeric technical metrics** become canonical metric codes in the same registry the scanner uses (e.g.
  `TA_RATING_SUMMARY`, `TA_RSI_14`, `TA_DIST_MA_PCT(period)`, `TA_DIST_SUPPORT_PCT`, `TA_DIST_RESISTANCE_PCT`, `TA_RVOL`,
  `TA_TREND_STRENGTH`), each with timeframe and basis, read from the snapshot. They combine with P/E, P/S, sales growth
  etc. through the existing AND semantics and explain-why.
- **Signal conditions** are a new typed condition kind next to `ScannerCondition`: `{signalType, direction, state,
  timeframe, basis, withinTradingDays, minQuality, params}` (e.g. divergence RSI bullish regular confirmed within 5
  days). This is a contract change in 008 (plan, parser output schema, executor, explain-why) and is the main
  architecture cost of axis 2.
- **Scopes:** market/industry (existing), fund type (F187 categories, e.g. leveraged funds; requires F187 switches on),
  **my watchlist** (followed symbols), and multi-timeframe (same condition on daily and weekly).
- The LLM maps text to metric codes / signal types / parameters only; the backend validates and executes (094 rule).

Examples the design must answer: P/E < 6 + downtrend line broken; sales growth > 30% + RSI bullish divergence; P/S < 1 +
near valid support; double bottom + RVOL > 1.5; leveraged funds by trend strength; daily and weekly summary positive;
my watchlist symbols with a negative signal in the last 5 days.

### 11.2 Ranking

Deterministic, declared tie-breakers (094); default by signal recency, then quality, then traded value.

### 11.3 Ready filters

Governed catalog entries for the common ones (crossovers, rating, RSI/MACD levels, divergences, breaks, near S/R,
patterns by state), so the Telegram menus and «چه بپرسم؟» can list them.

### 11.4 Market radar «رادار تکنیکال بازار»

A daily page/card: counts per signal family (breaks, divergences, confirmed patterns, bullish crosses, near resistance,
support breaks …), each count opening its list. It is an aggregation of the snapshot, so a minimal version ships with the
first screener; alerts and watchlist monitoring use the same signal store later (phase 5). Anomaly guard: a family
firing on an unusual share of the market is shown with a market-wide note and alerted to admins.

Naming (found while planning phase 0): Feature 093 already ships a **personal market radar** («رادار» over followed
symbols, `RadarEvaluationWorker`, insight events and notifications). To keep one term per concept, this feature's page
is the **technical market radar** («رادار تکنیکال بازار», code `TechnicalMarketRadar`), market-wide and read-only. Phase-5
technical alerts and watchlist monitoring are delivered **through** the 093 radar (technical signals become insight
events for followed symbols), not as a second alert system.

## 12. Validation and trust (review point 11)

1. **Math:** golden tests per indicator against a reference library computed offline, plus a few TradingView
   screenshots of the same TSE symbol/date from the owner; tolerance 1e-6 relative on the same input.
2. **Geometry — precision and recall (owner note 4):**
   - *Precision:* a sample of the detector's outputs (e.g. 100 across states) judged valid/invalid by the owner's analyst.
   - *Recall:* a separate **ground-truth set**: the analyst marks every instance of the pattern on a fixed sample of
     charts (e.g. 60 symbol-years, chosen before the detector runs, incl. delisted symbols), without seeing detector
     output. Recall = share of those found by the detector (matching on dates and levels within a tolerance).
   - Both reported per state («نزدیک به شکست», «تأییدشده»); a detector is enabled only above agreed values of both
     (OQ-490), so tightening rules to gain precision is visible as lost recall. The same sets are re-run on every
     algorithm version (regression).
3. **Behaviour (event study):** forward 5/10/20-day returns after each signal vs. a same-day eligible-universe baseline,
   on the deep history, with: entry at next day's open (or not filled when the next day opens in a queue in the signal's
   direction, or the symbol is halted), configured trading costs, delisted symbols included, signals computed strictly
   as-of (no look-ahead, adjustment as-of the signal day), and walk-forward split so thresholds are not tuned on the test
   period. Results are internal go/no-go per detector, not a user-facing win rate (OQ-482).
4. All numeric thresholds in this document are **hypotheses** in versioned config, recorded with `AlgorithmVersion`, and
   recalibrated through 2–3.
5. LLM: never computes; explanation text (later, behind a switch) is validated so it contains no number absent from the
   payload (as OQ-198).

## 13. Architecture

```
Domain (pure)                          Application                         Infrastructure / Worker
Financial/Technical/                   FinancialData/Technical/            TSETMC backfill + EOD book capture
  OhlcvBar/Series + BarQuality           ITechnicalBarSource (port)          AdjustedBars store (precomputed)
  PriceBasis, Timeframe                  TechnicalSnapshotUseCase            TechnicalSnapshotJob (EOD)
  Indicators (26 TV + 6 engine)          TechnicalOverviewQuery              TechnicalDailySnapshots + TechnicalSignals
  Rating (TV rules, coverage rule)       Scanner: technical metric source    Picture renderer (F191 path)
  Pivots, Swings, Structure, Trend       + SignalCondition executor
  SrZones, TrendLines, Channels
  Divergence, Patterns (+ lifecycle)
```

- **Adjusted bars precomputed:** 5 years × ~1,500 instruments on the fly per request is wasteful; a stored
  `AdjustedDailyBars` table (rebuilt for an instrument when a new adjustment event arrives) serves the engine; the F169
  service keeps its contract and reads the same rule.
- **Snapshot:** one row per (instrument, date, timeframe, basis, algorithm version, data version): votes, values, rating, coverage,
  pivots, trend state, nearest zones, quality. **Signals:** append-only events with state transitions and geometry JSON.
  Retention: full history (needed for the radar, event study and "last N days" screeners).
- **Job:** after the EOD trade sync succeeds; idempotent per (date, version); bounded parallelism; per-symbol failure
  isolated; run summary and per-family counts in an admin tab; re-run for affected symbols after a late adjustment event
  (new rows, old ones kept with their version).
- **Chat path** reads rows only; custom-period MAs are the only on-demand computation and are bounded.

### 13.1 Versioning and reproducibility (owner note 5)

- **`DataVersion`** of an instrument = fingerprint of its adjustment-event set plus a revision counter of its stored
  bars. A new or corrected `AdjPrice` event, a re-imported day, or a corrected bar increments it.
- **`AlgorithmVersion`** = engine + parameter-set version (all thresholds are config, so a threshold change is a new
  version).
- **Generations:** a recomputation for (instrument, date range) under a new data or algorithm version writes a **new
  generation** of snapshot rows and signals. Earlier generations are never updated or deleted; each row records
  `computedAt`, `DataVersion`, `AlgorithmVersion`, `supersededBy`.
- **Two views:** "current" (latest generation, used by screeners and cards) and "as published" (what users saw on day D,
  used by the event study, audits and «چرا دیروز این سهم در لیست بود؟»). The event study uses only as-published signals
  to avoid look-ahead through later corrections.
- **Reproduce:** any stored result can be recomputed from (bars at `DataVersion`, `AlgorithmVersion`) and must match;
  bar revisions are kept (old values retained with their revision) for that purpose.
- When a new generation removes or changes a signal that was published in the last N days, the radar/admin shows a
  "revised after data correction" note instead of silently dropping it.

## 14. Phases (one Gate A; each phase gets its own Gate B task list)

| Phase | Content | Switch |
|---|---|---|
| **0 — Data** | TradeOneDay and index depth probe → backfill (target 5 y), adjusted OHLCV+Last precomputed, bar flags + per-indicator requirement matrix, data/bar versioning, EOD level-1 book capture, base volume store, InsCode continuity check, eligibility, admin coverage tab; **ends with the coverage report and the owner's scope checkpoint** (OQ-493) | none |
| **1 — Overview + first screener** | 26-vote rating with coverage rule, 6 engine indicators, pivots, card (web/Telegram), MA crossovers (occurred/confirmed, parametric), indicator threshold filters, scanner metric codes + signal condition kind, **combined fundamental/valuation/sales + technical conditions, watchlist scope, simple multi-timeframe (same condition daily and weekly)**, universe incl. gold ETFs (+ indices if history allows), minimal market radar, disclaimer + guide page, routing change | `TechnicalAnalysis__OverviewEnabled`, `__ScreenerEnabled` |
| **2 — Trend, structure, S/R** | Swings, HH/HL, trend state vs new-trend event, MSS, trend lines, channels, zones, breaks, pullbacks, consolidation | `__StructureEnabled` |
| **3 — Divergences** | Four types × RSI, MACD line, MACD histogram, MFI; confluence | `__DivergenceEnabled` |
| **4 — Patterns** | Event study + precision/recall review per detector, then double top/bottom, flag/pennant, triangles, ranges/channels | `__Patterns__<name>` |
| **5 — Radar+, alerts, watchlist monitoring, advanced multi-timeframe (e.g. weekly trend + daily trigger sequences), LLM explanation text** | On the same signal store | later |
| **6 — Rare/subjective patterns** | Head and shoulders, wedges | later |

## 15. Wording, disclaimer, regulation

- Fixed line on every card, picture, list and radar: «این خروجی جمع‌بندی خودکار داده‌ها و اندیکاتورهای تکنیکال است و
  توصیهٔ خرید، فروش یا نگهداری نیست و شرایط شخصی شما را در نظر نمی‌گیرد.» plus method info and a public guide page.
- Screeners and the radar publish "signals" at market scale, which is closer to the activity regulators watch than a
  single-symbol card. Owner to confirm whether a legal check is needed before phase 1 goes public (OQ-491).
- No targets in v1; patterns state their lifecycle state, never "expected rise".

## 16. Credits and plans (OQ-478)

Proposal: overview card 1 credit; screener run 2 credits; combined (technical + fundamental) 3 credits; radar free view of
counts, lists by plan; phases 3–4 screeners Plus and above. Owner decides.

## 17. Risks

| Risk | Mitigation |
|---|---|
| Deep history not available from TSETMC | Probe first; decide depth from coverage; indicators needing more show «داده کافی نیست». |
| Queue claims without evidence | Limit-close label vs evidence-based queue (§4.2). |
| Pattern false positives | Lifecycle states, geometry review, event study, per-detector switches. |
| Scanner contract change breaks existing scans | Signal condition is additive; existing plans unchanged; regression suite of 008/094. |
| Users read signals as advice; regulatory exposure | Neutral labels, disclaimer, no targets, OQ-491. |
| Volume indicators wrong around old capital increases | Volume flags (§4.5). |
| Load | EOD batch; bounded on-demand periods; paginated lists. |

## 18. Draft acceptance criteria (finalised after Gate A)

1. Indicator values match golden references (1e-6 relative); the 26 votes and three ratings follow the TV rule table.
2. No stored bar value is altered; each indicator's validity follows its data-requirement row (§4.3); a `limit-close`
   alone never makes a value unreliable.
3. A gauge needle appears only when each group meets the coverage rule; the card shows counted votes.
4. «صف» appears only with end-of-day book evidence; otherwise «بسته‌شدن در سقف/کف دامنه».
5. Every signal has basis, touched/confirmed, quality, geometry, algorithm version; a stored signal never changes.
6. No signal uses data or adjustment events after its as-of date.
7. A combined scan (e.g. P/E < 6 + downtrend break within 5 days) returns identical ordered results twice on the same
   snapshot, with explain-why per condition.
8. Ineligible and degraded rows never enter default screener results; the reason is visible on the card.
9. Disclaimer on every output surface.
10. After a new adjustment event, recomputation creates a new generation; the "as published" view of earlier days is
    unchanged and reproducible from its data and algorithm versions.
11. For indices, volume-based votes are "not applicable" and excluded from the coverage denominator.

## 19. Open questions (owner decides)

| # | Question | Agent's proposal |
|---|---|---|
| OQ-473 | Default confirmation basis for breaks/crosses: closing or last? | Closing by default; last selectable; both shown on the card. |
| OQ-474 | Labels and disclaimer | **Answered in the review:** «مثبت قوی…منفی قوی»; disclaimer text §15 to confirm. |
| OQ-475 | Timeframes | Daily + weekly in v1; monthly after deep history is verified. |
| OQ-476 | History depth | Target 5 years; final depth from the phase-0 probe report. |
| OQ-477 | Universe and eligibility thresholds | Shares (TSE, IFB, base market) + equity, leveraged and gold/commodity ETFs + market indices (separate scope); no options, rights, bonds, fixed-income funds; thresholds as config hypotheses. |
| OQ-478 | Credits and plans | §16. |
| OQ-479 | «تحلیل تکنیکال X» route (today TahlilApp analysis / refusal) | Sapio overview first; follow-up button to TahlilApp's technical analysis when it exists. |
| OQ-480 | Conditional pattern targets | Not before phase 4b; per detector, owner-gated, with the "not guaranteed" wording. |
| OQ-481 | Live intraday update | No; EOD snapshot + a live-price line. |
| OQ-482 | Event-study gate | Owner approves per detector from an internal report; nothing shown to users. |
| OQ-483 | Phase order | §14 (review order, with MA crossovers and minimal radar in phase 1). |
| OQ-484 | Hidden divergences in default screeners | Computed and on the card from phase 3; in screeners after the event study. |
| OQ-485 | Start EOD level-1 order-book capture now (phase 0)? | Yes; small table; only way to claim «صف». |
| OQ-486 | Base-volume rule periods | Owner/analyst supplies the periods and instrument classes where it applied; config. |
| OQ-487 | Gauge coverage threshold | ≥ 80% of each group's votes. |
| OQ-488 | "Confirmed" crossover rule | Hypothesis: 2 closes beyond or ≥ 1%; calibrated in the event study; both states stored anyway. |
| OQ-489 | "Valid" S/R zone definition shown to users | Strength score ≥ threshold (touches, rejections, volume, age); analyst review in phase 2. |
| OQ-490 | Precision and recall bars for enabling a detector; size of the ground-truth set | Agreed with the owner's analyst after the first review; proposal ≥ 60 symbol-years labelled before the detector runs. |
| OQ-491 | Legal/regulatory check before publishing market-wide signals | Owner decides. |
| OQ-492 | Phase 1 needs the scanner signal-condition contract change; accept it in phase 1 or ship phase-1 screeners as ready filters only and extend the scanner in phase 2? | Accept in phase 1 (review point 10: not an island). |
| OQ-493 | Phase-1 scope after the phase-0 coverage report (weekly timeframe, which votes, indices, monthly) | Owner fixes it at the checkpoint; the agent brings a recommendation with the numbers. |
| OQ-494 | Who labels the pattern ground-truth set (recall), and when | The owner's analyst, during phase 2, so phase 4 can start with it. |
