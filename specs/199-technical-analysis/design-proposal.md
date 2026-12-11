# Feature 199 — Technical Analysis: Indicator Summary Gauges, Signals and Pattern Screeners (TSE/IFB)

| | |
|---|---|
| **Status** | **Proposed — not approved.** Gate A pending. No `user-story.md` / `tasks.md` until Gate A. |
| Feature folder | `specs/199-technical-analysis/` (provisional number; renumber at merge if taken) |
| Layers / Area | database, backend, frontend, telegram-gateway (pictures only) · FinancialData, Scanner, AI |
| Priority / Complexity | P1 · XL (delivered in slices, §11) |
| Depends on | 169 (adjusted prices, trading states, OHLC columns), 094 (professional scanners), 159/191 (gauge cards and Telegram pictures), 189/196 (routing of free-form questions) |
| Base | `develop` at `fbe7363` (v1.94.0), read 2026-12-11 |
| Open questions | OQ-TA-01 … OQ-TA-12 (provisional; numbered OQ-473+ when written into `specs/open-questions.md`) |
| Requested by | Kamran, 2026-12-11 (TradingView "Technicals" gauges) + a Sapio customer's list (patterns, trend breaks, divergences, MA crossovers) |

## 0. The request in one paragraph

Two inputs. (1) The owner wants TradingView-style **Technicals** gauges — a Summary gauge plus Oscillators and Moving
Averages gauges — for a symbol, with TradingView's "this is not investment advice" note. (2) A customer asks for
**screeners**: chart patterns (double top/bottom «سقف و کف دوقلو», wedges «کُنج», flags «پرچم»), trend filters
(«روند نزولی شکسته‌شده»), divergences with MACD / RSI / MFI, and price–moving-average crossovers. This proposal
designs both on one deterministic indicator engine, adapted to the Tehran market, and orders them by reliability.

## 1. What TradingView actually computes (read 2026-12-11)

Source: [TradingView Technical Ratings](https://www.tradingview.com/support/solutions/43000614331/).

- **Moving averages group (15 votes):** SMA and EMA 10/20/30/50/100/200, Hull MA 9, VWMA 20, Ichimoku (9, 26, 52).
  MA vote: Buy if MA < price, Sell if MA > price. Ichimoku Buy: Span A > Span B, Base > Span A, Conversion > Base,
  price > Conversion; Sell is the mirror; otherwise Neutral.
- **Oscillators group (11 votes):** RSI 14 (Buy < 30 and rising, Sell > 70 and falling), Stochastic 14,3,3,
  CCI 20, ADX 14 (+DI/−DI, ADX > 20 and rising/falling), Awesome Oscillator, Momentum 10, MACD 12,26,9
  (MACD vs signal), Stochastic RSI 3,3,14,14, Williams %R 14, Bull Bear Power 13, Ultimate Oscillator 7,14,28.
- **Score:** each vote −1/0/+1; group = mean; Summary = mean of the two groups; range −1…+1.
  Strong Sell < −0.5 ≤ Sell < −0.1 ≤ Neutral ≤ 0.1 < Buy ≤ 0.5 < Strong Buy.
- **Pivots** (Classic, Fibonacci, Camarilla, Woodie, DM) are shown on TradingView's technicals page as a table but
  are **not** part of the rating.

Expert reading of this method (it matters for the wording):

- The MA gauge is 15 votes on one question: "is the price above its recent averages?" They are highly correlated, so
  the MA gauge is in practice a **trend-state** meter, not 15 independent opinions.
- The oscillator gauge is mostly neutral by construction (most oscillator rules fire only at extremes), so it moves
  little; MACD and Momentum carry most of its daily movement.
- Summary therefore leans on trend. It is a useful, explainable *snapshot*; it is not a forecast. Its value for Sapio
  is: instant, deterministic, explainable per vote, and identical for every user.

## 2. Current state in the repository (what we can build on)

| Need | Today | Gap |
|---|---|---|
| Daily closes | `DailyInstrumentTrades` (`ClosingPrice`, `LastTradedPrice`, `PriceYesterday`, volume, value) from TSETMC `TradeOneDay`/`TradeLastDay` | Direct feed starts **2026-08-04** (`TsetmcWebService:DailyTradeFromDate`) ≈ 85 trading days. Older rows only where the StockMarketDB bridge imported them; coverage unverified. MA200 needs 200 trading days, Ichimoku 78, a 2-year pattern study ~480. |
| Open/High/Low | `PriceFirst/PriceMin/PriceMax` added by Feature 169 | Null for older rows → Stochastic, CCI, ADX, Williams %R, AO, BBP, UO, MFI, Ichimoku (uses H/L), pivots and patterns cannot run on old days. |
| Adjusted prices | `IAdjustedPriceService` (F169): TSETMC `AdjPrice` events, backward adjustment as of a date, no look-ahead, max 750 days | **Close only** (`AdjustedPricePoint`). Needs O/H/L adjusted with the same factor, and volume handling (§3.4). |
| Daily price band, trading status | `InstrumentTradingStates` (upper/lower limit, status A/AS/AR/…) | Kept 2 years; enough for flags. |
| Base volume «حجم مبنا» | Not stored | Needed for the closing-price reliability flag (§3.3). TSETMC instrument data carries it; read path to be verified. |
| Scanner | 007/008/009 engine + 094 governed ready filters; `GovernedProfessionalFilterCatalog` lists **"RSI / MACD / Ichimoku — no governed canonical technical metric"** as unsupported | Technical filters need a persisted, versioned daily snapshot. |
| Chat route for «تحلیل تکنیکال X» | Feature 150/163 + BUG-020: a technical question about one ticker opens TahlilApp's comprehensive analysis (technical topic) or the fixed refusal (OQ-091 kept only the technical-analysis refusal) | New capability must replace or sit before this route (OQ-TA-07). |
| Gauge UI | `valuation-gauge-cards.tsx` (F159), Telegram gauge PNGs (v1.73.0) | Reuse the visual language; a 5-zone needle gauge is new. |

## 3. Tehran-market adaptations (the senior-analyst part)

### 3.1 Price basis: «قیمت پایانی» vs «آخرین قیمت»

TSE's closing price is not the last trade; it is a volume-weighted price of the day (and moves only partly when volume
is below base volume). It is the official reference for the next day's band and for adjustments. Last price can sit
far from it, especially at the end of a session with a closing auction or thin trading.

- **Proposal:** every indicator and signal uses the **adjusted closing price** as "close". Open/High/Low come from
  trades. Where a bar's adjusted close falls outside [Low, High] (possible because close is an average), clamp it for
  H/L-based formulas only and count the day in data-quality stats. (OQ-TA-01)
- Last price appears only as a "today, live" line on the card ("آخرین قیمت امروز X٪ بالای میانگین ۲۰ روزه"), never as
  an input to the stored daily snapshot.

### 3.2 Daily price limits «دامنه نوسان» and queues «صف»

A ±3% band (±5% or wider at times; wider on the base market and on reopening days) truncates candles. A symbol in a buy
queue closes at the upper limit with demand unfilled; the indicator sees +3%, the market wanted +15%.

Consequences and handling:

- RSI/Stochastic/Williams saturate slowly in a queue run; signals are **late, not wrong**. The card shows a «صف خرید/فروش»
  flag for each of the last 5 days where close = limit and High = Low = limit (or close at limit with min-max range
  < 0.5%), and says that indicators understate the move.
- Flags «پرچم» on TSE are typically a pole made of limit-up days. Pole length is measured in % and in **number of
  limit days**, not in bars only.
- Gaps on reopening after a long halt («بازگشایی») or after a capital increase are not trend signals. A halt longer
  than N trading days (proposal: 20) **splits the series**: indicators restart, patterns never span the halt, and the
  card says «پس از بازگشایی ... روز داده».
- Daily pivot levels outside tomorrow's band are unreachable tomorrow; they are greyed out with «خارج از دامنه نوسان
  فردا». Weekly and monthly pivots are the useful ones on TSE (OQ-TA-03).

### 3.3 Base volume «حجم مبنا» and illiquid symbols

When volume < base volume the closing price moves only proportionally, so the "close" of a thin day is a damped,
partly artificial number. Days below base volume get a quality flag; a symbol with too many of them is **not
eligible** for signals.

**Eligibility rule (proposal, OQ-TA-05):** a symbol gets a technical card and enters screeners only if, in the last
60 trading days, it traded on ≥ 45 days, its median daily value ≥ a configurable floor (proposal 5 billion rials),
and it is not suspended now. Ineligible symbols get the card with «نقدشوندگی کم — سیگنال‌های تکنیکال قابل اتکا نیست»
and no gauge needle, not a silent omission.

### 3.4 Capital increases, dividends and volume

- Prices: the F169 backward adjustment (TSETMC `AdjPrice` factors) is the single rule; extend it from close to
  O/H/L/close with the same factor. Provisional (unverified) adjustments in the window → the card shows the F169
  provisional note and pattern detection is skipped across that date.
- Volume: for a share-count change (bonus/rights capital increase), historical volume should be divided by the price
  factor; for a cash dividend it should not. `AdjPrice` does not say which event it was. Proposal: treat the event as
  share-count when `TotalShares` changed on the ex-date (F177 data), otherwise leave volume unadjusted. Volume-based
  indicators (VWMA, MFI, volume confirmation) show a quality note for 20 days after an unclassified event.
- Rights «حق تقدم» are separate instruments and out of scope.

### 3.5 Calendar and timeframes

- Trading week is **Saturday–Wednesday**; holidays and unplanned closures are frequent. Indicators run on the
  sequence of stored trading days, never on calendar days.
- Weekly bars = Jalali week Sat–Wed; monthly bars = Jalali month (used for pivots and the weekly timeframe).
- No intraday history is stored (only intraday snapshots), so v1 has **daily and weekly** timeframes only
  (OQ-TA-03). Intraday timeframes go to the backlog.
- Data for day D is final after the end-of-day TSETMC sync; the snapshot runs after it. Before that, the card is
  labelled with the previous trading day's date.

### 3.6 Parameters

Use TradingView's parameters unchanged for the rating (users compare with TradingView). For TSE-specific features
(divergence, trend lines, patterns) parameters are versioned configuration, not constants.

## 4. Reliability: what is worth building, and in what order

| Item | Determinism | Reliability on TSE (expert view) | Main risk | Verdict |
|---|---|---|---|---|
| Price × MA crossover («تقاطع قیمت با میانگین»), MA × MA (golden/death cross) | Exact | Good as a *trend-state change* signal; whipsaw in ranges | Many crosses in flat markets | **Phase 2.** Confirmation: close beyond MA for 2 days or by ≥ 1%. |
| Summary/MA/Oscillator gauges | Exact | Good as a snapshot; not predictive alone | Users read "Strong Buy" as advice | **Phase 1**, with neutral wording (OQ-TA-02). |
| Pivots | Exact | Useful as reference levels (weekly/monthly) | Daily levels outside band | Phase 1 table, not in score. |
| RSI/MACD/MFI threshold filters (RSI < 30, MACD cross) | Exact | Medium | Over-sold can stay over-sold in queues | Phase 2 filters. |
| Divergences (RSI, MACD, MFI) | Depends on swing definition | Medium; better on weekly; regular > hidden | False positives, repainting | **Phase 3**, confirmed swings only. |
| Broken trend line («شکست خط روند نزولی») | Algorithmic choice of one canonical line | Medium; humans draw different lines | Disagreement with the user's own line | Phase 3, always with the chart so the user sees the line. |
| Double top/bottom | Definable (two extremes + neckline) | Medium-low; meaningful only after neckline break | Many "forming" false alarms | Phase 4, first pattern. |
| Flag/pennant | Definable with pole rules | Medium-low; TSE queue poles help | Ambiguous consolidation | Phase 4, second. |
| Wedge (rising/falling) | Two converging fitted lines | Low; most subjective | Fits on noise | Phase 4, last, labelled «آزمایشی». |

Rules that apply to everything in phases 3–4:

1. **No repainting.** A swing high/low is confirmed only after K bars on its right (proposal K = 3 daily, 2 weekly).
   Signals are therefore dated "detected on day D, refers to a swing on day D−K". Stored signals never change after
   they are written (new versions get a new `AlgorithmVersion`).
2. **States, not promises.** Patterns have states «در حال شکل‌گیری» → «تأییدشده (شکست خط گردن/سقف کانال)» →
   «باطل‌شده». Screeners default to confirmed only.
3. **Show the geometry.** Every pattern/trend/divergence answer carries a chart with the swing points and lines
   drawn. A list of names without the picture is not credible to a technical trader.
4. **Measure before shipping.** Before patterns leave the switch, run an internal event study on 2 years of TSE data:
   forward 5/10/20-day returns after each signal vs. all eligible symbols on the same days. This is for us and the
   owner (go/no-go per detector), not a user-facing "win rate" (OQ-TA-10).

### 4.1 Proposed detection definitions (v1 parameters, versioned)

- **Swings:** fractal pivots with K bars left and right; ignore swings smaller than 1.5 × ATR(14) from the previous
  opposite swing (removes noise).
- **Regular bullish divergence:** two confirmed swing lows 5–60 bars apart; price low2 < low1; indicator low2 > low1;
  RSI low1 < 40 (for RSI); no close below low2 since. Bearish is the mirror. Hidden divergences: phase 3b, off by
  default. MACD uses the histogram, MFI uses MFI(14) (needs H/L/V — §3.4 note).
- **Downtrend line break:** line through ≥ 2 (score higher with 3) confirmed swing highs over 20–250 bars, negative
  slope, no close above the line between the touches; break = close above the line by ≥ 1% (or 0.25 ATR) with volume ≥
  20-day median. Queue days count as breaks only on the first queue day.
- **Double bottom:** two swing lows within ±3% of each other, 10–120 bars apart, a swing high between them at least
  8% above the lows (neckline); confirmed on a close above the neckline; invalid on a close 3% below the lower low.
  Double top is the mirror.
- **Flag:** pole ≥ 15% in ≤ 10 bars (or ≥ 3 limit-up days); consolidation 5–20 bars retracing ≤ 50% of the pole in a
  near-parallel channel; confirmed on a close above the channel.
- **Wedge:** upper and lower lines each with ≥ 3 touches, converging, both sloping the same way, 20–120 bars;
  confirmed on a close outside the line opposite to the slope.

## 5. Goals and non-goals

Goals:

- One deterministic, versioned indicator engine (pure domain code) used by chat, screeners and pictures.
- A per-symbol technical card: Summary + Oscillators + Moving-Averages gauges, per-indicator vote table, pivots, recent
  signals, price chart with MAs, data-quality flags and the disclaimer.
- Screeners over all eligible symbols for the customer's list, from a daily stored snapshot.
- Honest handling of TSE specifics (§3) and visible data-quality states.

Non-goals (v1): intraday timeframes; user-drawn lines; alerts/notifications when a signal fires (backlog, natural
next step); Elliott waves, harmonic patterns, head-and-shoulders, candlestick patterns (backlog); LLM-written
technical commentary (later, behind a switch, with a number validator as in OQ-198); price targets as promises.

## 6. Proposed architecture

```
Domain (pure, no I/O)                       Application                               Infrastructure / Worker
──────────────────────                      ───────────                               ────────────────────────
Financial/Technical/                        FinancialData/Technical/                  Ingestion: TSETMC daily backfill
  OhlcvBar, OhlcvSeries (VO, validated)       ITechnicalSeriesSource (port)             (TradeOneDay per date, resumable)
  Indicators/ (SMA, EMA, HMA, VWMA,           TechnicalSnapshotUseCase                 EfCore OHLCV reader (+O/H/L adjust)
    Ichimoku, RSI, Stoch, CCI, ADX, AO,       TechnicalCardQuery (chat)                TechnicalSnapshotJob (Worker, EOD)
    Mom, MACD, StochRSI, W%R, BBP, UO,        TechnicalScreenQuery (scanner)           TechnicalDailySnapshots table
    ATR, MFI)                                 Eligibility policy                       Picture renderer (Telegram, reuse 191)
  Rating/TechnicalRatingPolicy (TV rules)
  Pivots/ (Classic, Fib, Camarilla, Woodie, DM)
  Swings/, Divergence/, TrendLines/, Patterns/
  TseBarFlags (queue, below-base-volume,
    halt split, provisional adjustment)
```

- **One adjustment rule:** extend `IAdjustedPriceService` (F169) to return adjusted OHLCV bars instead of adding a
  second adjustment path. Close-only consumers keep their contract (`AdjustedCloses`).
- **Domain engine is pure and versioned** (`TechnicalAlgorithmVersion`). Every stored value carries it. Unit tests
  use golden series computed offline with a reference library (TA-Lib/pandas-ta) and a few TradingView screenshots
  of the same TSE symbol and date supplied by the owner.
- **End-of-day snapshot** (`TechnicalDailySnapshots`): one row per (instrument, trading date, timeframe, algorithm
  version) with the three ratings, each vote and value as JSON, pivots, flags, and a child table
  `TechnicalSignals` (type, direction, state, detected-on, refers-to dates, key prices/lines as JSON). ~800 eligible
  symbols × 2 timeframes per day; retention 3 years. Screeners and the card read the snapshot, so results are
  reproducible and the chat path does no heavy work.
- **Job semantics (Release It!):** runs after the end-of-day trade sync succeeds; idempotent per (date, version);
  bounded parallelism; per-symbol failure isolated and counted; a run summary in the admin data-sync view; re-run for a
  date range after a version change or a late adjustment event (pattern detection re-evaluated for affected symbols).
- **Backfill job:** TSETMC `TradeOneDay(date, flow)` per trading date and flow, resumable with a stored cursor,
  paced (one call at a time, timeout and bounded retry already in `TsetmcWebServiceClient`), dry-run first with a
  coverage report (symbols × days, % with O/H/L). Proposal: 2 years back (OQ-TA-04).
- **Card freshness:** card shows "بر اساس داده‌های پایان معاملات [date]". Optional live line from the latest quote.

### 6.1 Chat and screeners

- **Single symbol:** «تحلیل تکنیکال فولاد», «اندیکاتورهای خودرو», «وضعیت تکنیکال شستا هفتگی» → technical card.
  Routing via the existing gate/semantic layer (189/196); the current technical refusal and TahlilApp technical route
  change per OQ-TA-07.
- **Screeners:** governed ready filters in the 094 catalog (removes the "RSI / MACD / Ichimoku unsupported" line):
  - «جمع‌بندی تکنیکال مثبت قوی» (rating > 0.5), and weakest list.
  - «قیمت میانگین ۲۰/۵۰/۱۰۰/۲۰۰ روزه را به بالا/پایین قطع کرد» (today / last N days).
  - «تقاطع طلایی / مرگ» (MA50 × MA200).
  - «RSI زیر ۳۰ / بالای ۷۰», «تقاطع MACD».
  - «واگرایی مثبت/منفی RSI | MACD | MFI».
  - «شکست خط روند نزولی».
  - «کف دوقلو / سقف دوقلو / پرچم / کنج» (confirmed by default).
  Each result row: symbol, signal date, key numbers, state, and a link to the symbol's card/chart. Free-text
  «سهم‌هایی که واگرایی مثبت RSI دارند» maps to these filters; the LLM resolves names/parameters only (094 rule).
- **Telegram:** the card as a PNG (gauges + vote summary) via the F191 picture path, plus the text summary.

### 6.2 Wording and the disclaimer (OQ-TA-02)

TradingView's labels are Strong Buy/Buy/Neutral/Sell/Strong Sell. On a Persian product used by retail investors in a
regulated market, «خرید قوی» reads as a recommendation. Proposal:

- Gauge zones: «منفی قوی · منفی · خنثی · مثبت · مثبت قوی» (subtitle: «برآیند اندیکاتورها»), each vote shown as
  «مثبت/منفی/خنثی».
- A fixed line on every card, picture and screener result: «این جمع‌بندی خودکارِ اندیکاتورهای تکنیکال است و
  توصیهٔ خرید، فروش یا نگهداری نیست و شرایط شخصی شما را در نظر نمی‌گیرد.» plus an info icon explaining the method
  (as TradingView does) and a link to a short public guide page «راهنمای تحلیل تکنیکال ساپیو».
- No price targets in v1 (OQ-TA-08); patterns state their confirmation level, not "expected rise".

## 7. UX sketch (web/mobile)

1. Header: symbol, timeframe toggle (روزانه / هفتگی), data date, flags (صف، نقدشوندگی کم، تعدیل موقت).
2. Three gauges as in TradingView (Summary large, Oscillators and MAs small), counts under each
   («۱۲ مثبت · ۲ خنثی · ۱ منفی»).
3. Tabs (owner UI rule: tabs, not one long page): «اندیکاتورها» (vote tables), «سیگنال‌ها» (recent crossovers,
   divergences, trend breaks, patterns with dates), «نمودار» (candles + MA20/50/200 + drawn lines), «پیوت‌ها».
4. Footer disclaimer + method info.

Mock-ups (light/dark, phone/desktop) come with Gate B.

## 8. Credits and plans (OQ-TA-06)

Proposal: single-symbol card 1 credit (like other data cards); screener run 2 credits; patterns/divergences
screeners (phase 3–4) Plus and above or 3 credits. Owner decides.

## 9. Observability

Snapshot job: symbols processed/skipped by reason, duration, failures, coverage %, adjustment-provisional count.
Chat: technical card requests, ineligible-symbol rate, timeframe mix. Screeners: hits per filter per day (a detector
firing on 300 symbols on one day is a bug or a market-wide event and is alerted). Admin «تحلیل تکنیکال» tab:
coverage, last run, per-detector daily counts.

## 10. Risks

| Risk | Mitigation |
|---|---|
| Not enough history (MA200, Ichimoku, patterns) | Phase 0 backfill + coverage report before Phase 1; indicators needing more data than available show «داده کافی نیست» instead of a vote (vote excluded from the mean, counted as missing). |
| Close outside H/L, thin days, queues | §3 flags and eligibility. |
| Users treat gauges as advice / regulatory exposure | Neutral wording, fixed disclaimer, no targets, OQ-TA-02. |
| Pattern false positives damage trust | Confirmed-only defaults, event study gate, «آزمایشی» label, chart overlay. |
| Mismatch with TradingView numbers | Same parameters; differences explained by price basis (پایانی) and adjustment; golden tests. |
| Late adjustment events change history | Re-run affected symbols; signals keep algorithm and data fingerprint. |
| Load | EOD batch only; chat reads rows; screeners paginated (094 limits). |

## 11. Delivery slices (one Gate A; each slice gets its own Gate B task list)

| Slice | Content | Switch |
|---|---|---|
| **0 — Data foundation** | Adjusted OHLCV series (extend F169), TSETMC daily backfill (dry-run + coverage report to the owner), base volume read (if available), bar flags, eligibility policy, admin coverage view | none (data only) |
| **1 — Technical card** | Indicator library + TradingView rating + pivots; EOD snapshot for rating; chat card (web/mobile) + Telegram picture; disclaimer + guide page; route change for «تحلیل تکنیکال X» | `TechnicalAnalysis__CardEnabled` |
| **2 — Crossovers and threshold screeners** | Price×MA, MA×MA, RSI/MACD thresholds as signals and 094 ready filters; chat phrasing | `TechnicalAnalysis__ScreenersEnabled` |
| **3 — Swings, divergences, trend breaks** | Swing engine, RSI/MACD/MFI divergences, downtrend-line breaks, chart overlays, screeners | `TechnicalAnalysis__SignalsEnabled` |
| **4 — Patterns** | Event study first; then double top/bottom, flag/pennant, wedge (each enabled separately after its study) | `TechnicalAnalysis__Patterns__*` |
| Later (backlog) | Alerts on signals, intraday timeframes, more patterns, LLM commentary | — |

## 12. Draft acceptance criteria (finalised in `user-story.md` after Gate A)

1. For a fixed golden series, every indicator value matches the reference to 1e-6 relative, and the 26 votes and
   three ratings match the TradingView rule table.
2. Indicators use adjusted O/H/L/C from the single F169 adjustment rule; a capital-increase day produces no
   crossover/pattern signal by itself.
3. An indicator without enough history shows «داده کافی نیست» and is excluded from the mean; the card states how many
   votes were counted.
4. Ineligible symbols (§3.3) never appear in screeners and their card has no needle, with the reason shown.
5. A halt longer than 20 trading days splits the series; no swing, line or pattern spans it.
6. A stored signal never changes after it is written; re-runs with a new algorithm version write new rows.
7. Every card, picture and screener response carries the disclaimer line.
8. Screener runs on the same snapshot return identical ordered results (094 reproducibility).
9. Queue days are flagged on the card; flags count is correct for fixture series.

## 13. Open questions (owner decides; nothing here is decided silently)

| # | Question | Agent's proposal |
|---|---|---|
| OQ-TA-01 | Price basis for indicators: «پایانی» or «آخرین»? | Adjusted «پایانی»; last price only in a live line. |
| OQ-TA-02 | Gauge labels: TradingView's «خرید قوی… فروش قوی» or neutral «مثبت قوی… منفی قوی»? Disclaimer text. | Neutral labels + the fixed line in §6.2. |
| OQ-TA-03 | Timeframes in v1; which pivots. | Daily + weekly; Classic, Fibonacci, Camarilla on weekly/monthly; daily pivots shown greyed when outside the band. |
| OQ-TA-04 | Backfill depth. | 2 years (~480 trading days) for shares and ETFs, dry-run with coverage report first. |
| OQ-TA-05 | Universe and eligibility thresholds. | Shares (TSE, IFB main, base market) and equity ETFs; no options, rights, bonds, fixed-income funds; §3.3 thresholds as config. |
| OQ-TA-06 | Credits and plan gating. | §8. |
| OQ-TA-07 | «تحلیل تکنیکال X» today opens TahlilApp's analysis (BUG-020) or the fixed refusal (OQ-091). New behaviour? | Sapio technical card first; when TahlilApp has a technical analysis for the symbol, a follow-up button «تحلیل تکنیکال تحلیل‌گر (تحلیل جامع)». |
| OQ-TA-08 | Show classic pattern targets (measured move)? | Not in v1. |
| OQ-TA-09 | Live intraday update of the card? | No; EOD snapshot + one live-price line. |
| OQ-TA-10 | Event-study gate for patterns: who approves, and is any hit-rate shown to users? | Owner approves per detector from an internal report; nothing shown to users in v1. |
| OQ-TA-11 | Hidden divergences and MFI. | Regular divergences on RSI and MACD in slice 3; MFI in the same slice with the volume-quality note; hidden divergences off by default. |
| OQ-TA-12 | Which slice first after Gate A? | Slice 0 (data), then 1. Slice 2 can follow quickly since crossovers need only closes. |
