# User Story: Option Contract Analytics (options analytics P1)

## Feature Folder

`170-option-contract-analytics`

## Layers / Area

Layers: backend | frontend | telegram-gateway (text only)
Area: FinancialData | AI | Billing

## Priority

P1

## Complexity

L

## Depends On

169-options-analytics (pricing kernel, adjusted prices, rate history and trading states are released, v1.41.4–v1.41.5;
its task 2.5 and AC-04 stay open — the owner accepted starting 170 before them at Gate A, 2026-11-29)

## References

- `specs/170-option-contract-analytics/design-proposal.md` (approved at Gate A on 2026-11-29)
- `specs/169-options-analytics/design-proposal.md` sections 3, 5.1–5.5, 5.7, 8, 9, 10 (formulas and rules)
- `docs/option-comparison-answers.md` (Feature 168: fees, freshness rule, card pattern, wording ban)
- `docs/domain-glossary.md` terms used: option market terms, theoretical value, implied volatility, historical
  volatility, Greeks, price basis, effective leverage (new terms added by this feature)
- `docs/tsetmc-webservice-datasource.md` (instrument-state sync, adjusted prices)
- Data model: `FinancialIngestionDbContext` — `OptionContracts`, `OptionOrderBookLevels`, `DailyInstrumentTrades`,
  `InstrumentTradingStates`, `RiskFreeRates`, `PriceAdjustmentEvents` (read only; no change)
- Code: `Domain/Financial/Options/Pricing/*`, `Application/FinancialData/Options/*`,
  `Application/FinancialData/MarketPrices/AdjustedPriceContracts.cs`, `Application/AI/Orchestration/OptionComparison/*`,
  `API/Controllers/MarketOptionsController.cs`, `src/frontend/src/components/app/option-comparison-card.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an investor looking at a listed option,
I want the theoretical value, volatility, Greeks and value breakdown of one contract, and the volatility of its
underlying, computed from market data,
so that I can judge the contract's price and risk myself without anyone recommending a trade.

## Business Context

Feature 168 compares the options of one share by cost and yield. It does not say how a contract's price relates to a
model value, how sensitive the contract is to the share price, time and volatility, or how volatile the share has
been. These are the standard measures option traders use. All figures are deterministic backend calculations; the
language model only routes the question.

## Scope

- Market price basis rule and a per-contract calculator in the Domain, the single owner of per-contract figures
  (reused by Features 171 and 172).
- A reader of the stored trading state (price band and status) of an instrument for a date.
- Use cases and API routes for one contract, one chain (one expiry and side) and the volatility of one underlying.
- Chat capabilities `option_contract_analysis` and `option_volatility`, each behind its own switch, with cards on the
  web and `/m`, Telegram and text-fallback composers, billing and availability.
- Feature 168's column «اهرم» renamed «اهرم ساده».

## Out Of Scope

- Scenarios (Feature 171), screening, IV history and IV rank (Feature 172).
- Greeks or effective leverage inside the Feature 168 card (OQ-207: no).
- Risk-neutral probability N(d2) (OQ-194), writer margin (OQ-201), LLM-written explanations (OQ-198), answer image
  share, dividends in the model (contracts are adjusted, OQ-189).

## Functional Requirements

1. **Price basis** (169 §5.3, OQ-192): mid = (bid₁ + ask₁) ÷ 2 when both level-1 sides exist, the order book is current
   under Feature 168's freshness rule and (ask₁ − bid₁) ÷ mid ≤ 10%; otherwise the last trade price when the contract
   traded on the underlying's trading date; otherwise no market price. The basis and its reason are part of the
   result.
2. **Contract figures**, for S = the underlying's latest price, T = calendar days to expiry ÷ 365, r = ln(1 + rate in
   force on the underlying's trading date), q = 0:
   - theoretical value (BSM with σ = HV90; if HV90 is missing, the longest complete window, named) and the difference
     (theoretical − market) ÷ market;
   - IV at the price basis, and IV at bid₁ and ask₁ when both exist (range); IV at the no-arbitrage floor is shown as
     the solver's lower bound (1%), as Feature 168 does; no solution → no figure with the solver's reason;
   - Δ Γ Θ ν ρ per share (units of 169 §5.2) and per contract (× contract size);
   - intrinsic value; time value at market and at theoretical value;
   - break-even at expiry with Feature 168's fees and its distance from S;
   - simple leverage S ÷ P and effective leverage Δ × S ÷ P, P = market price basis, else theoretical value (named);
   - moneyness S ÷ K and its label: in, at (within ±2%), out of the money;
   - for a quantity n (1–100,000): position value and Greeks × n contracts.
3. **Volatility of an underlying**: HV 30, 60 and 90 on the adjusted series as of the underlying's trading date, each
   with its flags (window incomplete, limit-hit share, provisional adjustment); ATM IV per listed expiry, calls and
   puts separately, from the contract whose strike is nearest to S (no interpolation); the IV basis per row.
4. **Data-quality flags**: underlying or contract halted on the valuation date; status unknown (no state row for the
   date); underlying at its upper or lower price limit; order book not current; one-sided book; spread above 10%;
   contract not traded today; HV window incomplete. Each flag has a Persian text in the card and the text answer.
5. **Inputs shown with every answer**: S and its time, price basis, r and its effective date, HV window used, model
   name and version.
6. **Chat**:
   - `option_contract_analysis`: a contract symbol with analysis words — «تحلیل ضمخا۹۰۲۱»، «ارزش نظری ضمخا۹۰۲۱»،
     «دلتای ضمخا۹۰۲۱»، «یونانی‌های ضمخا۹۰۲۱»، «نوسان ضمنی ضمخا۹۰۲۱»; optional quantity («۵ قرارداد»).
   - `option_volatility`: «نوسان ضمنی و تاریخی اخابر»، «نوسان اخابر»، «نوسان تاریخی اخابر».
   - Deterministic intent rules run before Feature 168's rules for these wordings; a bare contract symbol with option
     words («اختیار خرید ضمخا9021») stays with Feature 168.
   - Advice wording («بخرم»، «توصیه») keeps its current route, as in Feature 168.
   - A follow-up such as «دلتاش چقدره؟» or «نوسانش؟» after an answer about a contract or underlying uses the
     contract or underlying kept in the conversation task state.
   - Unknown symbol, a contract that is not a listed option, an expired contract, or no underlying price → one
     sentence each, not charged.
7. **Billing** (OQ-196): one credit per answer that produced figures, per capability.
8. **Switches**: `OptionAnalytics:ContractAnalysisEnabled` and `OptionAnalytics:VolatilityEnabled`, default off; while
   off the capability is not offered (availability endpoint) and its questions keep their current route.

## Data / Schema

No new table, column or migration. Reads `FinancialIngestionDbContext`: `OptionContracts`, `OptionOrderBookLevels`,
`DailyInstrumentTrades`, `InstrumentTradingStates`, `RiskFreeRates`, `PriceAdjustmentEvents` (via
`IAdjustedPriceService`).

## API (if any)

`MarketOptionsController`, policy `MarketSummaryRead`. Payloads versioned (`version: 1`).

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/market/options/contracts/{symbol}/analytics` | `quantity` 1–100,000 (default 1) | contract analytics | 404 unknown contract; 409 no underlying price; 422 bad quantity; 503 switch off |
| GET | `/api/v1/market/options/analytics` | `underlying`, `expiry` (optional, nearest), `side` (`call`/`put`, default call) | analytics rows of one chain | same errors; one underlying |
| GET | `/api/v1/market/options/volatility` | `underlying` | HV 30/60/90 and ATM IV per expiry | same errors |

Every figure that cannot be computed is `null` with a reason code, never 0.

## AI Query Path (if any)

V2 path: deterministic intent rules in the dialogue gate → gate-routed capabilities `option_contract_analysis` and
`option_volatility` → executors (no model call) → payload `OptionAnalytics` (kinds `ContractAnalysis`, `Volatility`;
`Scenario` and `Screen` reserved) persisted on the message. Free text the rules miss may reach these capabilities through
`HybridCapabilityInterpreter`; slots are validated before the executor runs.

## UI (if any)

- **Contract analysis card** (`src/frontend/src/components/app/`): header (symbol, call or put, strike, expiry and
  days, S with time); value block (market price and basis, theoretical, difference); tiles (intrinsic, time value,
  break-even and distance, simple and effective leverage); volatility row (IV or IV range, HV 30/60/90); Greeks grid
  with units, per share and per contract; flags; inputs line; fixed disclaimer.
- **Volatility card**: HV 30/60/90 and ATM IV per expiry as a small bar chart (recharts via `components/ui/chart.tsx`)
  with the same numbers as a list and a screen-reader summary.
- Both cards: container queries, no sideways scroll at any width, compact in `/m`, labels from one Persian wording
  module per card, colour never the only cue, both themes.
- **Telegram and text fallback**: deterministic Persian text with the main figures and flags.
- **Feature 168 card**: column label «اهرم» → «اهرم ساده» (web wording module and backend text composer).

## Non-Functional Requirements

- Deterministic: same inputs → same outputs; no clock or randomness inside Domain code (valuation instant is an
  input); figures rounded once at the payload boundary with documented decimals.
- No AI package referenced by the Domain or the analytics use cases (architecture test).
- A contract answer reads one chain and one adjusted series (bounded: ≤ 120 trading days); no provider call on the
  answer path.
- Logs: capability, symbol, basis, flags and duration; no personal data.
- Wording: «بهترین»، «مناسب»، «پیشنهاد»، «فرصت» absent from both wording modules (test).

## Acceptance Criteria

- [x] AC-01: A contract with a current two-sided book within 10% shows mid basis, theoretical value, difference %, IV
  at mid with a bid–ask IV range, HV 30/60/90, the five Greeks per share and per contract, intrinsic, time value,
  break-even with fees and its distance, simple and effective leverage, moneyness, and the inputs line.
- [x] AC-02: Price basis: spread above 10% or one side → last trade today; no trade today → no market figure, with
  the reason; IV not shown without a solution, with the solver's reason; theoretical value still shown.
- [x] AC-03: Kernel accuracy is unchanged: Feature 169's reference tests (Hull values, finite differences, IV round
  trip) still pass, and the calculator's figures for a reference contract match a hand-computed fixture within 1e-4
  (price) and 1e-3 (Greeks).
- [x] AC-04: Halted, status-unknown, band-limited, stale-book, one-sided, wide-spread and not-traded cases each show
  their flag in the card and in the text.
- [x] AC-05: The volatility answer shows HV 30/60/90 with flags and ATM IV per listed expiry for calls and puts; a
  short history shows only the complete windows.
- [x] AC-06: The same inputs give the same output (repeated-run test); no model call produces a figure.
- [x] AC-07: The example questions of requirement 6 reach the right capability; «اختیار خرید ضمخا9021» still reaches
  Feature 168; follow-ups use the task state; each capability is hidden while its switch is off.
- [x] AC-08: One credit is charged per answer with figures; unknown or unsupported cases are not charged.
- [x] AC-09: The three API routes return the documented payloads and errors.
- [x] AC-10: No card scrolls sideways at 320, 360, 390 and 1280 px in both themes; text contrast ≥ 4.5:1; the chart
  has a text alternative; banned words absent.
- [x] AC-11: Feature 168's answers are unchanged apart from the «اهرم ساده» label.
- [ ] AC-12 (owner, production): with the instrument-state sync on (OQ-208) and the switches on, «تحلیل ضمخا۹۰۲۱»
  and «نوسان ضمنی و تاریخی اخابر» return cards whose market figures match the option chain endpoint at the same moment.

## Assumptions

- HV 30/60/90 is available for 30 of 31 underlyings (production coverage 2026-11-29); تابان has HV30 only.
- The instrument-state sync is turned on in production before the switches (OQ-208, answered).
- The theoretical value uses HV90 as σ (169 §5.1 with HV as the volatility input); IV is a separate, market-implied
  figure. If the owner prefers another σ for the theoretical value, that is a design change.
- Contract size from `OptionContracts.ContractSize`; fees from `OptionAnswersOptions` (shared with Feature 168).
- Decisions taken during implementation (2026-11-29), within the approved design:
  - The Greeks use the IV at the price basis when it is solved, otherwise the model σ (HV90 or the longest window);
    the answer names the volatility used.
  - The contract lookup returns unexpired contracts only, so an expired contract answers as unknown
    (`UnknownContract`); `ContractExpired` stays for a contract that expires while it is being read.
  - A volatility question matches only an underlying that has listed options; any other symbol keeps its route.
  - The last trade date of a contract is the trading date of its stored latest quote (Feature 167's convention).
  - The volatility chart is HTML bars instead of recharts: same numbers, no sideways scroll at 320 px, hidden from
    screen readers with an `sr-only` summary.
  - «بهترین خرید و فروش» became «سرخط خرید و فروش» in the wording, to keep the banned-word rule.
  - The log line (capability, symbol, basis, flags, correlation id) is written by the V2 workflow; the Application
    layer has no logger. Duration is not logged (deviation from the non-functional requirement).
