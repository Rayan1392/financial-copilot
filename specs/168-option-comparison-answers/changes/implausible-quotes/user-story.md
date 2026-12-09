# BUG-137 Implausible option quotes are not presented as results

## Feature Folder   `168-option-comparison-answers/changes/implausible-quotes`
## Layers / Area    backend|frontend · FinancialData (options)
## Priority         P1
## Complexity       S
## Depends On       168, 171
## References       `design-proposal.md` (this folder, Option A), `src/backend/FinancialCopilot.Application/FinancialData/Options/OptionComparisonPolicy.cs`, `.../Analytics/OptionScenarioUseCase.cs`, `src/frontend/src/lib/chat/option-comparison.ts`, `src/frontend/src/components/app/option-comparison-card.tsx`

## Story

As an investor comparing option contracts, I want an order whose price can never make sense (a put priced at or
above its strike, a call priced at or above the share) to be recognised as such, so that I am never shown an
effective sale price of −99,503 or a hedge cost of 5983% as if it were a real path.

## Scope

- Plausibility bound per order level: put price ≥ strike, call price ≥ underlying price → implausible (ask and bid).
- `Fill` and `TopVolume` skip implausible levels; new row state `ImplausibleOrder` when only implausible levels exist.
- Scenario entry price (171) uses the same rule.
- Web card and Telegram text: label «قیمت عرضهٔ غیرعادی», grouped with the hidden rows, one footnote line.
- Comparison payload version 3 → 4.
- **Trade fee (owner decision 2026-12-09, «داخل BUG-137»):** option trade fee 0.10% → **0.103%** (buy and sell),
  from the owner's fee file `sapio-option-fees.md` (copied as `references/option-fees-candidate.md`). One config value
  (`OptionAnswers:TradeFeeRate`) feeds the comparison, hedge planner, contract analytics, scenarios and paper practice
  (new trades only: past practice fills keep their stored fee). Exercise 0.05%, transfer tax 0.5% (delivering side,
  shares only) already match the file. Fee lines show three decimals («۰٫۱۰۳٪»).

## Out of scope

- F188 hedge optimizer and its contract table (backlog row).
- Leverage, time value, implied volatility display.
- IFB buy rate 0.102%: we store no TSE/IFB market flag for option contracts, so 0.103% is used for both markets
  (overstates an IFB buyer's fee by 0.001% of the premium). Market-aware rates → backlog + open question.
- The reported IRR 200,000,000 per-component fee cap (unverified in the file; not enforced).

## Acceptance criteria

- [ ] AC-1 اخابر golden: put `طمخا۱۰۴۳`, strike 600, spot 1,673, only ask 100,000 ×3 → state `ImplausibleOrder`, no
  effective sale price, distance, protection cost or highlight; the quoted price 100,000 and volume 3 are kept for display.
- [ ] AC-2 Put, level 1 plausible ×3, level 2 implausible ×7, quantity 5 → `NotFillable`, available 3; quantity 3 →
  `Fillable` at level 1's price.
- [ ] AC-3 Call ask ≥ spot (call view) and call bid ≥ spot (covered-call view) → `ImplausibleOrder`.
- [ ] AC-4 A price exactly at the bound is implausible; one rial below is plausible.
- [ ] AC-5 Highlights and the call discount alert never pick an `ImplausibleOrder` row.
- [ ] AC-6 Scenario entry for a long put whose book has only implausible asks uses the market basis, not `ask_fill`.
- [ ] AC-7 Web card shows «قیمت عرضهٔ غیرعادی» with the quoted price; the row is in the «بدون سفارش‌ها» toggle group; the
  footnote explains the rule. Telegram text does not list such rows as fillable.
- [ ] AC-8 Trade fee 0.00103 by default and in `appsettings.json`; fixture from the fee file (premium 2,000, size 1,000,
  10 contracts → entry fee 20,600 rial) passes through `OptionTradingCosts`; 168 card/Telegram footnote and analytics
  text show «۰٫۱۰۳٪»; golden tests that relied on the old default are updated with the new numbers, not loosened.
- [ ] AC-9 Existing 168/171 tests green; no failure outside `specs/test-baseline.md`.

## Assumptions

- The fee file is marked PendingOfficialVerification; the owner chose to apply it now. The value is configuration, so
  it can be changed back by the server `.env` (`OptionAnswers__TradeFeeRate`) without a code change. If the server
  `.env` already sets that key, it wins over `appsettings.json` and must be updated at deploy.

- The bound uses the same underlying price as the rest of the comparison (last price of the trading date).
- An implausible order is real in the book; it is labelled, never hidden without a trace.
