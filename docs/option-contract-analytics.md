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
  from the `optionAnalytics` payload on the assistant response and on persisted messages (`OptionAnalytics`, version 2
  since Feature 171 added the optional `scenario` member; version 1 rows read the same; kinds `ContractAnalysis`,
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
price per share that is the user's («با قیمت ۸۰۰») or else the contract's price basis. Stored data only; no provider or
model call. Domain: `OptionScenarioCalculator` (`Domain/Financial/Options/Analytics/OptionScenario.cs`); use case:
`OptionScenarioUseCase`.

- **Axes.** Underlying change −30% … +30% in 5% steps plus the requested changes and target prices («به ۳۰۰۰ برسد»
  becomes a change against today's price); valuation dates today, 7 and 14 days, or the requested day counts instead,
  and expiry (a day count at or past expiry is dropped); volatility shifts −10, 0, +10 points plus the requested ones.
  Caps: |change| ≤ 50% and ≤ 21 changes, ≤ 3 day counts, |shift| ≤ 50 points and ≤ 5 shifts; over a cap the API answers
  422 and the chat answers with the limits, not charged.
- **Valuation.** Before expiry the Feature 169 Black–Scholes kernel at σ + Δσ (floored at 1%), where σ is the implied
  volatility at the price basis when solved, else the model's historical volatility (OQ-209); the answer names which.
  At expiry the payoff: the holder exercises when it pays after the exercise costs.
- **P&L per share** = sign × (value − entry) − trade fee on the entry − trade fee on the value (before expiry), plus the
  share leg of a covered call (no fees on it; the answer says so). At expiry the exercise fee on the strike is paid by
  the writer of a call and the holder of a put, and the transfer tax on the strike by the side that delivers the share
  (OQ-213, OQ-214). The grid is × contract size × contracts, rounded to whole rial once at the payload boundary.
- **Summary.** Break-even underlying prices at expiry, the lowest and highest grid result, and the minimum trading days
  each change needs under today's daily band b = (upper − lower) ÷ (upper + lower): ⌈ln(1 + x) ÷ ln(1 ± b)⌉. The band is
  today's, else the latest stored in the last 30 days; with none, `daysToReachMissing = band_unknown`.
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
  in `styles.css`). Browser check: `npm run test:option-scenario-browser`.
- **Text and Telegram.** `OptionAnalyticsTextComposer`: break-even, extremes, days to reach, P&L at ±20%, ±10%, 0 and the
  requested changes for today, the requested days and expiry, the requested volatility shifts, fees, inputs and the note.
- **API.** `POST /api/v1/market/options/scenarios` (policy `MarketSummaryRead`, not charged). Body: `contract`,
  `position` (`long`, `short`, `covered_call`; default `long`), `quantity` (1–100,000), `entryPrice`, `moves`
  (fractions), `targetPrices`, `days`, `volatilityShifts` (points), all but `contract` optional. Response:
  `OptionScenarioAnalysis`, the same object as the chat payload's `scenario`. Errors: 404 unknown contract; 409 no
  underlying price, volatility or rate (`detail` = `no_underlying_price` …); 422 bad input, axes over a cap
  (`errors.axes` = `move_out_of_range`, `too_many_moves`, `too_many_dates`, `negative_days`, `shift_out_of_range`,
  `too_many_shifts`), no entry price, or a covered call on a put; 503 switch off.

## Configuration (`OptionAnalytics`)

| Key | Default | Meaning |
|---|---|---|
| `ContractAnalysisEnabled` | `false` | `option_contract_analysis` and the contract and chain API routes |
| `VolatilityEnabled` | `false` | `option_volatility` and the volatility API route |
| `ScenarioEnabled` | `false` | `option_scenario` and the scenario API route (Feature 171) |

Fees, the fallback risk-free rate and `TradingDaysPerYear` are Feature 168's `OptionAnswers` settings. Compose variables:
`OPTION_ANALYTICS_CONTRACT_ANALYSIS_ENABLED`, `OPTION_ANALYTICS_VOLATILITY_ENABLED`,
`OPTION_ANALYTICS_SCENARIO_ENABLED`. A change takes effect when the API restarts.

Rollout: the instrument-state sync on (`TSETMC_INSTRUMENT_STATE_ENABLED`, OQ-208) for one session, then the two
switches; Feature 167's option syncs must be on. Rollback: turn the switches off; stored answers stay readable.
