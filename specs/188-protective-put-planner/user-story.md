# User Story: Protective Put Hedge Optimizer and Underlyings With Options («پوشش ریسک سهم با اختیار فروش»)

## Feature Folder

`188-protective-put-planner`

## Layers / Area

Layers: backend | frontend | telegram-gateway (text only). No database change.
Area: FinancialData | AI | Billing

## Priority

P1

## Complexity

L (part A: S; part B: L+)

## Depends On

`167`, `168`, `169`, `170`, `171`, `172`, `173`, `183` (all released; switches as in production).

## References

- `specs/188-protective-put-planner/design-proposal.md` (Gate A approved: part A 2026-12-06, part B revision 5
  2026-12-07). **The design proposal is the single source of the formulas, solver rules, statuses and golden values;
  this story points to its sections and does not restate them.**
- `docs/option-comparison-answers.md` (fees, fill, freshness, put effective sale price, wording ban),
  `docs/option-contract-analytics.md`, `docs/domain-glossary.md` (option market terms; new terms in task 9.1)
- Code: `Application/FinancialData/Options/OptionComparisonPolicy.cs`, `OptionContractTerms.cs`,
  `OptionComparisonContracts.cs` (`IOptionMarketSnapshotReader`), `Domain/Financial/Options/Analytics/OptionScenario.cs`,
  `ContractAnalyticsCalculator.cs` (`OptionTradingCosts`, `ListedOptionTerms`), `Application/AI/Orchestration/OptionAnalytics/*`,
  `API/Controllers/MarketOptionsController.cs`, `src/frontend/src/lib/chat/use-option-underlyings.ts`,
  `src/frontend/src/lib/chat/symbol-prompts.ts`
- Open questions: OQ-401 to OQ-412 in `specs/open-questions.md`
- Golden script: `tests/fixtures/option-hedge/golden-search.py`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an investor who holds a share with listed puts,
I want Sapio to find, from my holding alone, the put contracts and quantities that minimize the worst loss of my whole
holding at expiry, the cheapest way to remove the loss when the market allows, and the cost of each level of
protection in between, for every expiry,
so that I can protect a holding without searching and calculating dozens of contracts myself.

And, as any user, I want to ask which symbols have options (part A).

## Business Context

A user asked (2026-12-06) which put to buy, how many, and at what cost to protect «۳۰۰ میلیون اخابر»; many traders and
fund managers skip hedging because choosing among many puts takes calculation. Sapio already stores every contract,
the five-level book and the fees (167–172). This feature turns that data into exact, certified hedge results, neutral
in wording (OQ-193, OQ-410).

## Scope

Part A (design "Part A"): underlyings list capability, `underlyings?detail=true`, symbol-menu items.
Part B (design B.1–B.11): inputs and units, items from current books, exact solver for P1–P3 with statuses and gaps,
Sampled Pareto Frontier with certification, aggregate position limit, request budget, strategy-position engine
(generalized 171), use case, POST API, chat capability `option_hedge`, web card, Telegram text, billing, benchmarks,
CP-SAT oracle tests, CP-SAT production adapter only if the custom solver fails (OQ-412).

## Out Of Scope

Design "Out Of Scope": delta mode, share sale fees, an official position-limit source, mixed-expiry hedges, collar,
conversion, covered-call screen, several holdings, stored portfolio, fund hedging, proxy hedges, embedded puts,
reminders, refresh button, model-written text.

## Functional Requirements

1. **Part A** exactly as design "Part A" and AC-A01..A05.
2. **Inputs** as design B.1: only underlying and holding required; budget, acceptable loss, horizon optional and never
   asked; amount reading OQ-409; units OQ-403.
3. **Items and eligibility** as B.2; all eligible puts of all expiries evaluated; only current-book ask levels are items.
4. **Objective, signed outcome and display** as B.3.
5. **Problems, arithmetic, bounds, search, gaps, statuses, budget, frontier, ties, empty cases, statements** as B.4.1–B.4.7.
6. **Execution facts and aggregate position limit** as B.5.
7. **Strategy engine** as B.6; Feature 171 behaviour unchanged.
8. **Response** as B.7 (results first, table after; Telegram text).
9. **API and privacy** as B.8.
10. **Ownership** as B.9: fees, fill, freshness and the put effective sale price have one owner each. Because
    `OptionComparisonPolicy` lives in Application and the optimizer in the Domain, the per-share put formulas move to
    one Domain function on `OptionTradingCosts` that `OptionComparisonPolicy` then calls (168 results unchanged), and
    the Application builds the optimizer's items from the book with `OptionComparisonPolicy` rules.
11. **Gate A approval conditions (2026-12-07)**, verified before release:
    1. lexicographic tie-breaking, node-closing rules and equal-objective solutions are tested;
    2. exact rational arithmetic, multiplier breakpoints, integer scaling and overflow safety are tested;
    3. every reported gap is non-negative, conservative and valid over the whole remaining search space;
    4. the request-wide time budget covers all optimization work, including item building, preprocessing and bounds;
    5. all goldens, property tests, CP-SAT oracle comparisons and both benchmarks are executed and their results
       recorded in this folder;
    6. if the custom solver fails correctness or performance, the CP-SAT production adapter is used (no new Gate A).

## Data / Schema

None. Reads `OptionContracts`, `OptionOrderBookLevels`, `TradingInstruments`, `LatestMarketQuotes`,
`InstrumentTradingStates` through existing readers.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/market/options/underlyings?detail=true` | — | rows of part A | plain list unchanged without `detail` |
| POST | `/api/v1/market/options/{underlying}/hedge-plan` | design B.8 body | design B.8 response | no GET; `no-store`; 400 never echoes input; 404, 503 |

## AI Query Path

V2 dialogue gate. `option_underlyings` (free) and `option_hedge` (one credit under B.4.7), switches
`OptionAnswers:UnderlyingsListEnabled` and `OptionAnalytics:HedgeEnabled` (default off). Missing holding → one free
question; unknown symbol, no puts, all-stale books, holding below one contract, every e ≤ 0 → free explanatory answers.
«اختیار فروش X» alone keeps the Feature 168 route.

## UI

Web card `option-hedge-card.tsx` and phone layout (B.7), symbol-menu items (part A), Telegram text composer, guide
link (173). Persian labels in one wording file per side with the banned-word tests.

## Non-Functional Requirements

- Optimizer: deterministic; node budget `OptionHedge:RequestNodeBudget` (200,000), per-problem `MaxSearchNodes`
  (20,000), wall-clock guard `OptionHedge:RequestTimeBudgetMilliseconds` (250) over all optimization work; validated
  options at startup.
- Performance: representative p95 ≤ 300 ms; worst case stops within the guard with honest statuses.
- Logging and metrics: counts, timings, statuses, nodes, guard fired; never user inputs.
- Book reader calls keep the existing timeouts; a timeout gives 503 (API) or the provider-unavailable answer (chat).

## Acceptance Criteria

Part A: AC-A01..AC-A05 of the design (checked here when done).

- [x] AC-A01 … AC-A05 (2026-12-07: `OptionUnderlyings188Tests`, `OptionUnderlyings188E2ETests`, `option-underlyings-card.test.tsx`)

Part B: AC-B01..AC-B17 of the design, plus:

- [x] AC-B01 … AC-B17 (2026-12-07: `OptionHedge188*` unit, property and E2E tests, `option-hedge-card.test.tsx`)
- [x] AC-G1 Tie-breaking and closing-rule tests (requirement 11.1) pass, including equal-objective instances.
- [x] AC-G2 Arithmetic tests (11.2): scaling of every configured rate, `Int128` sums, overflow guard (inputs that would
  overflow are rejected with a validation error, never wrapped), breakpoint values exact.
- [x] AC-G3 Gap tests (11.3): for every stopped search in the property suites, the exhaustive or CP-SAT optimum lies
  within the reported gap.
- [x] AC-G4 Time guard (11.4) measured from the start of item building; a test with a fake clock shows it stops
  preprocessing and bounds as well as branching.
- [~] AC-G5 Verification report `specs/188-protective-put-planner/verification.md` lists golden, property, oracle and
  benchmark results with machine and commit (11.5).
- [~] AC-G6 Solver decision recorded in `verification.md`; if CP-SAT is used in production, the adapter passes the same
  suites (11.6).

## Assumptions

- Contract sizes and strikes are the current stored terms (169 term-change log).
- A production snapshot of option chains (market data only, no user data) can be exported read-only for the
  representative benchmark; the owner runs or approves that read.
- `Google.OrTools` 9.15.6755 (Apache-2.0) is acceptable as a test dependency, and as a production dependency only under
  OQ-412's fallback.
