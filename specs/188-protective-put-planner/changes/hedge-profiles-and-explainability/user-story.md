# User Story: hedge answer shows objective-labelled profiles, clearer floor wording, implied volatility and longer-expiry facts

## Feature Folder   `188-protective-put-planner/changes/hedge-profiles-and-explainability`
## Layers / Area    backend · frontend · Options
## Priority         P1
## Complexity       M
## Depends On       188 changes investor-centric-hedge-answer, hedge-answer-clarity, hedge-targets, hedge-cost-and-wording (all on develop)
## References       design-proposal.md in this folder; specs/open-questions.md OQ-402, OQ-410, OQ-428–433, OQ-443, OQ-539–542, OQ-617–621;
                    src/backend/FinancialCopilot.Domain/Financial/Options/Hedging/{HedgeAssessment,HedgePresentation}.cs;
                    src/backend/FinancialCopilot.Domain/Financial/Options/Pricing/ImpliedVolatilitySolver.cs;
                    src/backend/FinancialCopilot.Application/FinancialData/Options/Hedging/{OptionHedgeInsightMapper,OptionHedgeContracts}.cs;
                    src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeTextComposer.cs;
                    src/frontend/src/components/app/option-hedge-insight.tsx; src/frontend/src/lib/chat/option-hedge-insight.ts;
                    src/frontend/src/lib/hedge-guide/content.ts

## Story

As an investor asking Sapio to hedge a holding with puts, I want to see, beside the main plan, the plan with the most
protection, a balanced plan and the lowest-cost effective plan of the same expiry, how the floor and my upside really
behave, how the market prices the puts' volatility, and whether a later expiry gives much more time for about the same
cost, so that I can choose by my own preference instead of a hidden one.

## Scope

1. Profiles per expiry from the engine's own candidates (no new solve): maximum protection, balanced (cheapest
   non-dominated plan with ≥ 90% of the maximum stress reduction, OQ-618), cost-efficient (cheapest Effective plan, else
   Limited). Identical profiles are merged. The main plan rule is unchanged (OQ-617).
2. Price-locked sentence names the exercise floor and states that the upside above the upward breakeven has no cap.
3. Implied volatility of the plan's asks beside the 90-day volatility in the fair-price line; time value of the plan.
4. Third cost level «بسیار بالا» above 60% annual equivalent (OQ-619); ordering of plans and expiries unchanged.
5. A fact line naming a later expiry that gives ≥ 50% more days for ≤ 10% more cost-if-unchanged (OQ-620); no ranking.
6. Card: compact profile table (desktop columns, phone stacked); text/Telegram: one line per extra profile.

## Out of Scope

Solver, optimizer and goldens G1–G11; main plan and default expiry rules; cross-expiry combinations; billing; gateway;
migrations; horizon input; overlay P&L chart; phase 0 replay (needs production data, done separately per OQ-621).

## Acceptance Criteria

- [ ] AC-1 The main plan, default expiry and every v2 money figure are unchanged for existing tests and fixtures.
- [ ] AC-2 Every profile shown is a candidate of that expiry, is not NotEffective, and no other non-NotEffective
      candidate has lower-or-equal cost-if-unchanged and higher-or-equal stress reduction with one strict.
- [ ] AC-3 Balanced is the cheapest such candidate with stress reduction ≥ ρ × maximum (ρ = 0.90, configurable);
      cost-efficient is never NotEffective; profiles resolving to one candidate are shown once with all their names.
- [ ] AC-4 The locked sentence appears only when the exercise floor ≥ 97% of today; it states the exercise floor, the
      worst loss, the upward breakeven and that gains above it have no cap; it never calls the effective floor above today.
- [ ] AC-5 With HV90, the rate and a solvable ask, the fair-price line adds «نوسان ضمنی قیمت عرضه Z٪»; without a
      solution the line is as before.
- [ ] AC-6 Annual equivalent > 60% reads «هزینهٔ پوشش: بسیار بالا»; plan order and tiers are unchanged.
- [ ] AC-7 The longer-expiry line appears only under the OQ-620 thresholds, against the main plans of both expiries.
- [ ] AC-8 Saved answers without the new fields render as before; the text answer gains at most three lines.
- [ ] AC-9 A reconstruction of the reviewed اهرم case (39,500 units, طهرم۱۰۴۵) still picks 39 × طهرم۱۰۴۵ as the main plan.

## Assumptions

- Payload stays version 2 with additive fields (deviation from design §8 "v3": no reader needs a version switch).
- Implied volatility of a multi-leg plan = premium-weighted mean of the legs' IVs; null when any leg has no solution.
- Time value per leg = max(0, ask − max(0, strike − today's price)) × shares.
