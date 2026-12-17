# Design proposal — hedge-profiles-and-explainability (Feature 188 change)

Status: Gate A approved by Kamran 2026-12-17 15:57 UTC (thread message «گیت A مورد تایید است»), open questions as proposed (OQ-617–621). Gate B pending.

## Feature Folder   `188-protective-put-planner/changes/hedge-profiles-and-explainability`
## Layers / Area    backend|frontend|telegram-gateway · FinancialData (Options)
## Priority         P1
## Complexity       M (phase 0–1), L with phase 2
## Depends On       188 (rev 5 engine), changes investor-centric-hedge-answer, hedge-answer-clarity, hedge-targets, hedge-cost-and-wording
## References       docs/handoff.md; specs/188-protective-put-planner/**; Domain/Financial/Options/Hedging/{ProtectivePutHedgeOptimizer,HedgeAssessment,HedgePresentation}.cs; Application/AI/Orchestration/OptionAnalytics/OptionHedgeTextComposer.cs; advisor review (project files, options-hedging/advisor-review-2026-12-17/review.md)

## 1. Current state analysis

- **Engine (keep):** per expiry it solves P1 maximum protection, zero-loss minimum cost per baseline, user budget / loss-limit, and a *Sampled Pareto Frontier* = min cash s.t. zero-price loss ≤ p% (p every 1%). Exact integer contracts over all book levels and strikes of one expiry, no over-hedge (OQ-402), fees/exercise/tax included. Custom B&B → CP-SAT service, 2 s cap.
- **Assessment (keep):** cost-if-unchanged, annual equivalent, effective floor, scenarios 10/20/30/50%, verdict G1/G2/G4, cost level G3 (two axes since PR 181), fair-premium ratio (BSM, HV90), upside breakeven, price-locked flag.
- **Presentation (the gap):** `MainPlanOf` = user constraint, else the candidate with the largest stress (30%) reduction in tier 0, else in tier 1. `DisplayExpiryOf` = nearest ≥14 days in the best tier. When no plan is effective at a reasonable cost, which is typical for high-vol underlyings such as اهرم, the main plan is the maximum-protection plan. The alternatives "cheaper" and "stronger" exist but are secondary.

## 2. Problem statement

1. The default plan encodes a hidden preference (maximum protection) whenever costs are high.
2. "Cheaper" is judged by cost-if-unchanged in the card, while the frontier is built on **cash**. For deep ITM puts, cash and economic cost diverge strongly (طهرم۱۰۴۵: cash 18% of value, economic cost 7.1%). The answer does not separate them as decision axes.
3. Expiry choice hides material facts: e.g. 28 Bahman gives +28 days for ≈ +0.3 pt cost-if-unchanged.
4. Wording: «کف … نزدیک یا بالای قیمت امروز» refers to the exercise floor while the card's «کف قیمت مؤثر» is 7% below; «قفل» hides the uncapped upside above the upside breakeven.
5. Fair-value line gives a fragile ratio (1.44–1.88 under ±20% vol) and no implied volatility.

## 3. Accepted recommendations (from the review)

R1 validation replay (§12) · R2 wording fixes (§8) · R3 IV of ask beside HV, time value as its own figure (§7) · R4 three objective-labelled profiles derived from existing candidates (§4, §9) · R5 expiry fact line, no ranking (§5) · R6 marginal explanations from the frontier (§10) · R7 compact comparison table (§11).
Rejected: fixed-weight scoring, cross-expiry legs, fair value as a filter, mandatory horizon/risk questions. Deferred: multi-profile P&L overlay chart, horizon input, IV-based vol model, early-exit (mark-to-market) simulation.

## 4. Proposed architecture

Domain only, in `HedgePresentation` (no solver, no new data source):

```
ExpiryPresentation
  + Profiles: HedgeProfiles { MaximumProtection, Balanced, CostEfficient }   // references into Candidates, may coincide
  + ProfileReasons / Marginals (R6)
HedgeAssessment
  + TimeValueRial, ImpliedVolatility? (R3)
HedgePresentationResult
  + ExpiryFacts: per expiry days, cost-if-unchanged, cost per protected day (R5)
```

`MainPlan` becomes `Profiles.Balanced` only if the owner chooses so (OQ-A). Otherwise it stays as today and profiles are shown beside it. Application maps to payload **v3** (additive fields; v2 readers ignore them). The text composer stays deterministic.

## 5. Optimization / selection model (no weights)

Universe U = assessed engine candidates of one expiry with verdict ≠ NotEffective. Axes: economic cost C = cost-if-unchanged; protection P = stress reduction at the policy drop (30%); cash K is shown, not optimised.

- **Pareto filter:** drop any candidate dominated in (C ↓, P ↑) (ties → lower cash).
- **Maximum protection:** argmax P (today's `Strongest`).
- **Cost-efficient:** argmin C among candidates with verdict Effective (G1, G2, G4 pass), so it always carries meaningful protection; if none, among Limited. Never "no put".
- **Balanced:** the cheapest (min C) candidate with P ≥ ρ·P_max, ρ = 0.90 (OQ-B). Alternative rule (OQ-B'): walk the non-dominated set from cost-efficient upwards while the marginal ratio ΔC / Δ(P·loss at drop) ≤ 1 (one rial of extra cost must remove at least one rial of stress loss).
- Profiles that resolve to the same candidate are merged ("این سه یکی‌اند"). With fewer than two distinct ones the table is not shown.
- Hard constraints are unchanged: executable book levels only, integer contracts, no over-hedge, plausible asks (BUG-143), budget/loss target when given (they still override, as today).

Open risk: the frontier minimises cash, not C, so a candidate with low C but high cash may be missing from U. Phase 0 measures how often this happens on snapshots. If it matters, add a C-frontier as a solver option later (separate Gate).

## 6. Financial calculation requirements

- Time value per leg = ask − max(0, K − S), shown in rial and as % of value; never negative in display (European ITM puts can trade below intrinsic, show 0 and a note).
- Implied volatility of the ask: BSM inversion with the same rate/day convention as F169; null when no root (ask below the European lower bound or above K·e^(−rT)).
- Cost per protected day = cost-if-unchanged ÷ days (fact, not a rank). Annual equivalent label stays «معادل سالانه … برای مقایسه».
- All money stays exact decimal rial. No change to fees, floors or max-loss definitions.

## 7. Data requirements

None new for production. Phase 0 needs replay inputs: the stored answer payload of the reviewed conversation, or a book reconstruction from `BestLimits/{insCode}/20261216` via the existing F199 book probe, plus snapshots from `tests/FinancialCopilot.Benchmarks/Hedging/export-snapshot.sql` (market data only).

## 8. API contract changes

Hedge payload v3, additive: `expiries[].profiles{maximumProtection,balanced,costEfficient}` (candidate ids), `expiries[].marginals`, `plan.timeValueRial`, `plan.impliedVolatility`, `expiryFacts[]`. v2 fields unchanged. No new endpoint.

## 9. UI / UX implications

- Web/PWA card: after the verdict, a compact table of up to 3 columns (cash, cost-if-unchanged, max loss, effective floor, upside breakeven, loss at −10/−20/−30/−50%, gain at +20%, protection, cost level); identical profiles merged; mobile uses horizontal chips per profile instead of columns.
- Telegram/Bale: main plan as today plus one line per distinct other profile.
- Wording, all deterministic and neutral (OQ-410 kept; profile names describe the objective, not a recommendation): «حداکثر محافظت»، «متعادل»، «کم‌هزینه».
- Fixed sentences: exercise-floor line → «قیمت اعمال {K} بالای قیمت امروز است؛ زیر {K} نتیجه در هر قیمتی ثابت است (زیان {L})، سود از {BE} شروع می‌شود و سقف ندارد.»

## 10. Backward compatibility

Saved answers (v1/v2) render as before. With OQ-A = "keep", the default plan and all existing numbers are unchanged; only lines are added. Goldens G1–G11 and property tests unchanged (engine untouched).

## 11. Testing strategy

- Domain unit tests: profile selection on hand-built candidate sets (dominance, merge, ρ boundary, no Effective → Limited fallback, budget/target precedence).
- Replay goldens (phase 0) for the cases in advisor §12 where data exist: اهرم 39,500 and 10,000, وبملت 200,000, deep ITM / ATM / OTM, shallow book, holding < one contract, several expiries, nothing executable.
- IV inversion: round-trip property test; no-root cases.
- Text composer snapshot tests per profile combination; browser test for the card table (desktop + 360 px).
- Independent P&L check (Python oracle, same as golden-search.py) for every replay golden.

## 12. Acceptance criteria (draft)

AC-1 The reviewed اهرم case replays to the same main plan under OQ-A=keep. · AC-2 Every profile shown is non-dominated. · AC-3 Cost-efficient is never NotEffective and never empty when any Effective exists. · AC-4 Identical profiles are shown once. · AC-5 No sentence calls a floor "above today's price" unless the displayed floor is. · AC-6 No «قفل» wording while an upside above the upside breakeven exists, without stating it. · AC-7 IV shown only when the inversion converges. · AC-8 Expiry facts never order expiries by a score. · AC-9 No change in any v2 money figure for existing goldens.

## 13. Implementation phases

| Phase | Kind | Content | Gate |
|---|---|---|---|
| 0 | Essential, no prod change | Replay the reviewed case + §12 scenarios from snapshots; measure how often profiles differ and how often the cash-frontier misses low-C plans; written report | Owner provides data |
| 1 | Essential fix | Wording (exercise floor, locked/upside), time value figure, IV beside HV | Gate A+B |
| 2 | Short-term | Profiles + payload v3 + card table + messenger lines; expiry fact line | Gate A+B, after phase 0 |
| 3 | Advanced (deferred) | Marginal explanations, C-frontier solver option, horizon input, overlay chart | Separate Gate A |

## 14. Risks and trade-offs

More numbers can make the card heavier (mitigated by merging and the existing «جزئیات محاسبه» fold). ρ is a policy constant (configurable, OQ-B). Profiles may look like advice (mitigated by objective names and OQ-410 wording). The frontier is built on cash, see §5.

## 15. Out of scope

Solver changes, cross-expiry combinations, new market data feeds, collars and other strategies, changes to credits.

## 16. Open questions (answered at Gate A, as proposed)

- OQ-617 (was OQ-A): default main plan keeps today's rule; profiles are shown beside it. Revisit after the phase 0 report.
- OQ-618 (OQ-B): Balanced = cheapest non-dominated candidate with stress reduction ≥ 0.90 × the maximum (configurable).
- OQ-619 (OQ-C): third cost level «بسیار بالا» when the annual equivalent > 60% (configurable).
- OQ-620 (OQ-D): expiry fact line shows a later expiry when it gives ≥ 50% more days for ≤ 10% more cost-if-unchanged.
- OQ-621 (OQ-E): phase 0 uses both sources: the stored answer payload and a book-probe reconstruction.
