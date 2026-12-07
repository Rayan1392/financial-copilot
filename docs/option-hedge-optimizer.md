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
rules of B.4.7. CP-SAT (Google OR-Tools) is a test oracle only (`tests/FinancialCopilot.SolverOracleTests`); whether
production keeps the custom solver is the open S1/S2 decision recorded in `verification.md` (OQ-412).

One request budget covers item building, bounds and search, in this order (B.4.5): maximum protection of every expiry,
zero loss, the user's budget and loss limit, then the frontier of the open expiry and of the others. When the guard
fires or the nodes are spent, the remaining work is reported as not determined.

## Switches and settings

| Setting | Default | Meaning |
|---|---|---|
| `OptionAnalytics:HedgeEnabled` (`OPTION_ANALYTICS_HEDGE_ENABLED`) | `false` | Chat capability `option_hedge`, the POST route (503 when off) and the «پوشش ریسک X» menu item |
| `OptionHedge:RequestNodeBudget` | 200,000 | Nodes shared by every problem of one request |
| `OptionHedge:MaxSearchNodes` | 20,000 | Cap of one problem |
| `OptionHedge:RequestTimeBudgetMilliseconds` | 250 | Wall-clock guard of one request |
| `OptionHedge:PositionLimitContracts` | empty | Aggregate limit per put across its book levels (OQ-407); empty = not checked |

The menu item also needs the listed-options lookup of Feature 168 (`OptionAnswers:Enabled`).

## Billing

One credit (`OptionHedgeAnswered`) when some expiry has a maximum-protection hedge with contracts, `Optimal` or
`WithinGap`. Questions, no-data answers and answers without any contract are free.

## Operations

- Log line per API request: `Hedge plan computed: {Expiries} expiries, {Items} items, {Nodes} nodes, guard
  {GuardFired}, emptiness {Emptiness}, {Duration} ms`. A rising share of `guard True` means chains outgrow the budget.
- Benchmarks: `dotnet run -c Release --project tests/FinancialCopilot.Benchmarks -- p95 [snapshot.json]`; the snapshot
  comes from `tests/FinancialCopilot.Benchmarks/Hedging/export-snapshot.sql` (read-only, market data only).
