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

## Out of scope

- F188 hedge optimizer and its contract table (backlog row).
- Leverage, time value, implied volatility display.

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
- [ ] AC-8 Existing 168/171 tests green; no failure outside `specs/test-baseline.md`.

## Assumptions

- The bound uses the same underlying price as the rest of the comparison (last price of the trading date).
- An implausible order is real in the book; it is labelled, never hidden without a trace.
