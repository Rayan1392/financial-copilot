# User Story: hedge answer separates protection from cost, shows fair price and lost upside, clearer terms

## Feature Folder   `188-protective-put-planner/changes/hedge-cost-and-wording`
## Layers / Area    backend · frontend · AI · Options
## Priority         P2
## Complexity       M
## Depends On       188 changes investor-centric-hedge-answer, hedge-answer-clarity, hedge-targets (all released)
## References       design-proposal.md in this folder; specs/open-questions.md OQ-402, OQ-428–431, OQ-443, OQ-539–540;
                    src/backend/FinancialCopilot.Domain/Financial/Options/Hedging/HedgeAssessment.cs, HedgePresentation.cs;
                    src/backend/FinancialCopilot.Domain/Financial/Options/Pricing/BlackScholesMerton.cs;
                    src/backend/FinancialCopilot.Application/FinancialData/Options/Hedging/{ProtectivePutHedgeUseCase,OptionHedgeInsightMapper,OptionHedgeContracts}.cs;
                    src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeTextComposer.cs;
                    src/frontend/src/components/app/option-hedge-insight.tsx, option-hedge-card.tsx;
                    src/frontend/src/lib/chat/option-hedge-insight.ts, option-hedge.ts; src/frontend/src/lib/hedge-guide/content.ts

## Story

As an investor asking Sapio to hedge a holding with puts, I want to see separately how strongly the hedge protects me and
how much it costs, whether the puts are priced fairly for this asset's volatility, whether the hedge gives up my upside,
and plain words for breakeven, annual cost and buyable contracts, so that I do not read a strong but costly hedge as a
weak one, or a breakeven as a profit.

## Scope

1. Verdict «قدرت پوشش» from G1 coverage, G2 floor and G4 stress effect only; G3 becomes «هزینهٔ پوشش: معقول / بالا»
   (OQ-539). Main plan and default expiry rules use the new verdict; thresholds unchanged and configurable.
2. Fair-price ratio of the plan's puts: market ask ÷ BSM put value at HV90 and the configured risk-free rate, premium
   weighted over the plan's legs; shown as a reference line, never a price to trade at (OQ-540). Missing HV90 or rate →
   no line.
3. Upward breakeven of the whole position at expiry, and «price locked» when the effective floor ≥ 97% of today's price
   (OQ-541), with the sentence of design D3.
4. Wording: breakeven sentence (D4), «معادل سالانه» label with the rolling explanation on first use, row status
   «قابل خرید (N قرارداد)» (OQ-542), hedge guide updated.
5. 14-day rule rationale recorded in the 188 design (no behaviour change).

## Out of Scope

Optimizer, solver, goldens G1–G11, over-hedging (OQ-402), expiry ranking (OQ-443), volatility-scaled threshold, billing,
Telegram gateway, migrations.

## Acceptance Criteria

- [ ] AC-1 A hedge failing only G3 reads «قدرت پوشش: مؤثر» and «هزینهٔ پوشش: بالا (معادل سالانه W٪، آستانه ۳۰٪)» in the
      card and the text answer; the اهرم fixture (17,100 units, 30 Dey) gives that result.
- [ ] AC-2 A hedge failing G1, G2 or G4 keeps «محدود» / «مؤثر نیست» by the existing rules without G3; a hedge whose
      only failure was G3 is now «مؤثر», and may become the main plan / default expiry by the existing rules.
- [ ] AC-3 With HV90 and the rate, the fair-price line shows the ratio as «حدود X٪ بالاتر/پایین‌تر از ارزش نظری با
      نوسان ۹۰روزه Y٪»; within ±5% it reads «نزدیک ارزش نظری»; without inputs, no line and no error.
- [ ] AC-4 For a plan with floor ≥ 97% of today the locked-price sentence names the hedged loss, the upward breakeven
      price and percent and the expiry date; for an out-of-the-money plan it does not appear and the upward breakeven
      is only in «جزئیات محاسبه».
- [ ] AC-5 Upward breakeven: P&L of shares + puts at that price at expiry is 0 within 1 rial (exact unit test).
- [ ] AC-6 No hedge answer, card or guide text contains «سود می‌دهد» for the breakeven, «هزینهٔ سالانه» without
      «معادل», or «قابل اجرا» on a contract row.
- [ ] AC-7 Saved answers without the new fields render as before (old verdict, no new lines).
- [ ] AC-8 Engine goldens, property tests and every existing money figure are unchanged; text answer ≤ 14 lines.

## Assumptions

- The «fair» value uses the same BSM, HV90 window and rate source as the 171 scenario estimate in the use case.
- «Locked price» (D3, OQ-541) uses the exercise floor K·(1 − exercise fee − tax) before the premium, not the answer's «کف قیمت مؤثر» (which is net of the premium and stays below today for in-the-money puts). Found during implementation.
- Payload: for new answers `verdict` carries the protection verdict and a new `costLevel` carries G3; old saved answers
  have no `costLevel` and are shown with their stored combined verdict (simpler than the one-release dual field in the
  design's compatibility note).
