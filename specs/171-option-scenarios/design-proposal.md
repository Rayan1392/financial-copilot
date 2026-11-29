# Design Proposal: Option Scenarios (Feature 171, options analytics P2)

Status: Gate A: Approved by the owner on 2026-11-29 («Gate A برای 171 تأیید، با پیشنهادهای OQها موافقم»; OQ-209, OQ-210: agent's proposals)

## Feature Folder   `171-option-scenarios`
## Layers / Area    backend, frontend, telegram-gateway (text only) · FinancialData, AI
## Priority         P1
## Complexity       M
## Depends On       169-options-analytics (kernel), 170-option-contract-analytics (price basis, contract calculator, `OptionAnalytics` payload)
## References       `specs/169-options-analytics/design-proposal.md` (sections 3, 5.7, 5.8, 8, 9, 10, 11, 12 — approved at Gate A on 2026-11-29), `specs/170-option-contract-analytics/design-proposal.md`, `docs/option-comparison-answers.md` (fees), `Domain/Financial/Options/Pricing/*`

## Request

Owner, 2026-11-29: «کارهای بخش 4 را انجام بده». Phase P2 of the umbrella design: profit and loss of a position when
the underlying price, the date and volatility change, before and at expiry — «اگر اخابر ۱۰٪ بالا برود ضمخا۹۰۲۱ چقدر
سود می‌دهد؟»، «سود و زیان ضمخا۹۰۲۱ در سررسید».

## 1. Why it depends on 170

The umbrella design lists P2 as independent of P3 and dependent on P0 only. In practice a scenario needs the entry
price (the market price basis) and the contract resolution and flags that 170 builds, and it shares the
`OptionAnalytics` payload. Building those once in 170 keeps one owner for per-contract figures. P2 therefore follows
P1; it stays independent of P3 (172).

## 2. Scope

1. **Scenario grid** (Domain, pure, `ScenarioGrid` and `OptionPayoff` in the kernel folder):
   - Position (OQ-200, answered): one long or short call or put, or a covered call (long share + short call);
     quantity 1–100,000 contracts.
   - Underlying change x: default −30% … +30% in 5% steps (13 points); caps ±50%, ≤ 21 points.
   - Valuation dates: today, +7 days, +14 days, expiry by default; caps ≤ 5 dates, on or before expiry; calendar
     days (no holiday calendar, G13).
   - Volatility shift Δσ ∈ {−10, 0, +10} points by default; caps ≤ 5 values; σ floored at 1%.
   - Value at each node by full BSM revaluation (not a Greek approximation); the expiry column is the payoff.
   - σ at today = the contract's IV at its price basis when solvable, else HV90 (the answer names which).
2. **P&L** per node = (value − entry price) × contract size × quantity × sign − fees: trade fee in and out; at expiry
   the exercise fee and, when a share is delivered, the transfer tax (Feature 168 fee options). Entry price = the
   price basis from 170 unless the user gives one («با قیمت ۸۰۰ خریدم»).
3. **Summary figures**: break-even(s) at expiry, maximum loss and gain on the grid, and the minimum number of trading
   days a move needs under the current price band, n = ⌈ln(1 + x) ÷ ln(1 + band)⌉ (169 §3), from the band stored by
   the instrument-state sync; omitted with a reason when the band is unknown.
4. **Use case and API**: `OptionScenarioUseCase`; `POST /api/v1/market/options/scenarios` (read-only, no side
   effects; 422 when a cap is exceeded).
5. **Chat**: capability `option_scenario` behind `OptionAnalytics:ScenarioEnabled` (default off); intent rules for a
   percentage or price move, «در سررسید», a number of days, a volatility change; follow-ups from the task state
   («اگر ۲۰ روز بگذرد؟» after a contract or scenario answer). Slots validated against the caps before running.
6. **Card**: payoff chart (recharts line: P&L against underlying price for each valuation date; markers for today's
   price and break-even), volatility-shift tabs, and a price × date table that becomes per-row cards on narrow
   widths; chart with a screen-reader summary and the table as its text alternative.
7. **Text** (Telegram and fallback): break-even, extremes and a short table of five price points at expiry and today.
8. **Billing**: 1 credit per answer with figures (OQ-196).

## 3. Not in scope

Multi-leg strategies such as spreads and straddles (OQ-200: later), writer margin and capital need (OQ-201),
probability of a move (OQ-194), early exercise (European, OQ-189), dividends before expiry (contracts adjusted),
answer image share.

## 4. Data

No new table and no migration.

## 5. Acceptance criteria (draft; finalised after Gate A)

- AC-01: The scenario answer returns the P&L grid over underlying change, valuation date and volatility shift; the
  expiry column equals the payoff minus fees (umbrella AC-07).
- AC-02: Long and short positions have opposite P&L signs before fees; a covered call combines share and short call.
- AC-03: Fees are applied as in 2.2; the entry price is the price basis or the user's price, and the answer says
  which.
- AC-04: Caps are enforced (API 422; chat asks for a smaller range); defaults apply when the question gives none.
- AC-05: Break-even, grid extremes and days-to-reach are shown; days-to-reach is omitted with a reason when the band
  is unknown.
- AC-06: Same inputs give the same grid; no model call produces a figure; the grid is computed in under 50 ms.
- AC-07: The capability answers the example questions and follow-ups, is hidden while its switch is off, and charges
  one credit only when figures were produced.
- AC-08: The chart has a text alternative; no sideways scroll at 320 px; contrast ≥ 4.5:1; banned words absent.

## 6. Risks

- **Reading P&L as a forecast**: the card states that the grid shows outcomes for assumed moves, not their
  likelihood; no probabilities.
- **Band realism**: a 30% move needs several sessions under a 5% band; days-to-reach makes that visible.
- **Illiquid exits**: the model values a position at theoretical price; the answer notes that a thin book may not
  allow closing at that price.

## 7. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-209 | Default σ for the scenario: the contract's IV or the underlying's HV90? | IV at the price basis when solvable (it is what the market prices), else HV90; the answer names the source and the volatility tabs show ±10 points |
| OQ-210 | Offer the scenario from the contract card (a button), or by typed question only? | Typed question and follow-up only, as for Feature 168 (OQ-185): no extra button |

## 8. Delivery (after Gate A, detailed in `tasks.md` for Gate B)

1. Grid, payoff and P&L in the Domain with unit tests (payoff equality, signs, fees, caps, days-to-reach).
2. Use case, API, integration test.
3. Chat capability, intent rules and follow-ups, payload kind `Scenario`, text composer, billing, E2E tests.
4. Card with chart (Vitest, browser check, both themes).
5. Docs and README index; CHANGELOG line when the switch is turned on.
