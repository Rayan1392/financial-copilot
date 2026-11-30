# Option Contract Analytics (Feature 170)

Assistant answers and API routes that measure one listed option contract, or the volatility of one underlying with
listed options: price basis, theoretical value, implied and historical volatility, Greeks, break-even, leverages and
data-quality flags. The answers measure; they never recommend. Spec: `specs/170-option-contract-analytics/`.

Data: Feature 167's stored contracts and order book, Feature 169's adjusted daily prices, governed risk-free rates and
instrument trading states. The answer path reads stored data only; it never calls a provider and makes no model call.
Both capabilities are released dark: each has its own switch, default off.

## Questions

Matched by `OptionAnalyticsIntentRules` in the V2 dialogue gate, before Feature 168's rules.

| Wording | Capability |
|---|---|
| «تحلیل ضمخا۹۰۲۱», «ارزش نظری ضمخا۹۰۲۱», «دلتای ضمخا۹۰۲۱», «یونانی‌های ضمخا۹۰۲۱», «نوسان ضمنی ضمخا۹۰۲۱» | `option_contract_analysis` |
| «نوسان اخابر», «نوسان تاریخی اخابر», «نوسان ضمنی و تاریخی اخابر» | `option_volatility` |
| «دلتاش چقدره؟», «یونانی‌هاش؟», «ارزش نظریش؟» after a contract or option-comparison answer | `option_contract_analysis` on the contract of the active task |
| «نوسانش؟» after an option answer | `option_volatility` on the underlying of the active task |

- A contract question needs a listed, unexpired contract; its underlying becomes the answer's subject, the contract and
  quantity travel in the task state. Optional quantity: «۵ قرارداد» (1 to 100,000).
- A volatility question needs an underlying that has listed options (`ListUnderlyingSymbolsAsync`).
- Not matched, so they keep their own route: a bare contract with option words («اختیار خرید ضمخا9021», Feature 168),
  a company analysis («تحلیل اخابر»), advice wording («بخرم», «توصیه»), several symbols, an unknown or expired contract.
- Persian and Arabic-Indic digits are read as ASCII digits (stored symbols use ASCII digits).

## Figures

Definitions live in `Domain/Financial/Options/Analytics/` (pure Domain code) on the Feature 169 pricing kernel. Inputs:
S = the underlying's latest stored price; T = calendar days to expiry ÷ 365; r = ln(1 + annual rate in force on the
underlying's trading date); no dividends (contracts are adjusted). Same inputs → same output.

- **Price basis** (`PriceBasisPolicy`): mid = (bid₁ + ask₁) ÷ 2 when both level-1 sides exist, the order book is
  current (Feature 168's freshness rule) and (ask₁ − bid₁) ÷ mid ≤ 10%; otherwise the last trade price when the contract
  traded on the underlying's trading date; otherwise no market price. The stored quote's trading date is the last
  trade date.
- **Theoretical value**: Black–Scholes–Merton with σ = HV90, or the longest complete window when HV90 is missing (the
  window is named). **Difference** = (theoretical − market) ÷ market. At expiry the value is the payoff.
- **Implied volatility** at the basis, and at bid₁ and ask₁ when both exist (range). No solution → no figure, with the
  solver's reason (below discounted intrinsic, above the model's upper bound, expiry too near, outside 1%–500%).
- **Greeks** Δ Γ Θ ν ρ per share (Θ per calendar day, ν per volatility point, ρ per rate point), per contract (×
  contract size) and for the position (× quantity). They use the IV at the basis when solved, otherwise the model σ;
  the answer names which.
- **Intrinsic value**; **time value** at market and at theoretical value.
- **Break-even at expiry** with Feature 168's fees: call K(1 + exercise fee) + P(1 + trade fee); put
  K(1 − exercise fee − transfer tax) − P(1 + trade fee); and its distance from S.
- **Simple leverage** S ÷ P; **effective leverage** Δ × S ÷ P. P is the market basis, otherwise the theoretical value
  (the answer says so).
- **Moneyness** S ÷ K: in, at (within ±2%) or out of the money.
- **Historical volatility 30/60/90** on the adjusted series as of the underlying's trading date (91 closes at most),
  each with: returns used, limit-hit share (days at the band limit over days with a stored band; a note above 20%),
  adjustment days and a provisional-adjustment marker.
- **ATM implied volatility** (volatility answer): per listed expiry (12 at most), calls and puts separately, from the
  contract whose strike is nearest to S (ties: lower strike, then symbol); no interpolation.

A figure that cannot be computed is `null` with a snake_case reason code, never 0. Figures are rounded once, at the
payload boundary (`OptionAnalyticsRounding`): prices 2 decimals, ratios and volatilities 4, leverages 2, Greeks per
share 4 (Γ 8), per contract Δ 2, Γ 6, others whole numbers.

## Data-quality flags

In a fixed order, each with a Persian text in the card and the text answer: `underlying_halted`,
`underlying_status_unknown`, `contract_halted`, `contract_status_unknown`, `underlying_at_upper_limit`,
`underlying_at_lower_limit`, `order_book_not_current`, `one_sided_book`, `no_orders`, `wide_spread`,
`not_traded_today`, `historical_window_incomplete`. Status and band come from `InstrumentTradingStates` for the
underlying's trading date (`EfCoreInstrumentTradingStateReader`); no row → status unknown.

## Outcomes without figures (not charged)

Unknown or expired contract, an underlying without listed options, an unlisted expiry, or no stored underlying price →
one sentence each. An answer with figures costs one credit: `OptionContractAnalysisAnswered` or
`OptionVolatilityAnswered` (OQ-196).

## Channels

- **Web**: `OptionContractAnalysisCard` and `OptionVolatilityCard` (`src/frontend/src/components/app/option-analytics-card.tsx`),
  from the `optionAnalytics` payload on the assistant response and on persisted messages (`OptionAnalytics`, version 3
  since the scenario direct-answer change added optional scenario members; version 2 added the optional `scenario`
  member in Feature 171; older rows read the same; kinds `ContractAnalysis`,
  `Volatility` and `Scenario`; `Screen` is reserved for Feature 172). Nothing
  scrolls sideways: the main figures are two tiles per row below a card width of 34rem and in the phone workspace, four
  above. The volatility chart is HTML bars hidden from screen readers, with the same numbers as a screen-reader summary
  and as text. Browser check: `npm run test:option-analytics-browser`.
- **Telegram and text fallback**: `OptionAnalyticsTextComposer`, the persisted message text as well.
- **API** (`MarketOptionsController`, policy `MarketSummaryRead`, not charged):

  | Route | Query | Errors |
  |---|---|---|
  | `GET /api/v1/market/options/contracts/{symbol}/analytics` | `quantity` 1–100,000 (default 1) | 404 unknown contract, 409 no underlying price, 422 bad quantity, 503 switch off |
  | `GET /api/v1/market/options/analytics` | `underlying`, `expiry` (optional, nearest), `side` `call`/`put` (default call) | the same; follows `ContractAnalysisEnabled` |
  | `GET /api/v1/market/options/volatility` | `underlying` | the same; follows `VolatilityEnabled` |

- **Logs**: one line per answer with capability, symbol, basis and flags, plus the correlation identifier.

All Persian labels live in `OptionAnalyticsWording` (backend) and `src/frontend/src/lib/chat/option-analytics.ts`
(web). Neither may contain «بهترین», «مناسب», «پیشنهاد» or «فرصت»; tests check both.

## Scenarios (Feature 171)

The P&L grid of one position on a listed contract (`option_scenario`, spec `specs/171-option-scenarios/`): long or
short call or put, or a covered call (the share bought at today's price plus a short call), N contracts, at an entry
price per share that is the user's («با قیمت ۸۰۰»), else the whole-rial price a market order would get from a current
five-level book (`OptionComparisonPolicy.Fill`: a buyer pays the ask fill rounded up, a seller gets the bid fill rounded
down; `entryPriceSource` = `ask_fill` / `bid_fill`), else the contract's price basis rounded the same way
(`market_basis`). Because the entry is the executable price, "no change, today" shows the spread as a loss. Stored data
only; no provider or
model call. Domain: `OptionScenarioCalculator` (`Domain/Financial/Options/Analytics/OptionScenario.cs`); use case:
`OptionScenarioUseCase`.

- **Axes.** Underlying change −30% … +30% in 5% steps plus the requested changes and target prices («به ۳۰۰۰ برسد»
  becomes a change against today's price); valuation dates today, 7 and 14 days, or the requested day counts instead,
  and expiry (a day count at or past expiry is dropped); volatility shifts −10, 0, +10 points plus the requested ones.
  Caps: |change| ≤ 50% and ≤ 21 changes, ≤ 3 day counts, |shift| ≤ 50 points and ≤ 5 shifts; over a cap the API answers
  422 and the chat answers with the limits, not charged.
- **Valuation.** Before expiry the Feature 169 Black–Scholes kernel at σ + Δσ (floored at 1%), where σ is the implied
  volatility at the price basis when solved, else the model's historical volatility (OQ-209); the answer names which.
  At expiry the payoff, with an assumption the card and the text state (OQ-237): physical settlement, and the holder
  requests exercise when it pays after the exercise costs. Exercise is not automatic. Cash settlement is not modelled.
- **P&L per share** = sign × (value − entry) − trade fee on the entry − trade fee on the value (before expiry), plus the
  share leg of a covered call (no fees on it; the answer says so). At expiry the exercise fee on the strike is paid by
  the writer of a call and the holder of a put, and the transfer tax on the strike by the side that delivers the share
  (OQ-213, OQ-214). The grid is × contract size × contracts, rounded to whole rial once at the payload boundary.
- **Reachability** (change `scenario-direct-answer-and-feasibility`). Trading sessions are Saturday to Wednesday, without
  official holidays (OQ-217). With today's band [L, U] and b = (U − L) ÷ (U + L), a valuation date n sessions after today
  can reach [L(1−b)ⁿ, U(1+b)ⁿ]; today n = 0. A band from an earlier day (latest stored in the last 30 days) uses today's
  price × (1 ± b) per session and the answer says so (`bandStatus = earlier_day`). Cells outside the range are
  `feasible = false`; with no band every cell is feasible, `bandStatus = unknown` and
  `daysToReachMissing = band_unknown`. `reach` lists the range per valuation date (rounded inward to whole rial).
- **Summary.** Break-even underlying prices at expiry; the lowest and highest result among feasible cells, per volatility
  shift (`extremes`; `minimum`/`maximum` are the shift-0 pair); the minimum trading sessions after today each change needs
  to fall inside the reachable range (0 = today); and the full-loss threshold (`threshold`): a call at or below strike ×
  (1 + exercise fee) rounded down, a put at or above strike × (1 − exercise fee − transfer tax) rounded up, with outcome
  `full_loss` (holder), `premium_kept` (writer) or `not_exercised` (covered call) (OQ-219).
- **Percent and rounding.** `capital` is the basis of percent (OQ-215): `total_paid` = premium × (1 + trade fee) × shares
  for a holder, `premium_received` for a writer, `net_capital` = (share − premium + trade fee × premium) × shares for a
  covered call. Rial P&L is rounded down to whole rial and percent down to 0.1% (`profitLossPercent` is the fraction
  floored to 0.001), with a 10⁻⁶ tolerance, in `OptionScenarioPayloadMapper` only (OQ-216).
- **Direct answer.** `headline` answers the question first: for each requested change or target price the price, the P&L
  in rial and percent at expiry and at each valuation date where it is reachable (or the date it names), and the minimum
  sessions; with none requested, one `no_change` line at expiry.
- **Curves.** `curveMoves` (1% steps over the grid's change range plus the exact threshold and break-even changes) and
  `curves` (P&L per valuation date and volatility shift) let the web card interpolate any price without a server call.
- **Chat.** Deterministic rules in the dialogue gate (`OptionScenarioIntentRules`): one contract symbol with a scenario
  word («سود و زیان»، «سناریو»), or «اگر» or a word for expiry with an axis. Position words («خریدم»، «فروختم»، «کاورد کال»),
  «N قرارداد», «N روز / هفته», «N٪ بالا/پایین», «نوسان N واحد بالا», «به N برسد», «با قیمت N». A number the rules cannot
  place, advice wording or two contracts keep today's routes. Follow-ups without a contract («اگر ۲۰ روز بگذرد؟»،
  «در سررسید؟») use the contract of an active scenario or contract-analysis task and keep its position and entry price.
  The parameters travel in the MetricSet slot (`kind=scenario;qty=…;contract=…;pos=…;entry=…;moves=…;targets=…;days=…;dvol=…`).
- **Billing.** One credit (`OptionScenarioAnswered`) only when a grid was produced; unknown or expired contract, no
  entry price, no volatility, no rate, a covered call on a put, and axes over the caps are not charged.
- **Web.** `OptionScenarioCard` (`src/frontend/src/components/app/option-scenario-card.tsx`): header, summary tiles,
  volatility-shift tabs, a recharts payoff chart through `components/ui/chart.tsx` (one line per valuation date, today's
  price and break-even marked, a screen-reader summary), and the price × date table, which becomes one card per price
  below a card width of 36rem. Gain and loss are told by sign as well as colour (`--scenario-gain`, `--scenario-loss`
  in `styles.css`). Version 3 adds: the direct answer first; a threshold tile, a shaded area and line on the chart and a
  marker row in the table; infeasible cells dimmed and starred with a note; lowest/highest tiles that follow the
  volatility tab; a «ریال / درصد» toggle that opens in percent; a draggable chart cursor and a slider (≥ 44 px, arrow keys) with a live readout
  (`aria-live`) interpolated from `curves`; and a footer without the historical volatility. A version-2 payload renders
  as before. Browser check: `npm run test:option-scenario-browser`.
- **Text and Telegram.** `OptionAnalyticsTextComposer`: the direct answer first, then break-even, the full-loss
  threshold, feasible extremes, sessions to reach, P&L at ±20%, ±10%, 0 and the requested changes for today, the
  requested days and expiry (unreachable values starred), the requested volatility shifts, fees, inputs (without the
  historical volatility) and the note.
- **API.** `POST /api/v1/market/options/scenarios` (policy `MarketSummaryRead`, not charged). Body: `contract`,
  `position` (`long`, `short`, `covered_call`; default `long`), `quantity` (1–100,000), `entryPrice`, `moves`
  (fractions), `targetPrices`, `days`, `volatilityShifts` (points), all but `contract` optional. Response:
  `OptionScenarioAnalysis`, the same object as the chat payload's `scenario`. Errors: 404 unknown contract; 409 no
  underlying price, volatility or rate (`detail` = `no_underlying_price` …); 422 bad input, axes over a cap
  (`errors.axes` = `move_out_of_range`, `too_many_moves`, `too_many_dates`, `negative_days`, `shift_out_of_range`,
  `too_many_shifts`), no entry price, or a covered call on a put; 503 switch off.

## Daily snapshot, IV history and screener (Feature 172)

Spec: `specs/172-option-screening-and-iv-history/`. Ships dark: all three switches are off by default.

- **Daily snapshot.** `OptionDailyAnalyticsSnapshotUseCase` stores one row per contract and trading date in
  `OptionDailyAnalytics`. It computes the row through `OptionAnalyticsCalculator`, the same way the contract answer
  does. It works one underlying at a time; a failed underlying is counted and logged, and the others still run. A rerun
  with unchanged inputs changes nothing; changed inputs update the end-of-day row. Rows older than 3 years are deleted
  in batches of 5,000 per run. The worker runs the snapshot last in the end-of-day block, after the instrument states,
  when `TsetmcPolling:OptionAnalyticsSnapshotEnabled` is on. A failed run logs a warning and does not stop the worker.
- **Backfill (OQ-220).** `OptionDailyAnalyticsBackfillUseCase` computes past days from stored closing prices. These rows
  use basis `close` and `Source = Backfill`, and they have no open interest or book.
  - It never replaces an end-of-day row.
  - It skips dates before the underlying's last applied adjustment ex-date. It also skips contracts whose terms changed
    after the date.
  - When no rate is in force on a date, it uses the earliest stored risk-free rate.
  - A dry run is the default and writes nothing.
  - Each call handles at most `maxDates` trading dates (default 10, maximum 60) and returns `nextFrom` for the next call.
- **IV history.** The volatility answer (payload version 4) adds `impliedVolatilityHistory` per side, read from the
  stored snapshot.
  - The day's value comes from the nearest expiry at least 14 days away, with a strike within 10% of the price.
  - The window is the last 240 snapshot days. At least 60 values are needed, or the answer says the history is too
    short.
  - Rank = (latest − min) ÷ (max − min); a flat range has no rank. Percentile = the share of values strictly below the
    latest.
  - The answer states the window, the number of values, how many were backfilled, and the basis.
- **Screener (OQ-221, OQ-222).** `OptionScreenerUseCase` filters the latest end-of-day snapshot. It joins the current
  level-1 books, the open interest and the trading states, and it solves no volatility.
  - Universe: contracts that have not expired and are not halted, with a current or one-sided book or a trade on the
    snapshot date.
  - Filters: side, days to expiry, moneyness, |Δ|, open interest, trade value, relative spread, depth, IV, IV ÷ HV and
    the difference from market. Each filter is bounded.
  - Sort: by default open interest, descending. A row missing the sort figure goes last; ties break by symbol.
  - Limit: 1–50 (default 20). The chat asks for 50; the text and Telegram answers list 10 rows.
  - The answer states the snapshot date, the order-book and open-interest times, and the filters applied. The wording
    stays neutral: no «بهترین», «مناسب», «پیشنهاد» or «فرصت».
- **Chat.** Route `option_screen` (gate-routed, 1 credit, only when rows are returned; status `OptionScreenAnswered`). A
  named underlying must have listed options. With no rows, the answer repeats the filters; with invalid filters, it
  lists the filter catalogue. Model-proposed filters (`ScreenModelFiltersEnabled`) are not implemented yet
  (`specs/backlog.md`).
- **API.**
  - `GET /api/v1/market/options/screener`. Query parameters: `underlying`, `side`, `minDaysToExpiry`, `maxDaysToExpiry`,
    `moneyness` (CSV), `minAbsoluteDelta`, `maxAbsoluteDelta`, `minOpenInterest`, `minTradeValue`, `maxRelativeSpread`,
    `minDepth`, `minImpliedVolatility`, `maxImpliedVolatility`, `minImpliedToHistorical`, `maxImpliedToHistorical`,
    `minDifference`, `maxDifference`, `sort`, `direction`, `limit`. Response: `OptionAnalytics` version 4, kind
    `screen`. Errors: 422 for invalid filters; 404 when no snapshot is stored yet (`no_snapshot`) or the underlying has
    no listed option (`no_option_contracts`); 503 when the switch is off.
  - DataAdmin: `POST /api/v1/admin/options/analytics/snapshot?date=` runs the snapshot. A past date goes through the
    backfill.
  - DataAdmin: `POST /api/v1/admin/options/analytics/backfill?from=&to=&underlying=&dryRun=true&maxDates=10`. It returns
    422 for bad bounds.

Rollout (owner):
1. Release with every switch off.
2. Run a backfill dry run on production and send the coverage report (task 2.7).
3. After the coverage is reviewed, run the real backfill call by call until `nextFrom` is null.
4. Turn on `TSETMC_OPTION_ANALYTICS_SNAPSHOT_ENABLED` and watch one end-of-day run.
5. Turn on `OPTION_ANALYTICS_SCREEN_ENABLED`.

Rollback: turn the switches off. The table and stored answers stay.

## Options guide link (Feature 173)

Every contract analysis, volatility, scenario and screen answer ends with a link to the matching section of the public
options guide `/options-guide`. Cards link to the sections `black-scholes`, `implied-volatility`, `scenarios` and
`screening`. Telegram and no-data texts get a line built from `OptionAnswers:GuideUrl`. See
`docs/option-comparison-answers.md`, "Options guide link".

## Configuration (`OptionAnalytics`)

| Key | Default | Meaning |
|---|---|---|
| `ContractAnalysisEnabled` | `false` | `option_contract_analysis` and the contract and chain API routes |
| `VolatilityEnabled` | `false` | `option_volatility` and the volatility API route |
| `ScenarioEnabled` | `false` | `option_scenario` and the scenario API route (Feature 171) |
| `ScreenEnabled` | `false` | `option_screen` and the screener API route (Feature 172) |
| `ScreenModelFiltersEnabled` | `false` | Reserved for model-proposed screen filters; not implemented yet |

Fees, the fallback risk-free rate and `TradingDaysPerYear` are Feature 168's `OptionAnswers` settings. Compose variables:
`OPTION_ANALYTICS_CONTRACT_ANALYSIS_ENABLED`, `OPTION_ANALYTICS_VOLATILITY_ENABLED`,
`OPTION_ANALYTICS_SCENARIO_ENABLED`, `OPTION_ANALYTICS_SCREEN_ENABLED`. A change takes effect when the API restarts.

Rollout: the instrument-state sync on (`TSETMC_INSTRUMENT_STATE_ENABLED`, OQ-208) for one session, then the two
switches; Feature 167's option syncs must be on. Rollback: turn the switches off; stored answers stay readable.
