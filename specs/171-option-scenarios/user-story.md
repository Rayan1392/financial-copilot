# User Story: Option Scenarios (options analytics P2)

## Feature Folder

`171-option-scenarios`

## Layers / Area

Layers: backend | frontend | telegram-gateway (text only)
Area: FinancialData | AI | Billing

## Priority

P1

## Complexity

M

## Depends On

170-option-contract-analytics (price basis, contract calculator, `OptionAnalytics` payload, trading-state reader;
released dark in v1.42.0 on 2026-11-29; its AC-12 is the owner's production check and does not block the code)

## References

- `specs/171-option-scenarios/design-proposal.md` (approved at Gate A on 2026-11-29; OQ-209, OQ-210 answered)
- `specs/169-options-analytics/design-proposal.md` sections 3 (days-to-reach under the price band), 5.7, 5.8, 8–12
- `specs/170-option-contract-analytics/user-story.md` (price basis, volatility choice, flags, payload)
- `docs/option-contract-analytics.md`, `docs/option-comparison-answers.md` (Feature 168 fees)
- `docs/domain-glossary.md` terms used: price basis, theoretical value, implied volatility, historical volatility,
  break-even; new terms: scenario grid, position, valuation date, volatility shift, days to reach
- Data model: `FinancialIngestionDbContext` — `OptionContracts`, `OptionOrderBookLevels`, `DailyInstrumentTrades`,
  `InstrumentTradingStates`, `RiskFreeRates`, `PriceAdjustmentEvents` (read only; no change)
- Code: `Domain/Financial/Options/Pricing/*` (`BlackScholesMerton`, `PricingInputs`, `PricingConventions`),
  `Domain/Financial/Options/Analytics/*` (`ContractAnalyticsCalculator`, `OptionTradingCosts`, `OptionPriceBasis`),
  `Application/FinancialData/Options/Analytics/*`, `Application/AI/Orchestration/OptionAnalytics/*`,
  `Application/FinancialData/Options/OptionAnswersOptions.cs` (fees),
  `API/Controllers/MarketOptionsController.cs`, `src/frontend/src/components/app/option-analytics-card.tsx`,
  `src/frontend/src/components/ui/chart.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an investor holding or considering one listed option position,
I want the profit and loss of that position for assumed moves of the share price, the passage of time and a change
in volatility, before and at expiry, with fees,
so that I can see what each outcome would mean for me without anyone predicting which one will happen.

## Business Context

Feature 170 measures one contract today. A position owner's next question is "what if": «اگر اخابر ۱۰٪ بالا برود
ضمخا۹۰۲۱ چقدر سود می‌دهد؟»، «سود و زیان ضمخا۹۰۲۱ در سررسید». The answer is a deterministic grid computed by the backend
on the Feature 169 kernel; the language model only routes the question. Under Tehran's daily price bands a large move
needs several sessions, so the answer also shows the minimum number of trading days a move needs.

## Scope

- Pure Domain scenario grid and payoff with fees for one position.
- Use case and a read-only API route.
- Chat capability `option_scenario` behind its own switch, with follow-ups, a web card with a payoff chart, a
  Telegram and text-fallback composer, billing and availability.

## Out Of Scope

- Multi-leg strategies (spreads, straddles; OQ-200: later), writer margin and capital need (OQ-201), probability of a
  move (OQ-194), early exercise (European, OQ-189), dividends (contracts are adjusted), answer image share.
- A scenario button on the contract card (OQ-210: typed question and follow-up only).
- Screening and IV history (Feature 172).

## Functional Requirements

1. **Position** (OQ-200): long call, short call, long put, short put, or covered call (one long share per contract
   unit plus one short call); quantity 1–100,000 contracts. Default: long, quantity 1.
2. **Entry price**: the user's price when given («با قیمت ۸۰۰ خریدم»); otherwise Feature 170's market price basis.
   With neither, the answer asks for the entry price in one sentence and is not charged. For a covered call the
   share's entry price is the underlying's latest price S. The answer names the entry price source.
3. **Grid axes**:
   - Underlying change x: default −30% … +30% in 5% steps (13 points); the user may give one move («۱۰٪ بالا»),
     a target price («اگر به ۳۰۰۰ برسد») or a range; caps: |x| ≤ 50%, at most 21 points. A requested point is
     always on the grid (added to the default points, sorted).
   - Valuation dates: today, +7 and +14 calendar days and expiry by default; the user may give a number of days
     («اگر ۲۰ روز بگذرد»); dates on or after expiry are dropped (expiry stays); caps: at most 5 dates. Calendar days,
     no holiday calendar.
   - Volatility shift Δσ: {−10, 0, +10} points by default; the user may give one («اگر نوسان ضمنی ۱۰ واحد بالا
     برود»); caps: |Δσ| ≤ 50 points, at most 5 values; σ + Δσ floored at 1%.
4. **Volatility at today** (OQ-209): the contract's IV at its price basis when solved; otherwise the model volatility
   of Feature 170 (HV90, else the longest complete window). The answer names the source. The shift applies to it.
5. **Valuation**: each node before expiry by full Black–Scholes–Merton revaluation (S × (1 + x), remaining calendar
   days ÷ 365, the rate of Feature 170, σ + Δσ); the expiry column is the payoff. No Greek approximation.
6. **P&L** per node, for quantity n and contract size m:
   - before expiry: (value − entry) × m × n × sign − trade fee on the entry premium − trade fee on the exit value;
   - at expiry: the holder exercises when the payoff exceeds the exercise costs, otherwise the contract lapses; P&L =
     (payoff − entry) × m × n × sign − entry trade fee − exercise fee on the strike − transfer tax on the strike for
     the side that delivers the share (OQ-213 for the writer's side);
   - sign = +1 long, −1 short; a covered call adds the share leg (S × (1 + x) − S) × m × n (share fees per OQ-214).
7. **Summary figures**: break-even underlying price(s) at expiry with fees (one for a single option, the covered
   call's one), the minimum and maximum P&L on the grid with their nodes, and for each requested move the minimum
   number of trading days it needs: n = ⌈ln(1 + x) ÷ ln(1 + b)⌉ for a rise and ⌈ln(1 + x) ÷ ln(1 − b)⌉ for a fall,
   b = the underlying's band width (U − L) ÷ (U + L) on its latest stored band; omitted with the reason
   `band_unknown` when no band is stored.
8. **Inputs shown with every answer**: S and its time, entry price and source, σ and its source, r and its date,
   fees, valuation dates, model name and version; Feature 170's data-quality flags for the contract and underlying.
9. **Chat** (`option_scenario`):
   - A contract symbol with scenario wording: «اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ چقدر سود می‌دهد؟»، «سود و زیان
     ضمخا۹۰۲۱ در سررسید»، «سناریوی ضمخا۹۰۲۱»، «ضمخا۹۰۲۱ را با قیمت ۸۰۰ خریدم، اگر ۲۰ روز بگذرد چه می‌شود؟»; position
     words («فروختم»، «فروشنده»، «کاورد کال») and quantity («۵ قرارداد»).
   - Follow-ups after a contract-analysis or scenario answer: «اگر ۲۰ روز بگذرد؟»، «اگر ۱۰٪ پایین بیاید؟»، «در
     سررسید؟»، «اگر نوسان ضمنی ۱۰ واحد بالا برود؟», using the contract (and position) of the active task.
   - Intent rules run before Feature 170's and 168's for scenario wordings; advice wording («بخرم؟»، «توصیه») keeps
     its current route.
   - A request beyond the caps → one sentence with the limits, not charged. Unknown or expired contract, no
     underlying price → Feature 170's sentences, not charged.
10. **Billing** (OQ-196): one credit per answer with a grid (`OptionScenarioAnswered`).
11. **Switch**: `OptionAnalytics:ScenarioEnabled`, default off; while off the capability is not offered and its
    questions keep their current route.

## Data / Schema

No new table, column or migration. Reads the same `FinancialIngestionDbContext` tables as Feature 170, through its
readers and use-case context.

## API (if any)

`MarketOptionsController`, policy `MarketSummaryRead`, not charged.

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/market/options/scenarios` | `contract`, `position` (`long`, `short`, `covered_call`; default `long`; the side comes from the contract), `quantity` (1–100,000), `entryPrice` (optional), `moves` (fractions, optional), `targetPrices` (optional), `days` (optional), `volatilityShifts` (points, optional) | `OptionScenarioAnalysis` (the `scenario` object of the chat payload) | read-only; 404 unknown contract; 409 no underlying price, volatility or rate; 422 cap exceeded (`errors.axes`), bad position, quantity or entry price, no entry price available, or a covered call on a put; 503 switch off |

## AI Query Path (if any)

V2 path: deterministic intent rules in the dialogue gate → gate-routed capability `option_scenario` → executor (no
model call) → payload `OptionAnalytics` kind `Scenario` persisted on the message. The scenario parameters travel in
the MetricSet slot as Feature 170's do («kind=scenario;contract=…;pos=…;qty=…;entry=…;moves=…;days=…;dvol=…») and are
validated against the caps before the executor runs.

## UI (if any)

- **Scenario card** (`src/frontend/src/components/app/`): header (contract, position, quantity, entry price and
  source); summary tiles (break-even, minimum and maximum P&L, days to reach the requested move); payoff chart
  (recharts line through `components/ui/chart.tsx`: P&L against the underlying price, one line per valuation date,
  markers for today's price and break-even); volatility-shift tabs; a price × date table that becomes one row card
  per price on narrow widths; flags; inputs line; fixed note that the grid shows outcomes of assumed moves, not their
  likelihood, and that a thin book may not allow closing at the model value.
- Container queries, no sideways scroll at any width, compact in `/m`, both themes, profit and loss told by sign and
  text as well as colour, chart with a screen-reader summary and the table as its text alternative.
- **Telegram and text fallback**: break-even, extremes, and a short table of five price points at today and expiry
  (Δσ = 0).

## Non-Functional Requirements

- Deterministic; no clock or randomness in Domain code (valuation date is an input); figures rounded once at the
  payload boundary (prices 2 decimals, P&L whole numbers, fractions 4).
- The grid (≤ 21 × 5 × 5 = 525 nodes) is computed in under 50 ms.
- No AI package referenced by the Domain or the scenario use case (architecture test).
- Logs: capability, contract, position, grid size, flags and correlation id; no personal data.
- Wording: «بهترین»، «مناسب»، «پیشنهاد»، «فرصت» absent from the wording modules (test); no probability words.

## Acceptance Criteria

- [x] AC-01: The scenario answer returns the P&L grid over underlying change, valuation date and volatility shift;
  the expiry column equals the payoff minus fees (umbrella AC-07), checked against a hand-computed fixture.
- [x] AC-02: Long and short positions have opposite P&L before fees; a covered call equals the share leg plus the
  short call.
- [x] AC-03: Fees are applied as in requirement 6; the entry price is the user's price or the price basis, and the
  answer says which; without either the answer asks for it and is not charged.
- [x] AC-04: Caps are enforced (API 422; chat answers with the limits, not charged); defaults apply when the
  question gives none; a requested move or day count is on the grid.
- [x] AC-05: Break-even, grid extremes and days-to-reach are shown; days-to-reach is omitted with `band_unknown`
  when no band is stored.
- [x] AC-06: σ is the IV at the basis when solved, else the model volatility, and the answer names it; σ + Δσ is
  floored at 1%.
- [x] AC-07: Same inputs give the same grid (repeated-run test); no model call produces a figure; the grid is
  computed in under 50 ms.
- [x] AC-08: The example questions and follow-ups of requirement 9 reach `option_scenario`; Feature 170 and 168
  wordings keep their routes; the capability is hidden while its switch is off; one credit only when a grid was
  produced.
- [x] AC-09: The API route returns the documented payload and errors.
- [x] AC-10: The card does not scroll sideways at 320, 360, 390 and 1280 px in both themes; text contrast ≥ 4.5:1;
  the chart has a text alternative; banned words absent.
- [ ] AC-11 (owner, production; open): with the switch on, «اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ چقدر سود می‌دهد؟» returns a
  card whose today column at x = 0 and Δσ = 0 matches Feature 170's theoretical value at the same σ.

## Assumptions

- OQ-209 (answered): σ = IV at the price basis when solved, else HV90 (or the longest window); tabs show ±10 points.
- OQ-210 (answered): no scenario button on the contract card.
- Exercise at expiry is automatic when it pays after the exercise costs (European, cash flows as Feature 168's
  break-even formula); otherwise the contract lapses with no exercise fee.
- The band width b is derived from the stored upper and lower limits, which are symmetric around the reference
  price; the latest stored band of the underlying is used for every day of the move.
- Fees for the writer at exercise (OQ-213) and the share leg of a covered call (OQ-214) follow the agent's proposals
  in `specs/open-questions.md` until the owner answers; approving Gate B with them open accepts those proposals.
- The payload version becomes 2 (adds the optional `Scenario` member); clients read version 1 and 2. Feature 170's
  contract and volatility answers are written as version 2 too (same shape, `scenario` null).
- Implementation decisions (2026-11-29, within the approved design):
  - Requested day counts replace the default 7 and 14 days instead of being added to them, so a question about «۲۰ روز»
    gets the columns today, 20 days and expiry. Requested changes and shifts are added to the defaults.
  - A day count at or past expiry is dropped from the columns (expiry is always a column).
  - Target prices («به ۳۰۰۰ برسد») are turned into changes against today's price and count against the change cap.
  - With no band on the underlying's trading date, the latest stored band in the last 30 calendar days is used.
  - The API response is `OptionScenarioAnalysis` (the chat payload's `scenario` object), not the whole
    `OptionAnalytics` wrapper; `position` takes `long`, `short` or `covered_call` (`covered` also accepted), and the
    side comes from the contract.
