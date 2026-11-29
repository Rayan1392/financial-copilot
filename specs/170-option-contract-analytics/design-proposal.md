# Design Proposal: Option Contract Analytics (Feature 170, options analytics P1)

Status: Gate A: Approved by the owner on 2026-11-29 («Gate A برای 170 تأیید، با پیشنهادهای OQها موافقم»): OQ-207 and OQ-208 answered with the agent's proposals; starting before Feature 169's task 2.5 accepted.

## Feature Folder   `170-option-contract-analytics`
## Layers / Area    backend, frontend, telegram-gateway (text only) · FinancialData, AI
## Priority         P1
## Complexity       L
## Depends On       169-options-analytics (P0: pricing kernel, adjusted prices, rate history, trading states)
## References       `specs/169-options-analytics/design-proposal.md` (sections 3, 5.1–5.5, 5.7, 8, 9, 10, 11, 12, 13 — the umbrella design approved at Gate A on 2026-11-29), `docs/option-comparison-answers.md`, `docs/domain-glossary.md` (Option Market), `docs/tsetmc-webservice-datasource.md`, `Domain/Financial/Options/Pricing/*`, `Application/FinancialData/Options/*`, `Application/AI/Orchestration/OptionComparison/*`

## Request

Owner, 2026-11-29: «کارهای بخش 4 را انجام بده» — the next phases of the options module. This proposal is phase P1 of
the umbrella design of Feature 169 (OQ-195: one feature per phase, each with its own gates).

P1 lets a user ask about **one contract** or **the volatility of one underlying** and get deterministic figures:
theoretical value and its difference from the market, implied and historical volatility, the five Greeks, intrinsic
and time value, break-even and leverage. The language model only routes the question; it computes nothing.

## 1. What exists after Feature 169

| Piece | Where | Used by P1 for |
|---|---|---|
| Black–Scholes–Merton price, Greeks, `Value` | `Domain/Financial/Options/Pricing/BlackScholesMerton.cs` | theoretical value, Δ Γ Θ ν ρ |
| Implied volatility (Newton + bisection, failure reasons) | `ImpliedVolatilitySolver.cs` | IV at mid, bid and ask |
| HV 30/60/90 with flags | `HistoricalVolatility.cs` (`ForStandardWindows`) | volatility block |
| Conventions (T = days ÷ 365, r = ln(1 + rate)) | `PricingConventions.cs`, `PricingInputs.cs` | inputs |
| Rate history | `IRiskFreeRateProvider.GetEffectiveRateAsync` | r and its date |
| Adjusted closes, as of a date | `IAdjustedPriceService.GetDailySeriesAsync` | HV input |
| Chain with level-1 book, OI, last/close | `IOptionChainReader.GetChainAsync` | market data |
| Price band and status rows | `InstrumentTradingStates` (written by the instrument-state sync) | halt and band flags — **no reader yet** |
| Chat pattern | `OptionComparisonIntentRules` → `OptionComparisonCapabilityExecutor`, `OptionComparisonTextComposer`, payload `OptionComparison`, billing `OptionComparisonAnswered` | same shape for the two new capabilities |

Missing for P1: the market **price basis** rule (169 §5.3), effective leverage (§5.7), a trading-state reader, the
use cases, API routes, chat capabilities, cards and text composers.

## 2. Scope

1. **Price basis policy** (Domain, pure): mid when both level-1 sides exist, the book is current (168 freshness rule)
   and the relative spread ≤ 10%; else today's last trade; else none — with the reason (OQ-192, answered).
2. **Contract analytics calculator** (Domain, pure): from contract terms, S, r, HV, price basis and fees →
   theoretical value, difference %, IV (mid; bid–ask range when both exist), Greeks per share and per contract,
   intrinsic, time value (market and theoretical), break-even with fees and its distance, moneyness and label (±2%
   band), simple leverage S ÷ P and effective leverage Ω = Δ × S ÷ P, data-quality flags. **This calculator is the
   single owner of per-contract figures; Features 171 and 172 reuse it.**
3. **Trading-state reader** (`IInstrumentTradingStateReader`): band and status of the underlying and the contract
   for the valuation date; "unknown" when no row exists for that date.
4. **Use cases**: `OptionContractAnalyticsUseCase` (one contract by symbol, quantity 1–100,000),
   `OptionChainAnalyticsUseCase` (one underlying, one expiry, one side), `UnderlyingVolatilityUseCase` (HV 30/60/90
   with flags, ATM IV per expiry for calls and puts, nearest strike, no interpolation).
5. **API** (`MarketOptionsController`, policy `MarketSummaryRead`, versioned payloads; 169 §8):
   `GET contracts/{symbol}/analytics?quantity=`, `GET analytics?underlying=&expiry=&side=`,
   `GET volatility?underlying=`. Errors 404 / 409 / 422 / 503; any figure that cannot be computed is `null` with a
   reason code, never 0.
6. **Chat**: gate-routed capabilities `option_contract_analysis` («تحلیل ضمخا۹۰۲۱»، «ارزش نظری ضمخا۹۰۲۱»،
   «دلتای ضمخا۹۰۲۱») and `option_volatility` («نوسان ضمنی و تاریخی اخابر»), deterministic intent rules first,
   `HybridCapabilityInterpreter` for misses (capability and slots only, validated). Each behind its own switch
   (`OptionAnalytics:ContractAnalysisEnabled`, `OptionAnalytics:VolatilityEnabled`, default off), reported by the
   availability endpoint. Follow-ups keep the last contract or underlying in the conversation task state.
7. **Payload**: one nullable `OptionAnalytics` field on `AssistantMessagePayload`, a versioned body with a kind
   (`ContractAnalysis | Volatility` now; `Scenario` and `Screen` reserved for 171 and 172), persisted like
   `OptionComparison`.
8. **Cards** (web and `/m`, container queries, no sideways scroll, 169 §10): contract analysis card and volatility
   card (small bar chart with the same numbers as text and a screen-reader summary).
9. **Text**: deterministic Persian composers for Telegram and text fallback.
10. **Billing**: 1 credit per answer that produced figures, per capability (OQ-196); not charged otherwise.
11. **Feature 168 wording**: its «اهرم» column becomes «اهرم ساده» so it is not confused with effective leverage
    (169 §5.7, approved). No other change to 168.

## 3. Formulas

All from the approved umbrella design; no new formula:

- BSM, Greeks and their units: 169 §5.1–5.2 (Θ per calendar day, ν and ρ per 1 point).
- Price basis and difference: §5.3. IV: §5.4 (floor and cap give "no solution" with the reason; IV at the floor
  shown as the solver's lower bound, as 168 does since 169).
- HV: §5.5 on the adjusted series as of the underlying's trading date; a window is shown only when complete.
- Intrinsic, time value, break-even with fees, effective leverage, moneyness: §5.7, with Feature 168's fee options.
- q = 0 (no dividend yield): contracts are adjusted by the exchange (OQ-189).

## 4. Iranian market handling (169 §3)

- **Halt**: the underlying or contract halted on the valuation date → figures use the last price and the answer says
  so; status unknown (no state row) → said as well.
- **Band**: the underlying at its upper or lower limit → flag («در صف خرید/فروش»); HV windows carry the share of
  limit-hit days and a note above 20%.
- **One-sided or wide book**: never an invented mid; the basis falls back or there is no market figure.
- **Stale book**: 168 freshness rule; the answer is marked "order book not current".
- **No recommendation**: wording owned by one module per card; «بهترین»، «مناسب»، «پیشنهاد»، «فرصت» banned and
  tested; a fixed disclaimer line.

## 5. Not in scope

Scenarios (171), screening and IV history or IV rank (172), risk-neutral probability N(d2) (OQ-194: no), writer
margin (OQ-201), LLM-written explanations (OQ-198: later), answer image share, Greeks inside the 168 comparison card
(OQ-207).

## 6. Data

No new table and no migration. Reads: contracts and book (167), daily trades and adjusted series (169), trading
states (169), rate history (169).

## 7. Assumptions

- History: the production coverage of 2026-11-29 shows 112–118 stored trading days for 30 of 31 underlyings since
  2026-06-01, so HV 30/60/90 is available for them; تابان (58 days) gets HV30 only.
- The trading-state rows are fresh only when the instrument-state sync runs every session (OQ-208).
- The kernel's reference tests (Hull values, finite differences, IV round trip) from Feature 169 stay the accuracy
  proof; P1 adds tests for the calculator, price basis and flags.

## 8. Acceptance criteria (draft; finalised after Gate A)

- AC-01: For a contract with a current two-sided book the answer shows mid basis, theoretical value, difference %,
  IV at mid with a bid–ask IV range, HV 30/60/90, the five Greeks per share and per contract, intrinsic, time value,
  break-even with fees and its distance, simple and effective leverage, and its inputs (S and time, basis, r and its
  date, HV window, model version) — AC-01, AC-05 and AC-06 of the umbrella design.
- AC-02: Basis rule: both sides within 10% → mid; wider spread or one side → last trade today; neither → no market
  figure, with the reason; no IV is shown without a solution, with the reason.
- AC-03: Halted, band-limited, stale-book and unknown-status cases are stated in the card and in the text.
- AC-04: The volatility answer shows HV 30/60/90 (with flags) and ATM IV per listed expiry for calls and puts.
- AC-05: The same inputs give the same output (repeated-run test); no model call produces a figure.
- AC-06: Both capabilities answer the example questions, are hidden while their switch is off, and charge one credit
  only when figures were produced.
- AC-07: No card scrolls sideways at 320 px; contrast ≥ 4.5:1 in both themes; banned words absent.
- AC-08: Feature 168's answers are unchanged apart from the «اهرم ساده» label.

## 9. Risks

- **Illiquid contracts**: most contracts trade rarely; many answers will have no market basis. Showing theoretical
  value alone, with the reason, is the honest outcome.
- **Advice perception**: "theoretical above market" reads like "cheap"; wording, the disclaimer and tests guard it.
- **Model fit**: bands, queues and no short selling weaken BSM; the card names the model and its assumptions.
- **Dependency**: Feature 169's definition of done is still open (task 2.5 reference fixtures, AC-04). P1 can be
  built on the released kernel and adjusted series; the reference-symbol proof of the adjusted series stays with
  169 (see question for the owner below).

## 10. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-207 | Show Greeks or effective leverage inside the Feature 168 comparison card as well? | No: the 168 table already has ten columns; P1 adds a contract card, and a contract symbol question («تحلیل ضمخا۹۰۲۱») reaches it |
| OQ-208 | Turn on the instrument-state sync on production (`TSETMC_INSTRUMENT_STATE_ENABLED`) so halt and band flags are current? | Yes, before switching P1 on; without a row for the day the answer says "status unknown" |
| — | Start P1 before Feature 169's task 2.5 (reference fixtures) is done? | Yes: P1 depends on the released kernel and adjusted series, not on the fixtures; 169 stays open until AC-04 is proven |

## 11. Delivery (after Gate A, detailed in `tasks.md` for Gate B)

1. Price basis policy and contract calculator (Domain) with unit tests.
2. Trading-state reader, use cases, API routes, integration tests on PostgreSQL.
3. Chat capabilities, payload, text composers, billing, E2E tests; switches off.
4. Cards (Vitest, browser check 320–1280 px, both themes), 168 label change.
5. Docs: `docs/option-contract-analytics.md`, glossary, README index; CHANGELOG line when a switch is turned on.
