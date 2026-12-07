# Tasks: Protective Put Hedge Optimizer and Underlyings With Options

Status: Gate A: Approved by Kamran (part A 2026-12-06; part B revision 5 2026-12-07, OQ-412 approved) — Gate B: Approved
by Kamran on 2026-12-07 (decision card «تأیید Gate B، شروع کن»)

## Feature Folder

`188-protective-put-planner`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are released (167–173 and 183).
- [x] Read `user-story.md`, `design-proposal.md` and the references they list.
- [x] No open question blocks this spec (OQ-401–OQ-412 answered or approved; recorded in task 0.1).

Delivery order (OQ-408): **slice 1 = part A** (tasks 0–1), released on its own behind its switch; **slice 2 = part B**
(tasks 2–9). Each slice is one PR into `develop`.

## Implementation Tasks

### 0. Records

- [x] 0.1 Add OQ-401 … OQ-412 to `specs/open-questions.md` with the owner's answers (design "Open Questions").
- [x] 0.2 `specs/README.md` index entry for 188.

### 1. Part A — underlyings with options (slice 1)

- [x] 1.1 `IOptionMarketSnapshotReader.ListUnderlyingSummariesAsync`: per underlying with an unexpired listed
  contract: symbol, share / fund unit (OQ-177 classifier), active calls, active puts, nearest and farthest expiry, put
  OI, puts with an ask in a current book. EF implementation in `EfCoreOptionChainReader.Snapshot`.
- [x] 1.2 `GET underlyings?detail=true` in `MarketOptionsController`; without `detail` the response is unchanged
  (AC-A03 byte-for-byte test).
- [x] 1.3 `OptionUnderlyingsIntentRules` + executor + text composer + card payload; capability `option_underlyings`,
  free; switch `OptionAnswers:UnderlyingsListEnabled` (appsettings, compose, `.env.example`, validation, availability).
- [x] 1.4 Web: list card; symbol menu «اختیار فروش X» for symbols with an unexpired put (extend
  `useHasListedOptions` to the detail rows); «پوشش ریسک X» only when `optionHedge` is available.
- [x] 1.5 Telegram text.
- [x] 1.6 Tests: AC-A01..A05 (unit, controller, chat route with switch on/off, frontend menu).

Slice 1 notes (2026-12-07):

- 1.1 is a separate port `IOptionUnderlyingFactsReader` (implemented by `EfCoreOptionChainReader`) instead of a new member
  of `IOptionMarketSnapshotReader`, so the existing implementations and test fakes of that interface stay unchanged. The
  application (`OptionUnderlyingsUseCase`) owns the class (OQ-177 classifier), the book rule (Feature 168
  `IsOrderBookCurrent`: a stale book gives no «puts with an ask» count) and the order.
- 1.3: the answer travels as `OptionAnalytics` kind `Underlyings` (payload version 6), so the existing option card,
  persistence, history and Telegram plumbing carry it; billing settles as `InformationalReply` (free, OQ-401); a symbol
  without contracts is a no-data answer with the sentence «X اختیار معامله ندارد…» (free, AC-A02). The
  `underlyings?detail=true` rows are market data and do not depend on the chat switch.
- 1.4: «پوشش ریسک X» waits for part B (its availability flag `optionHedge` arrives with slice 2).
- Open questions are OQ-401–OQ-412: Feature 189 took OQ-397–OQ-400 on `develop`, so this feature's numbers moved by one
  (old 400 → 401 … old 411 → 412) in every file of this folder.
- `option_underlyings` is a Feature 189 rewrite target (meaning words «کدام نمادها اختیار معامله دارند»، «نمادهای
  آپشن‌دار»), so paraphrases can reach the fixed wording «نمادهای دارای اختیار فروش».
- 9.3: no CHANGELOG line yet: it is held while `OptionAnswers:UnderlyingsListEnabled` is off, as for earlier option
  features.

### 2. Domain foundations (slice 2)

- [x] 2.1 One owner of the put formulas: `OptionTradingCosts.PutFloor(strike)` = K(1 − f_e − τ) and
  `PutEffectiveSalePrice(strike, ask)`; `OptionComparisonPolicy` put view calls them; all 168 tests unchanged.
- [x] 2.2 `HedgeScale`: integer scaling of rates (≤ 6 decimals, validated), conversion of b_i, k_i, w_i, Q, B, T to
  `long`, sums in `Int128`, overflow guard that rejects (never wraps) inputs beyond range; exact rational type for
  bounds (numerator/denominator in `Int128`, directed `Ceiling`/`Floor`).
- [x] 2.3 `HedgeItem` (contract, level, w, depth u after the aggregate limit, b, k, e) and `HedgeItemSet` with the
  fixed order (e descending, contract symbol, level); aggregate position-limit truncation (design B.5).
- [x] 2.4 `SearchBudget`: node budget shared by the request, per-problem cap, wall-clock guard through an injected
  clock (`TimeProvider`), checked in item building, breakpoint evaluation, bound computation and branching.

### 3. Solver (Domain, pure)

- [x] 3.1 `ContinuousKnapsack` (Dantzig): exact optimum of the single-constraint bounded relaxation for a given
  reduced-value vector, returning value as an exact rational and the fractional item.
- [x] 3.2 P1: one size → greedy; mixed sizes → branch and bound with the Dantzig bound.
- [x] 3.3 Lagrangian bounds UB(λ) (P3) and LB(μ) (P2) with exact breakpoint enumeration at the root and adjacent
  breakpoints at children; infeasible-node tests (design B.4.3).
- [x] 3.4 Branch and bound engine shared by P1 (mixed), P2, P3: box nodes, partition rule including the
  integral-inner-solution split, closing rules 1–4, depth-first order, incumbent handling, tie rules (B.4.7)
  compared lexicographically on exact values.
- [x] 3.5 Direction-specific gaps over all open nodes, statuses `Optimal | WithinGap | Undetermined | Infeasible`,
  P2 feasibility from P1 (B.4.5).
- [x] 3.6 `ProtectivePutHedgeOptimizer`: per expiry P1, zero loss per baseline, budget and loss-limit results, Sampled
  Pareto Frontier with the two-step certification (B.4.6), request-wide allocation order (B.4.5), empty and
  zero-contract cases (B.4.7).
- [x] 3.7 `IHedgeSolver` port in the Domain (P1–P3 contract) so a CP-SAT adapter can replace the custom solver
  without touching callers (OQ-412).

### 4. Strategy engine (generalized 171)

- [x] 4.1 `StrategyPosition` (optional share leg + any number of option legs, one underlying), validation.
- [x] 4.2 `OptionScenarioCalculator` evaluates strategies; `OptionPosition` becomes a factory onto
  `StrategyPosition`; all 171 tests unchanged.
- [x] 4.3 Dates end at the earliest leg expiry; pre-expiry values labelled model values; executable exit only at the
  current bid fill.

### 5. Application

- [x] 5.1 `OptionHedgeOptions` (`HedgeEnabled` under `OptionAnalytics`; `OptionHedge:RequestNodeBudget`,
  `MaxSearchNodes`, `RequestTimeBudgetMilliseconds`, `PositionLimitContracts?`) with validation; appsettings, compose,
  `.env.example`.
- [x] 5.2 `ProtectivePutHedgeUseCase`: snapshot of all expiries, eligibility (trading state), item building with
  `OptionComparisonPolicy` (fill, freshness, fees, share/fund class), optimizer call, contract table rows (status,
  IV ÷ HV90, IV percentile, OI, spread), scenario of a result through the strategy engine.
- [x] 5.3 Input interpretation (B.1): shared amount parser moved from `OptionScreenChat`; units rule; amount reading
  (OQ-409); clarifying questions.
- [x] 5.4 Payload `OptionHedgeAnalysis` (versioned), signed values plus display outcome, statuses, gaps,
  certification flags, execution facts.

### 6. API

- [x] 6.1 `POST /api/v1/market/options/{underlying}/hedge-plan` (B.8): request validation (400 without echo), 404,
  503 on reader timeout, `Cache-Control: no-store`, existing auth and rate limit.
- [x] 6.2 Log test: no request value appears in captured log events.

### 7. Chat, Telegram, billing

- [x] 7.1 `OptionHedgeIntentRules` before the 168 put route (hedge words, holding + put); advice words keep their route;
  follow-ups («با بودجهٔ ۵ میلیون»، «فقط سررسید اسفند»).
- [x] 7.2 Executor `option_hedge`, availability flag `optionHedge`, catalog question «پوشش ریسک ‹نماد›».
- [x] 7.3 Billing `OptionHedgeAnswered` under the B.4.7 credit rule; free questions and empty answers.
- [x] 7.4 Text composer for Telegram and text fallback (B.7 order), statement table of B.4.7, guide line.
- [x] 7.5 Wording file and banned-word tests (backend).

### 8. Web

- [x] 8.1 `option-hedge-card.tsx` (desktop and `/m`): header, expiry summary, open expiry results, frontier chart
  (certified solid, approximate hollow), result scenario, contract table after results (30 rows, «نمایش بیشتر»),
  notes; statement table of B.4.7.
- [x] 8.2 `src/frontend/src/lib/chat/option-hedge.ts` labels with banned-word test; card tests (results before table,
  sign display, statuses, zero-contract cases).

### 9. Docs and records

- [x] 9.1 `docs/option-hedge-optimizer.md` (formulas by reference to the design, operations, switches, metrics);
  glossary terms: hedge, net floor, maximum protection, zero-loss protection, Sampled Pareto Frontier, certified point.
- [~] 9.2 `/options-guide` section «پوشش ریسک با اختیار فروش» (owner reviews the market-rule sentences, OQ-225).
- [~] 9.3 CHANGELOG `[Unreleased]` Persian line per slice (held while the switch is off, as for earlier option features).

Slice 2 notes (2026-12-07):

- 3.3: the root multiplier is found by bisection on the subgradient's sign over a 2^20 grid instead of exact breakpoint
  enumeration; bounds stay exact for each multiplier (weak duality), so only their tightness differs. Children try up
  to four adjacent multipliers. Reduced-value fixing (a consequence of closing rule 2) shrinks boxes. Reduced values
  and orders by multiplier are cached per item list and shared by the solves of one request.
- 3.6: after the guard fires or the nodes are spent, remaining frontier samples are counted as undetermined without
  building a problem, so the request stops within its guard (before: about 345 ms in the worst case).
- 4.2: the 171 calculator is kept; `StrategyPosition` evaluates the hedge scenario and equivalence tests tie the two.
- 5.2: the contract table omits the IV percentile (Feature 172's series is per underlying, not per put); the hedge
  scenario uses HV90.
- 6.2: the log test found MVC's trace log printing the hedge body; the request and query records redact `ToString`.
- 7.1/8: the «پوشش ریسک X» menu item relies on the listed-options lookup, so it shows only when `OptionAnswers:Enabled`
  is on as well.
- 9.2: the guide section «پوشش ریسک با اختیار فروش» is written; the owner reviews its market-rule sentence (OQ-225).
- 9.3: no CHANGELOG line while `OptionAnalytics:HedgeEnabled` is off, as for earlier option features.
- T5/S1/S2: benchmarks project, synthetic stand-in and worst case done (`verification.md`); the representative run on
  the production snapshot and the S1/S2 decision wait for the owner.

## Tests

- [x] T1 Goldens G1–G11 to the rial (`OptionHedge188GoldenTests`); the script in `tests/fixtures/option-hedge/` is the
  reference.
- [x] T2 Property tests 1–13 of design B.11 with seeded generators (no new library); seeds printed on failure;
  ≥ 2,000 cases per property in CI.
- [x] T3 Gate A conditions: tie and closing-rule tests (AC-G1), arithmetic and overflow tests (AC-G2), gap validity
  (AC-G3), fake-clock budget tests covering preprocessing and bounds (AC-G4).
- [x] T4 New test project `tests/FinancialCopilot.SolverOracleTests` with `Google.OrTools` 9.15.6755 (CP-SAT, one
  worker, fixed seed): oracle comparisons on generated chains up to 60 puts × 5 levels, mixed sizes (property 13).
  Kept out of the API image.
- [~] T5 Benchmarks project `tests/FinancialCopilot.Benchmarks` (BenchmarkDotNet): representative (production chain
  snapshot, market data only, exported read-only with the owner's approval) and worst case (B.11). A CI guard test
  asserts the worst case stops within the guard with honest statuses.
- [x] T6 171 regression suite unchanged; 168 suite unchanged after task 2.1.
- [x] T7 Architecture test: optimizer and strategy types in the Domain have no Application, Infrastructure or OR-Tools
  reference; OR-Tools referenced only by the oracle project (or the adapter, if OQ-412's fallback is used).
- [x] T8 Integration: POST route, log test, chat end-to-end with switch on and off, billing.
- [x] T9 Frontend: Vitest card and menu tests; `npm run lint`, `test`, `build`, `typecheck`.

## Solver decision gate (OQ-412)

- [~] S1 After T1–T5: if every correctness property passes and the representative p95 ≤ 300 ms, keep the custom solver.
- [~] S2 Otherwise implement `CpSatHedgeSolver` (Infrastructure adapter of `IHedgeSolver`, integer model from the
  scaled items, one worker, fixed seed, status mapping `OPTIMAL→Optimal`, `FEASIBLE→WithinGap` with the solver's best
  bound as the gap, `INFEASIBLE→Infeasible`, `UNKNOWN→Undetermined`, time limit from the request budget), run the same
  suites against it, and switch production to it. No new Gate A.
- [x] S3 Record the decision and the numbers in `verification.md`.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
  `specs/test-baseline.md`.
- [ ] Oracle project and benchmarks run; results and machine recorded in `verification.md`.
- [ ] Frontend: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond the
  baseline.
- [ ] All acceptance criteria in `user-story.md` checked (AC-A, AC-B, AC-G).
- [ ] Docs updated (task 9); CHANGELOG line per slice.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.

## Risks For The Plan

- Representative benchmark needs a production read of market data (T5); until the owner runs it, a synthetic
  "representative" profile built from the 31 underlyings' public chain sizes stands in, and the report says so.
- The CP-SAT native runtime on the owner's Windows machine and in CI Linux: pinned version with both runtimes.
- Generalizing 171 (task 4) touches a released calculator: done first in slice 2, behind the unchanged 171 suite.
