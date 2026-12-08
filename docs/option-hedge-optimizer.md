# Protective Put Hedge Optimizer (Feature 188, part B)

Given an underlying and a holding, the optimizer finds, per expiry, which listed puts to buy, how many contracts and at
which ask levels, so that the **whole position's maximum loss at expiry** is as small as possible. It measures; it never
recommends one expiry over another and never uses the words «بهترین», «مناسب», «پیشنهاد» or «فرصت». Spec and formulas:
`specs/188-protective-put-planner/` (design B.3–B.8); verification numbers: `verification.md` there.

## Inputs

Only the underlying and the holding are required. Budget, acceptable loss (percent or amount, on today's value or on
the entry price) and horizon are optional and never asked for.

- Chat: «پوشش ریسک اخابر», «۱۰۰ هزار سهم فملی دارم؛ با اختیار فروش جلوی ضرر را بگیرم». A missing holding or an
  ambiguous unit or amount reading gets one free question (B.1, OQ-403, OQ-405). Follow-ups such as «با بودجهٔ ۵ میلیون
  تومان» or «فقط سررسید اسفند» refine the active answer.
- API: `POST /api/v1/market/options/{underlying}/hedge-plan` with `holding` (`shares`, or `amountRial` + `reading`),
  optional `entryPriceRial`, `budgetRial`, `maxLoss`, `expiries`. POST only, so personal values never appear in a URL.
  An invalid body answers 400 with a field code (for example `holding.required`), never with a value. The request
  records redact themselves in `ToString`, so no log (including MVC's trace of action arguments) shows a value.

## Results per expiry

- **Maximum protection** (P1): the lowest achievable maximum loss within the holding (never more contracts than
  ⌊holding ÷ contract size⌋ in total) and the book's ask depth.
- **Zero-loss protection** per baseline (P2): the cheapest hedge whose maximum loss is zero, or, when that is impossible,
  the minimum achievable loss.
- **Budget** and **loss-limit** results when given (P3, P2).
- **Sampled Pareto Frontier** (B.4.6): one point every 1% of today's value; a point is *certified* only when both of its
  solves are `Optimal`. Approximate points carry their gap; undetermined samples are counted, not drawn.
- The required budget of each result is an output. The open expiry (nearest with at least 14 days, else the farthest)
  is shown first; expiries are never ranked against each other.
- Statuses: `optimal`, `within_gap` (with a direction-specific gap), `undetermined`, `infeasible` (only with proof).

## Solver

Pure Domain code in `src/backend/FinancialCopilot.Domain/Financial/Options/Hedging` behind the `IHedgeSolver` port:
an exact branch and bound in `Int128` arithmetic with Dantzig and Lagrangian bounds, reduced-value fixing and the tie
rules of B.4.7.

On production data the custom solver alone fails S1 (`verification.md`), so the owner chose CP-SAT with a 2 s budget
(OQ-412). Google OR-Tools ships glibc-only native code and the API image is Alpine, so CP-SAT runs in a separate
service:

- `src/backend/FinancialCopilot.HedgeSolver`: an ASP.NET service on an Ubuntu (noble) image
  (`docker/hedge-solver.Dockerfile`, compose service `hedge-solver`, internal network only). `POST /v1/hedge-plans`
  takes the whole planning input in the body and returns the plan; `GET /health`. A bulkhead
  (`HedgeSolver:MaxConcurrentPlans`) answers 503 when every slot is busy. It logs counts, nodes, CP-SAT solves and
  duration only, never the holding or the quotes.
- Its solver (`CpSatHedgeSolver`) is a hybrid: each problem first runs the custom branch and bound within
  `HedgeSolver:QuickNodesPerProblem` nodes; if that does not finish, CP-SAT (one worker, fixed seed) solves the same
  integer program with coefficients divided by their gcd (sums above 2^62 keep the custom result). After the optimum
  value is proven, tie rounds fix it and ask CP-SAT for a hedge that wins the B.4.7 tie rules against the incumbent,
  until none exists (`Optimal`); if time runs out first the hedge keeps the optimum value as `WithinGap` with gap 0.
  CP-SAT FEASIBLE becomes `WithinGap` with an outward-rounded bound; UNKNOWN keeps the custom result.
- `src/backend/FinancialCopilot.HedgeSolver.Contracts`: the wire DTOs and mapping. Both sides build the items from the
  same quotes with the same Domain code; the answer carries a SHA-256 fingerprint of each expiry's items and every hedge
  is rebuilt from its counts and checked against the holding and its target, budget or loss limit.
- The API calls it through the `IHedgePlanner` port (`RemoteHedgePlanner`): one POST with a 2,000 ms budget, abandoned
  after the budget plus a 1,000 ms margin. A busy answer, an error, a timeout or a mismatched answer falls back to the
  in-process planner (custom solver, 250 ms guard), so a user always gets an answer; three failures in a row skip the
  service for 30 s. With `OptionHedge:SolverServiceUrl` empty the API plans in process only.

One request budget covers item building, bounds and search, in this order (B.4.5): maximum protection of every expiry,
zero loss, the user's budget and loss limit, then the frontier of the open expiry and of the others. When the guard
fires or the nodes are spent, the remaining work is reported as not determined.

## Investor's answer (payload version 2)

Change `specs/188-protective-put-planner/changes/investor-centric-hedge-answer` adds `insight` to the payload without
changing the engine. For every engine result of an expiry (maximum protection, zero loss, budget, loss limit, frontier
samples), the Domain layer (`Domain/Financial/Options/Hedging/HedgeAssessment.cs`, `HedgePresentation.cs`) computes at
expiry, with `StrategyScenarioCalculator.ProfitLossAtExpiry` and fees:

- cost if the price stays unchanged C₀ (for an in-the-money put less than the cash paid), its share of today's value
  and its annual rate (C₀ / value × 365 / days); cash paid today; covered shares;
- the effective floor per covered share and its ratio to today's price; the breakeven drop;
- the loss without and with the hedge after drops of 10/20/30/50% and the loss reduction R; R(−30%) is the stress
  figure.

Verdict (OQ-428): **effective** when coverage ≥ 50%, floor ≥ 80% of today, annual cost ≤ 30% and R(−30%) ≥ 60%;
**limited** when coverage ≥ 50% and R(−30%) ≥ 30%; otherwise **not effective**, with one reason per failed gate
(`illiquid`, `far_strike`, `expensive`, `weak_effect`) and its figure. The main plan of an expiry is the user's budget or
loss-limit result, else the effective result with the highest R, else the limited one. The expiry shown first is the
nearest with at least 14 days that is effective, else limited (OQ-429). The cost/R chart points are sent only when at
least three results differ by real steps (OQ-430). With an entry price the answer states capital preservation and
today's profit separately; a worst case is stated only for a cover of the whole holding (no zero-price figures in the
answer). The chat text (`OptionHedgeTextComposer`) follows the same order.

## Card (web)

Version-2 payloads render `components/app/option-hedge-insight.tsx` first: verdict and reasons, the plan in one line,
four facts, the drop table, the payoff chart at expiry (`option-hedge-payoff-chart.tsx`, hedged vs unhedged, today /
entry / floor marked), the entry answers, expiry chips with verdicts, and the cost / loss-reduction chart
(`option-hedge-options-chart.tsx`). Everything below (engine results, frontier chart, zero-price worst case, model
scenario, contract table, thresholds, notes) is under the collapsed «جزئیات محاسبه»; answer pictures omit it. Version-1
messages keep the layout below. Browser check: `npm run test:option-hedge-answer-browser`.

Version-1 layout and the details section:

`components/app/option-hedge-card.tsx` shows the header, the expiry summary, the open expiry's results, then the chart
«هزینهٔ بیمه در مقابل حداکثر زیان سرمایه» (`option-hedge-frontier-chart.tsx`, change
`specs/188-protective-put-planner/changes/frontier-chart-redesign`):

- Every drawn point of the open expiry's `sampledFrontier`; x = required budget in toman, y = maximum net loss at
  expiry against today's price in percent of today's value (signed; a gain is below 0). Linear scales from 0 with
  round ticks (`lib/chat/option-hedge-frontier-chart.ts`), axis titles, units and grid lines.
- Certified points solid, approximate points hollow; a dashed line joins them in cost order only. The unhedged loss is a
  diamond at cost 0, pinned to the top edge with an arrow when it is above the scale (OQ-426).
- Hover, focus or tap shows cost, maximum loss in rial and percent (and against the entry price when given), the
  minimum net value at expiry (holding × today's price − loss) and coverage. Click, tap, Enter or a quick-select chip
  shows the point's contract mix in a result block; nothing is selected at first (OQ-427).
- The solver terms (Sampled Pareto Frontier, certification, gaps, undetermined samples, the six listed points with
  marginal cost) are under the collapsible «جزئیات فنی». In an answer picture the chart is static and that section
  is open.
- Browser check: `npm run test:option-hedge-chart-browser` (light/dark, 1280–320 px, answer picture).

## Switches and settings

| Setting | Default | Meaning |
|---|---|---|
| `OptionAnalytics:HedgeEnabled` (`OPTION_ANALYTICS_HEDGE_ENABLED`) | `false` | Chat capability `option_hedge`, the POST route (503 when off) and the «پوشش ریسک X» menu item |
| `OptionHedge:RequestNodeBudget` | 200,000 | Nodes shared by every problem of one request |
| `OptionHedge:MaxSearchNodes` | 20,000 | Cap of one problem |
| `OptionHedge:RequestTimeBudgetMilliseconds` | 250 | Wall-clock guard of one request |
| `OptionHedge:PositionLimitContracts` | empty | Aggregate limit per put across its book levels (OQ-407); empty = not checked |
| `OptionHedge:SolverServiceUrl` (`OPTION_HEDGE_SOLVER_SERVICE_URL`) | `http://hedge-solver:8080` in compose | The solver service; empty = in process only |
| `OptionHedge:SolverServiceTimeBudgetMilliseconds` | 2,000 | Time budget of one plan in the service |
| `OptionHedge:SolverServiceTimeoutMarginMilliseconds` | 1,000 | Transport margin before the call is abandoned |
| `OptionHedge:Effectiveness:MinimumCoverage` | 0.50 | Gate G1: covered share of the holding |
| `OptionHedge:Effectiveness:MinimumFloorRatio` | 0.80 | Gate G2: effective floor ÷ today's price |
| `OptionHedge:Effectiveness:MaximumAnnualCost` | 0.30 | Gate G3: annualised cost if unchanged |
| `OptionHedge:Effectiveness:MinimumStressReduction` | 0.60 | Gate G4: loss reduction in the stress drop |
| `OptionHedge:Effectiveness:LimitedStressReduction` | 0.30 | Lowest stress reduction for «limited» |
| `OptionHedge:Effectiveness:StressDrop` | 0.30 | The stress drop (must be one of `Drops`) |
| `OptionHedge:Effectiveness:Drops` | 0.10, 0.20, 0.30, 0.50 | Drop scenarios of the answer |
| `OptionHedge:Effectiveness:WideSpread` | 0.15 | Spread warning on a plan's contracts |
| `HedgeSolver:MaxConcurrentPlans` (`HEDGE_SOLVER_MAX_CONCURRENT_PLANS`) | 2 in compose | Plans computed at once in the service |
| `HedgeSolver:QuickNodesPerProblem` | 5,000 | Custom solver nodes per problem before CP-SAT |
| `HedgeSolver:CpSat:ProblemTimeLimitMilliseconds` | 300 | Cap of one CP-SAT solve |

The `RequestNodeBudget`, `MaxSearchNodes` and `RequestTimeBudgetMilliseconds` settings apply to the in-process fallback.

The menu item also needs the listed-options lookup of Feature 168 (`OptionAnswers:Enabled`).

## Billing

Three credits (`OptionHedgeAnswered`, `OptionAnalyticsBillingPolicy.HedgeCreditsPerAnswer`; change
`specs/188-protective-put-planner/changes/hedge-beta-launch`, owner 2026-12-08; was one) when some expiry has a
maximum-protection hedge with contracts, `Optimal` or `WithinGap`. Questions, no-data answers and answers without any
contract are free. When the question names a symbol and a holding, the V2 workflow raises the credit hold to three
before the optimizer runs (`HedgeRequiredCredits`), so a user without three credits is stopped before the solver
work; a clarification for a missing holding takes no hold beyond the usual one.

## Chat wording and the hedge form (change hedge-input-form, 2026-12-08)

- Routed to the hedge: a hedge word («پوشش ریسک»، «هج»، «بیمه»), or a put with a protection word and a holding, or a put
  with a buy verb («برای وبملت چه اختیار فروشی بخرم»). «پوشش ریسک» alone gets the free how-to-ask question
  (`OptionHedgeQuestion.Symbol`); the capability's symbol slot is optional for that reason.
- A capability's own question (`OptionHedgeClarification`) is the turn's `clarificationMessage` (BUG-128).
- The web/phone hedge form (`src/frontend/src/components/app/hedge-question-form.tsx`, rules in
  `src/frontend/src/lib/chat/hedge-form.ts`) lists `underlyings?detail=true` rows with puts, reads `lastPrice`/`priceDate`
  from them, and sends «پوشش ریسک N سهم X با اختیار فروش». An amount becomes N = amount / (price × 1.004), rounded down to
  three significant figures (OQ-435). `HedgeInputForm188Tests` pins that the chat reads every sentence the form builds.

## Hedge guide page (change hedge-guide, 2026-12-08)

- Public route `/hedge-guide` (`src/frontend/src/routes/hedge-guide.tsx`), content in `src/frontend/src/lib/hedge-guide/content.ts`.
  Sections `#what`, `#ask`, `#answer`, `#faq`; every answer/form label is imported from `option-hedge-insight.ts` and
  `hedge-form.ts`, so renaming a label renames it in the guide.
- Links: the hedge card footer (`HedgeGuideLink`, `#answer`, OQ-441), under the form's send button (`#ask`), the options
  guide «protective-put» section, `/guide` section «hedge» (`ProductGuideRoutes.Known`), and the text answers
  (`OptionGuideLine.HedgeLine`: the hedge Telegram answer, the unavailable texts and the bare «پوشش ریسک» how-to), built on
  the site of `OptionAnswers:GuideUrl`; no line when that setting is empty.

## Answer clarity (change hedge-answer-clarity, BUG-130, 2026-12-08)

- `HedgePresentationResult.DisplayReason` (insight `displayReason`, `minimumDisplayDays`) says why the default expiry is
  shown; nearer expiries with a plan are listed beside it as facts, never ranked.
- Each plan carries its own `reasons` and `cashBreakdown` (`HedgeAssessor.BreakdownAt`: premium + trade fee − (exercise
  value − exercise fee and tax) = loss if unchanged, at today's price). The web card takes verdict, reasons, facts, table
  and chart from the selected plan; a negative reduction reads «… افزایش زیان».
- Fund underlyings (`underlyingClass` FundUnit) say «واحد صندوق» in the card (`HedgeUnitContext`) and the text.

## Operations

- Log line per API request: `Hedge plan computed: {Expiries} expiries, {Items} items, {Nodes} nodes, guard
  {GuardFired}, emptiness {Emptiness}, {Duration} ms`. A rising share of `guard True` means chains outgrow the budget.
- Solver service log lines: `Hedge plan: … {CpSatSolves} CP-SAT solves …` per plan in `hedge-solver`; in the API,
  `Hedge solver service failed ({Reason})`, `busy` or `skipped: circuit open` mean the in-process fallback answered.
- Deploy: `ops/deploy/prod-deploy.sh` builds and recreates `hedge-solver` after api, worker and frontend are healthy;
  a failed build or an unhealthy solver container is a warning only and never rolls the deploy back.
- Benchmarks: `dotnet run -c Release --project tests/FinancialCopilot.Benchmarks -- p95 [snapshot.json]` (in-process
  solver) or `p95-service [snapshot.json]` (the service's hybrid and budget); the snapshot
  comes from `tests/FinancialCopilot.Benchmarks/Hedging/export-snapshot.sql` (read-only, market data only).

## Budget and maximum-loss target (change hedge-targets, BUG-131, 2026-12-08)

- Chat reading: «N میلیون و M هزار» is one number; a second holding number is asked, never overwritten. A holding with a
  maximum-loss target («حداکثر زیان ۱۰ درصد») routes to the hedge answer without a hedge word when the symbol has listed
  puts; without a symbol, `OptionHedgeQuestion.SymbolForHolding` is asked and the inputs stay in the task state
  (`MetricSet`), so a bare symbol completes the question (`OptionHedgeIntentRules.TryMatchSymbolAnswer`).
- Baseline (OQ-446): entry price when given, else today's price (`OptionHedgeSpec.LossBaselineOrDefault`).
- Domain: `HedgePresentation` builds a `HedgeTargetResult` per expiry from the engine's budget, loss-limit and
  maximum-protection results: `Met` (cheapest target hedge fits the budget, it is the main plan), `MetAboveBudget` (budget
  plan is main, target plan beside it), `Unreachable` (proven, lowest loss shown), `Undetermined`. With a target, the shown
  expiry is the nearest (≥ 14 days) where it is met (`HedgeDisplayReason.NearestMeetingTarget`).
- Payload v2 optional fields: `insight.targets` and `expiries[].target`; text and card show the «هدف شما» block.
