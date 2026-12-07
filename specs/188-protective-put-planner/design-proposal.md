# Design Proposal: Protective Put Hedge Optimizer and Underlyings With Options («بهینه‌سازی پوشش ریسک سهم با اختیار فروش»)

Status: Gate A: Approved by Kamran — Part A on 2026-12-06; Part B (revision 5) on 2026-12-07 («Gate A for Feature 188 —
Protective Put Hedge Optimizer, Revision 5, is approved. OQ-412 is approved as proposed.»). Earlier revisions of part B
were returned on 2026-12-06 and 2026-12-07; their review trace is kept below. Implementation follows Gate B.

Source: product plan in the project's shared files (`options-hedging/plan.md`). Phase 1 of that plan: F1 (underlyings with
options), F4 (strategy positions in the scenario engine), F2 (protective put hedge optimizer).

## Feature Folder

`188-protective-put-planner` (number provisional; `specs/` on `develop` b05bc26 ends at 187). User-facing name
«پوشش ریسک سهم».

## Layers / Area

Layers: backend · frontend (chat card, symbol menu) · telegram-gateway (text answer). **No database change.**
Area: FinancialData · AI · Billing

## Priority / Complexity

P1 · part A S (ships first) · part B L+ (optimizer, solver verification).

## Depends On

167 (contracts, book), 168 (fill, fees, freshness, effective sale price, neutral wording, routing), 169/170 (kernel,
HV, IV, price basis, trading state), 171 (scenario calculator), 172 (IV percentile, read only), 173 (guide link),
183 (question catalog)

## Goal

A user (2026-12-06): «اگه ۳۰۰ میلیون اخابر داری تو پرتفو، چقدر اختیار فروشش رو بخری که اگه خود اخابر ریخت ... جلوی ضرر رو
بگیری ... کدوم اختیار فروش رو بخری رو باید ai بگه».

The owner (2026-12-07): a **Protective Put Hedge Optimizer**. Given only an underlying and a holding, Sapio searches
every eligible put, quantity, strike, expiry and executable order-book level, with premiums and fees, and finds the
protective put position that **minimizes the maximum net loss of the whole holding at expiry**, eliminating the loss
when the market allows. Per expiry it reports maximum protection, zero-loss protection (or the minimum achievable
loss), a sampled Pareto frontier of cost against maximum loss, and the **required budget** of each. Budget and an
acceptable loss are optional inputs and never asked; the budget is first of all an output. Expiries are optimized
separately and never ranked against each other.

## Review trace

| Review | # | Owner's requirement | Where |
|---|---|---|---|
| 2026-12-06 | 1 | Full coverage = ⌊Q ÷ z⌋, no over-hedging | B.3 capacity |
| | 2 | Whole-position max loss incl. uncovered shares, premium, fees | B.3 |
| | 3 | Loss from entry and current price; reading of the amount | B.1, B.3 |
| | 4 | Golden incl. 5-million-toman budget ≈ 118.8 M toman | B.10 G2 |
| | 5 | No strike window; evaluate all; 30 rows presentation only | B.2, B.7 |
| | 6 | Strategy engine, independent quantities; BSM not executable; nothing beyond expiry | B.6 |
| | 7 | Ask only when units are genuinely ambiguous | B.1 |
| | 8 | Existing policies; no duplicate calculations | B.9 |
| | 9 | Stale rows never executable | B.2 |
| | 10 | No personal inputs in URL or logs | B.8 |
| 2026-12-07 (a) | 1–12 | Optimizer: required inputs, optional constraints never asked, evaluate everything, minimize whole-position max loss, max protection / zero-loss / Pareto / per expiry, both baselines, budget as output, quantity optimization over book depth, frontier per expiry, results first, minimum loss when zero loss is impossible, determinism and earlier rules | B.1–B.9 |
| 2026-12-07 (b) | 1 | Greedy is exact for P1 only with one contract size; integer optimization and a mixed-size golden otherwise | B.4.3, B.10 G10 |
| | 2 | Proven LP bounds for two constraints; node limit without a feasible answer is never "infeasible" | B.4.3, B.4.5 |
| | 3 | No 4-leg limit; the engine takes every generated leg | B.6, B.10 G11 |
| | 4 | UI separates maximum loss and minimum gain; signed value kept internally | B.3, B.7, B.8 |
| | 5 | 1% frontier named Sampled Pareto Frontier | B.4.6 |
| | 6 | Book fillability separate from full execution (position limit, settlement) | B.5 |
| | 7 | Property tests: mixed sizes, multi-level depth, > 4 legs, no feasible answer before node limit, bound validity | B.11 |
| | 8 | Budget optional input and main output; never forced | B.1, AC-B01 |
| 2026-12-07 (c) | 1 | Branch and bound completeness when the inner solution is integral but infeasible, or feasible without closing the gap | B.4.4 |
| | 2 | Direction-specific gaps; conservative arithmetic; bound validity | B.4.2, B.4.5 |
| | 3 | Only proven-optimal points are certified Pareto-optimal; approximate and undetermined distinguished | B.4.6 |
| | 4 | Position limit on the aggregate quantity of a contract across levels; existing positions not checked | B.5 |
| | 5 | Property test 8: E changes P2 zero-loss, not P1 | B.11 test 8 |
| | 6 | Per-request computation budget; representative and worst-case benchmarks | B.4.5, B.11 |
| | 7 | No credit and no "hedge" for zero contracts; empty chains explicit | B.4.7 |
| | 8 | Statements of zero loss, infeasibility and minimum loss follow certification and settlement assumptions | B.4.7, B.7 |

## What The Code Does Today (discovery)

| Piece | Where | Reuse |
|---|---|---|
| Contracts, five-level book, OI | `OptionContracts`, `OptionOrderBookLevels`, `EfCoreOptionChainReader(.Snapshot)` | Read as is |
| Underlyings with options | `GET /api/v1/market/options/underlyings`; web `useHasListedOptions` | Part A |
| Fill over 5 levels; book freshness | `OptionComparisonPolicy.Fill`, `IsOrderBookCurrent` | Sole owner |
| Fees, share vs fund unit (OQ-177) | `OptionAnswersOptions`, `OptionComparisonPolicy` | Sole owner |
| Put effective sale price K(1 − f_e − τ) − ask(1 + f_t) | `OptionComparisonPolicy.Build` (168 put view) | The per-share value of an item (B.2) |
| IV, HV90, price basis, trading state | `ContractAnalyticsCalculator`, `OptionPriceBasis`, trading-state reader | Table, eligibility |
| Scenario grid, exercise-when-it-pays, fees | `OptionScenarioCalculator`, `OptionPosition` | Generalized (B.6) |
| Amount words | `OptionScreenChat` (~line 206) | Shared parser |
| Request logging | `app.UseSerilogRequestLogging()` (path only) | B.8 |
| Billing: 1 credit only with figures; asks free | 170/171 | Same rule |

## Part A — Underlyings with options (approved, unchanged)

As approved on 2026-12-06: capability `option_underlyings`, free, switch `OptionAnswers:UnderlyingsListEnabled` (off),
`underlyings?detail=true`, symbol menu «اختیار فروش X» and, when part B is on, «پوشش ریسک X»; AC-A01..A05.

## Part B — Protective put hedge optimizer (revision 5)

### B.1 Inputs

| Input | Kind | Rule |
|---|---|---|
| Underlying | **required** | existing grounding |
| Holding: shares or value | **required** | missing → one free question; the only question asked by default |
| Entry price E | optional | absent → the acquisition-cost baseline is not shown; one line says it can be added |
| Budget B | **optional input; always an output** | never asked; when given, adds a budget-constrained result; never replaces the unconstrained results |
| Acceptable loss ℓ | optional input | never asked; when given, adds a constrained result |
| Horizon | optional input | never asked; when given, only those expiries are optimized |

- **Amount reading (OQ-409, approved):** cost word + entry price → acquisition cost, Q = ⌊A ÷ E⌋; otherwise market
  value, Q = ⌊A ÷ S⌋; amount + entry + no basis word with E and S more than 2% apart → one free question. The header
  states the reading.
- **Units (OQ-403):** «تومان» and «ریال» are never ambiguous; a unitless price is used only when exactly one reading lies in
  [0.5 S, 2 S], otherwise one free question; a unitless amount is asked once, free. Every money input is restated in
  toman and rial.

### B.2 Eligibility and items

**Eligible contract:** a listed put of the underlying, unexpired, not expiring on the answer date, contract and
underlying not halted. All eligible contracts of all expiries are evaluated; no strike window.

**Items:** for an eligible contract with a current book (168 freshness rule), each ask level l is an item i with
contract size w_i = z_j shares, available contracts v_i (reduced by a configured position limit, B.5), per-share premium
cost c_i = p_i(1 + f_t), per-share floor F_j = K_j(1 − f_e − τ), per-share net floor e_i = F_j − c_i (the 168 effective
sale price at that level). Per contract of the item: benefit b_i = w_i e_i, cost k_i = w_i c_i.

**Not items:** stale book, no ask, last trade only, theoretical only. Such contracts appear only in the contract table
(«تقریبی؛ قیمت قابل خرید نیست، دفتر سفارش ساعت X», «بدون سفارش فروش») and never in a result or frontier point.

**Arithmetic:** exact scaled integers (B.4.2); only relaxation bounds contain a fraction, rounded conservatively.

### B.3 Objective and signed outcome

A hedge n = (n_i), integers 0 ≤ n_i ≤ v_i. With Q shares, capacity W = Q (in shares):

- **Capacity (no over-hedging):** Σ w_i n_i ≤ Q.
- **Cost (required budget):** C(n) = Σ k_i n_i.
- **Value at expiry:** V(S_T) = Q S_T + Σ w_i n_i max(F_j − S_T, 0). Because covered shares never exceed Q, V never
  decreases in S_T; its minimum is V(0) = Σ w_i n_i F_j.
- **Signed maximum net loss from baseline X:** L_X(n) = Q X − Σ b_i n_i (positive = loss, negative = gain).
  L_E and L_S differ by the constant Q(E − S): the optimal hedges are the same for both baselines.

L_X stays signed in the Domain, the API (`maxNetLossRial`) and every comparison. **Display** (correction 4) splits it:

| L_X | Card label | Value shown |
|---|---|---|
| > 0 | «بیشترین زیان در سررسید» | L_X |
| = 0 | «بدون زیان در سررسید» | — |
| < 0 | «کمترین سود در سررسید» | −L_X |

Every label carries «به شرط درخواست اعمال و تسویهٔ موفق».

**Level order lemma.** Levels of one contract share w and have strictly decreasing b and increasing k. If a hedge uses a
deeper level while a shallower level of the same contract has room, moving one contract up keeps capacity, raises
benefit and lowers cost; so every problem below has an optimum that fills levels in order, the solvers treat levels as
independent items, and the tie rules (B.4.7) select the ordered optimum. Consequently the cost of n contracts of one
contract equals `OptionComparisonPolicy.Fill(n)`.

### B.4 Problems and solvers

#### B.4.1 Problems (per expiry, independently)

| Problem | Form | Gives |
|---|---|---|
| P1 | max Σ b n s.t. Σ w n ≤ Q, bounds | maximum protection; feasibility of every P2 |
| P2(T) | min Σ k n s.t. Σ b n ≥ T, Σ w n ≤ Q, bounds | zero loss (T = Q X), loss-limit result, frontier points |
| P3(B) | max Σ b n s.t. Σ k n ≤ B, Σ w n ≤ Q, bounds | budget result (only when B is given); certification of frontier points (B.4.6) |

"Bounds" are 0 ≤ n_i ≤ u_i, where u_i is the item's depth after the aggregate position limit (B.5).

#### B.4.2 Exact integer arithmetic (revision-5 correction 2)

Prices are whole rial and the fee rates are validated decimals with at most 6 decimal places. The solver multiplies
every b_i and k_i by one scale factor 10^d (d = the largest number of decimals among the configured rates, plus 0 for
integer prices) so that **b_i, k_i, w_i, Q, B and T are integers** (`long`; sums in `Int128`). Objective values, feasibility
checks and incumbents are then exact. The only non-integer quantity in the search is the fractional item of a
relaxation, handled by directed rounding: an upper bound is rounded **up** (ceiling of an exact rational), a lower bound
**down** (floor). Rounding can therefore only weaken a bound, never make it invalid. Results are converted back to rial
for display with the scale factor; no rounding enters a comparison.

#### B.4.3 Bounds (unchanged in substance, now in exact arithmetic)

- **P1, one contract size:** capacity is N = ⌊Q ÷ z⌋ identical slots, so taking the N largest positive b_i with
  multiplicity is optimal (exchange argument: replacing a chosen contract by a larger unchosen one never lowers the sum);
  greedy by e_i is exact; no search.
- **P1, mixed sizes:** Dantzig bound (continuous single-constraint bounded knapsack, solved exactly by the fractional
  greedy in b_i ÷ w_i order). Valid by LP relaxation.
- **P3 upper bound:** for any λ ≥ 0, UB(λ) = λB + max { Σ (b_i − λk_i) x_i : Σ w_i x_i ≤ Q, node bounds } (continuous inner
  problem solved exactly by Dantzig's greedy). For any integer point n of the node with Σ k n ≤ B: Σ b n ≤ UB(λ) (weak
  duality). λ is restricted to rationals with the scale denominator so UB(λ) is an exact rational before rounding up.
- **P2 lower bound:** for any μ ≥ 0, LB(μ) = μT + min { Σ (k_i − μb_i) x_i : Σ w_i x_i ≤ Q, node bounds }. For any integer
  point n of the node with Σ b n ≥ T: Σ k n ≥ LB(μ).
- **Multiplier choice:** exact breakpoint evaluation at the root; at a child, the parent's multiplier and its adjacent
  breakpoints. Any multiplier gives a valid bound; the choice only affects speed.
- **Infeasible node detection:** a node is empty for P2 when even max { Σ b x : capacity, node bounds } (Dantzig, rounded
  up) < T, and for P3 when min { Σ k x : capacity, node bounds } > B (the node's lower item bounds already cost more than
  B). Such nodes are closed as empty.

#### B.4.4 Branch and bound completeness (revision-5 correction 1)

The search must never discard an integer point that could be better than the final answer, and it must terminate.

- **Node** = box l_i ≤ n_i ≤ u_i (integers). Its integer set is finite.
- **Partition rule.** A node that is not closed is split into two children whose integer sets **partition** its own: on
  a chosen variable i with l_i < u_i, children n_i ≤ s and n_i ≥ s + 1. The split point s is the floor of the fractional
  value when the inner relaxation has a fractional item; **otherwise** (inner solution integral but infeasible for the
  dualized constraint, or integral and feasible while the node's bound still exceeds the incumbent) the variable is the
  first free variable in the fixed item order and s = ⌊(l_i + u_i) ÷ 2⌋. Every child has a strictly smaller box, so the
  tree is finite.
- **A node is closed only when one of these is proven:**
  1. its integer set is empty (B.4.3 infeasible-node test or l_i > u_i);
  2. its bound cannot beat the incumbent: UB < incumbent (max problems) or LB > incumbent (min problems), with the
     comparison on exact scaled integers; equality is **not** a closing condition so that the tie rules (B.4.7) see every
     equally good point;
  3. it is a single point (all variables fixed): the point is evaluated exactly and offered as a candidate;
  4. its inner relaxation solution is integral, satisfies the dualized constraint, and its value **equals** the node's
     bound (for P3: λ(Σ k n − B) = 0 at that point; for P2: μ(Σ b n − T) = 0). Then that point is optimal for the node by
     weak duality; it is offered as a candidate and the node is closed.
- An integral feasible inner solution that does not meet rule 4 only **updates the incumbent**; the node is still split.
- **Completeness claim** (to be proven in the user story's appendix and checked by property tests 4, 5, 9): because the
  children partition the parent and a node is closed only under rules 1–4, every integer point is either evaluated or
  lies in a node whose bound proves it is not better than the incumbent. Hence, when the open list is empty, the
  incumbent is optimal (or, for P2, the problem is infeasible if there is no incumbent and P1 proved infeasibility).
- **Order:** depth first; child containing the inner solution's rounded value first; fixed item order (e_i descending,
  contract symbol, level). Deterministic.

#### B.4.5 Gaps, statuses and the request budget (revision-5 corrections 2 and 6)

- **Direction-specific gap** after the search stops: maximization (P1 mixed sizes, P3): gap = max(UB over open nodes) −
  incumbent; minimization (P2): gap = incumbent − min(LB over open nodes). Both ≥ 0, in scaled integers, shown in rial
  rounded **up**. A finished search has gap 0.
- **Statuses:**
  - `Optimal`: open list empty.
  - `WithinGap`: stopped by the budget with a feasible incumbent; gap as above.
  - `Undetermined`: stopped by the budget without a feasible incumbent, or feasibility of P2 cannot be decided because
    P1 stopped with incumbent I₁ < T ≤ U₁ (U₁ = P1's open upper bound). Never shown as infeasible.
  - `Infeasible`: only proven: P1 `Optimal` with P1* < T, or P1 stopped with U₁ < T; P3 is never infeasible (n = 0).
- **Incumbents before branching:** P2 from the P1 incumbent when that incumbent reaches T; P3 from n = 0 improved by a
  greedy integer pass. P2 can still be `Undetermined` when P1 has not proven feasibility; the status says so.
- **Per-request budget (correction 6):** one deterministic node budget for the whole request,
  `OptionHedge:RequestNodeBudget` (default 200,000 nodes, validated), shared by all expiries and targets, plus a
  wall-clock guard `OptionHedge:RequestTimeBudgetMilliseconds` (default 250) that only stops the search early (results
  then carry their status; the metric records that the guard fired; determinism holds whenever the guard does not fire).
  **Allocation order:** (1) P1 for every expiry; (2) zero loss for every expiry and baseline; (3) the user's budget and
  loss-limit results; (4) frontier targets of the open expiry, coarse to fine (every 10%, then 5%, then 1%); (5) frontier
  targets of the other expiries in the same order. Each problem gets min(remaining budget, `MaxSearchNodes` = 20,000).
  Targets not reached when the budget ends are `Undetermined` and omitted from the chart.
- **Metrics** (no user inputs): nodes used, statuses per problem, guard fired, item count, expiries, duration.

#### B.4.6 Sampled Pareto Frontier and certification (revision-5 correction 3)

Samples ℓ_k: the maximum-protection loss, then every 1% of Q S up to Q S. For each sample, two steps:

1. P2(T = Q S − ℓ_k) gives the minimum cost C*.
2. P3(B = C*) gives the maximum benefit at that cost (removes a cheaper-equal point with higher loss).

| Both steps | Point is shown as | Chart |
|---|---|---|
| `Optimal` | **certified Pareto-optimal** («بهینهٔ پارتو، اثبات‌شده») | solid marker |
| at least one `WithinGap` | **approximate** («تقریبی؛ هزینه حداکثر X ریال بیش از کمینه» or «زیان حداکثر X ریال بیش از کمینه») | hollow marker |
| `Undetermined` | not shown; the card says how many samples were not determined | none |
| P2 `Infeasible` | not a point (below the maximum-protection loss) | none |

Only certified points are called Pareto-optimal; dominated or duplicate points are removed among certified points, and
an approximate point that a certified point dominates is dropped. The frontier is named **Sampled Pareto Frontier**
(«مرز کارای نمونه‌برداری‌شده با گام ۱٪»).

#### B.4.7 Results, ties and empty cases (revision-5 corrections 7 and 8)

Per expiry: maximum protection (P1), zero loss per baseline (P2 with T = Q X), the frontier, and, only when given,
the budget result (P3) and the loss-limit result (P2). Ties among equally good points: lower cost, then lower signed
loss, then higher coverage, then fewer contracts, then contract symbol and level.

**Empty and zero-contract cases.** A result whose hedge has zero contracts is **not a hedge** and is never presented as
one:

| Case | Answer | Credit |
|---|---|---|
| No eligible put in any expiry | «برای این نماد اختیار فروش قابل معامله‌ای نیست» | free |
| Eligible puts but no current book with an ask | «اختیار فروش هست، ولی دفتر سفارش هیچ‌کدام به‌روز نیست» + the contract table (indicative) | free |
| ⌊Q ÷ z⌋ = 0 for every size | «داشتهٔ شما از یک قرارداد کمتر است؛ پوشش بدون پوشش اضافه ممکن نیست» | free |
| Items exist but every e_i ≤ 0 (no put lowers the loss) | «هیچ اختیار فروشی با قیمت امروز زیان را کم نمی‌کند» | free |
| Budget given but too small for one contract | the budget result says so; the unconstrained results still stand | per the rest of the answer |

**Credit** only when at least one expiry has a maximum-protection result with n > 0 and status `Optimal` or `WithinGap`.

**Statement rules (correction 8).** Every sentence on the card follows the status of the result it describes, and every
loss or gain is qualified «در سررسید، به شرط درخواست اعمال و تسویهٔ موفق»:

| Result and status | Allowed statement |
|---|---|
| Zero loss, `Optimal` | «زیان صفر با کمترین هزینهٔ X» |
| Zero loss, `WithinGap` | «زیان صفر با هزینهٔ X ممکن است؛ کمترین هزینه ممکن است تا Y کمتر باشد» |
| Zero loss, `Infeasible` with P1 `Optimal` | «زیان صفر در این سررسید ممکن نیست؛ کمترین زیان ممکن Z» |
| Zero loss, `Infeasible` with P1 `WithinGap` | «زیان صفر ممکن نیست؛ کمترین زیان ممکن بین Z₁ و Z₂» |
| Zero loss, `Undetermined` | «امکان زیان صفر در زمان محاسبه تعیین نشد» |
| Maximum protection, `Optimal` | «کمترین زیان ممکن Z» (or «کمترین سود» by sign, B.3) |
| Maximum protection, `WithinGap` | «زیان Z با این ترکیب؛ کمترین زیان ممکن تا Y کمتر است» |
| Any `Undetermined` | «تعیین نشد»; no figure |

The words «تضمین» and «کمترین» are never used for a result that is not `Optimal`.

### B.5 Book fillability versus full execution (correction 6)

Each result reports three separate facts; none is called "executable" as a whole:

| Fact | Values | Source |
|---|---|---|
| Order-book fillability | `FillableFromBook` (every leg within today's ask depth, by construction) | 168 book, book time |
| Position limit | `NotChecked` (default; no official source, plan D6) · `WithinConfiguredLimit` (when `OptionHedge:PositionLimitContracts` is set) | configuration |
| Settlement conditions | exercise request at expiry (not automatic, OQ-237); shares held and free for physical delivery; writer default per exchange rules, not modelled; cash settlement not modelled | fixed list |

The card label is «قابل خرید از دفتر سفارش امروز (ساعت X)», followed by «سقف موقعیت باز بررسی نشده» when `NotChecked`,
and the settlement conditions. A hedge is never described as guaranteed or fully executable.

**Aggregate position limit (OQ-411, revision-5 correction 4).** The configured limit L_j applies to the **total**
contracts bought of contract j across all its book levels: Σ_{levels of j} n_i ≤ L_j. It is applied exactly by truncating
the contract's cumulative depth: level 1 keeps min(v₁, L_j), level 2 keeps min(v₂, L_j − kept so far), and so on; later
levels get 0. Proof of equivalence: every solution within the truncated depths respects the aggregate limit; conversely,
any solution respecting the aggregate limit can be moved to shallower levels of the same contract without changing its
total per contract or worsening any objective (level order lemma, B.3), and the moved solution lies within the truncated
depths. **Existing positions of the user** (contracts already held, open orders, other accounts) are not known to Sapio
and are not checked; the card says «موقعیت‌های فعلی شما در این قرارداد در نظر گرفته نشده است» whenever a limit is
configured, and «سقف موقعیت باز بررسی نشده» when it is not.

### B.6 Scenario engine: strategy positions (correction 3)

`StrategyPosition` = optional share leg (shares ≥ 0, entry price) + **any number** of option legs (contract, Long|Short,
contracts, entry premium), one underlying. No fixed leg limit: the optimizer can produce at most 5 × (eligible puts of
the expiry) legs, and the engine is linear in the number of legs. Legs of the same contract may be kept per level or
merged with a quantity-weighted premium; both give the same P/L (tested). Share and contract quantities are independent.
Collar and conversion shapes fit; a short call leg needs covering shares until writer margin exists (OQ-201). Feature
171's `OptionPosition` becomes a factory onto it; 171's tests pass unchanged. Dates end at the earliest leg expiry.
Pre-expiry values are BSM model values labelled «ارزش نظری (مدل)، قیمت قابل معامله نیست»; the only executable exit shown
is «فروش اختیار اکنون» at today's bid fill when the book is current. The engine's expiry payoff is V(S_T) of B.3.

### B.7 Response UX

1. **Header:** Q and the reading of the amount, S and its date, E and its source, book time, unhedged outcome on each
   baseline.
2. **Expiry summary**, chronological, no cross-expiry order: days, maximum protection (outcome on both baselines with
   the B.3 labels, required budget), zero loss (required budget) or the minimum loss, executable / evaluated contracts,
   status when not `Optimal`.
3. **Open expiry** (nearest with ≥ 14 days, a fixed rule): «بیشترین حفاظت», «زیان صفر با کمترین هزینه» per baseline or the
   not-achievable sentence, up to six frontier points (zero loss, L_S ≤ 5/10/20/30%, maximum protection) with composition,
   required budget, both outcomes, coverage and marginal cost per 1% of loss removed; the frontier chart; budget and
   loss-limit results when given.
4. Opening a result shows its scenario (hedged vs unhedged at moves 0, −10, −20, −30%; today, +14 days before expiry,
   expiry).
5. **Contract table** after the results: every evaluated contract, executable first; 30 rows, «نمایش بیشتر».
6. **Notes:** at expiry only, with exercise request and settlement; before expiry the position can show a larger loss;
   B.5 facts; share sale fees not included (D5); «این محاسبه است، نه توصیه به خرید یا فروش»; «بیمه» only in quotes.

Telegram / text: header; expiry summary (up to 4); for the open expiry: maximum protection, zero loss, three frontier
points; notes; guide address. Labels name the objective («کمترین زیان ممکن», «زیان صفر با کمترین هزینه», «مرز کارای
نمونه‌برداری‌شده»), never «بهترین», «مناسب», «پیشنهاد», «فرصت» (OQ-410, approved).

Every statement on the card and in Telegram follows the status table of B.4.7; a status other than `Optimal` is
visible next to its figure.

Routing and billing: `OptionHedgeIntentRules` before the 168 put route; capability `option_hedge`, switch
`OptionAnalytics:HedgeEnabled` (off), availability flag, catalog question «پوشش ریسک ‹نماد›»; one credit
`OptionHedgeAnswered` only under the B.4.7 credit rule (a maximum-protection result with n > 0, `Optimal` or
`WithinGap`); questions, empty and zero-contract answers are free.

### B.8 API contract and personal data

`POST /api/v1/market/options/{underlying}/hedge-plan`; no GET; the path holds only the public symbol.

```json
{ "holding": { "shares": 1875000 },
  "entryPriceRial": 1400,
  "budgetRial": null,
  "maxLoss": null,
  "expiries": null }
```
`holding` is `{ "shares": n }` or `{ "amountRial": a, "reading": "marketValue" | "acquisitionCost" }`; `maxLoss` is
`{ "percent": p }` or `{ "amountRial": a }` with `"baseline": "entry" | "current"`. Only `holding` is required.

Response: `asOf`, `holding`, `expiries[]` → `expiry`, `days`, `evaluated`, `executable`, `maximumProtection`,
`zeroLoss[]` (per baseline: `status`, `hedge?`, `minimumMaxNetLossRial?`), `sampledFrontier[]`, `budgetResult?`,
`lossLimitResult?`; `contracts[]`; `notes[]`. A result = `status` (`Optimal|WithinGap|Undetermined|Infeasible`),
`gapRial?` (direction-specific, B.4.5), `certifiedParetoOptimal` (frontier points), `legs[]` (contract, level, strike, contracts, price), `coveredShares`, `coverage`, `requiredBudgetRial`,
`maxNetLossRial` per baseline (**signed**) with `outcome` (`Loss|BreakEven|Gain`) and `amountRial` (≥ 0) for display,
`execution` (`bookFillability`, `positionLimit`, `settlementConditions[]`). Errors: 400 without echoing inputs, 404
unknown underlying, 503 when the book reader times out.

Logging: path-only request log, no body logging, the use case logs counts, timings and statuses only; a test asserts no
input value appears in captured log events. `Cache-Control: no-store`. Same auth and rate limit as the other option
routes. In chat, the question and payload stay in the conversation like every answer; no other table stores the holding.

### B.9 Ownership of calculations

| Calculation | Single owner | New code |
|---|---|---|
| Fill, freshness | `OptionComparisonPolicy` | items built from its levels; cost of n = `Fill(n)` (tested) |
| Fees, share/fund class | `OptionAnswersOptions`, `OptionComparisonPolicy` | reads |
| Net floor e_i | 168 effective sale price | reused per level |
| IV, HV, price basis, trading state | 169/170 | table, eligibility |
| Payoffs, exercise rule, model values | generalized `OptionScenarioCalculator` | expiry payoff = V(S_T) |
| Objective, P1–P3 solvers, bounds, frontier, statuses | new `ProtectivePutHedgeOptimizer` + `BoundedKnapsackSolver` (Domain, pure) | own only these |
| Amount words | shared parser | uses |

### B.10 Golden values (hypothetical prices; exhaustive or exact rational search in `golden-search.py`)

Common: S = 1,600 rial, share (τ = 0.005), f_t = 0.001, f_e = 0.0005, one expiry 60 days.

**Chain 1** (one put K = 1,500, size 1,000, ask 40 with enough depth; e = 1,451.71), Q = 1,875,000:

| Case | Result | n | C (rial) | Outcome vs E | Outcome vs S |
|---|---|---|---|---|---|
| G1 | max protection | 1,875 | 75,075,000 | — | loss 278,043,750 (27.8 M toman, 9.27%) |
| G1z | zero loss vs S | `Infeasible` (e < S) | — | — | minimum loss = G1 |
| G2 | budget 5 M toman | 1,248 | 49,969,920 | — | **loss 1,188,265,920 (118.8 M toman, 39.61%)** |
| G3 | max protection, E = 1,800 | 1,875 | 75,075,000 | loss 653,043,750 (19.35%) | loss 278,043,750 |
| G4 | Q = 1,875,500 | 1,875 | 75,075,000 | — | loss 278,843,750 |
| G5 | Q = 800 | 0 | — | — | no hedge, free |

**Chain 2** (A K 1,500: 40 × 1,000, 45 × 2,000; B K 1,700: 135 × 800, 150 × 2,000; C K 1,300: 8 × 5,000; size 1,000),
Q = 1,875,000, E = 1,400:

| Case | Result | Composition | C (rial) | Outcome vs E | Outcome vs S |
|---|---|---|---|---|---|
| G6 | max protection | B 1,875 (800 at 135 + 1,075 at 150) | 269,519,250 | **gain 275,449,500** | loss 99,550,500 (3.32%) |
| G7 | zero loss vs E | A 1,304 (1,000 at 40 + 304 at 45) + C 571 | 58,306,248 | gain 153,102 | loss 374,846,898 |
| G7s | zero loss vs S | `Infeasible` (highest e 1,555.515 < 1,600) | — | — | minimum loss = G6 |
| G8 | frontier point L_S ≤ 10% | A 1,767 (1,000 at 40 + 767 at 45) + C 108 | 75,454,379 | — | loss 299,904,329 (9.997%) |
| G9 | budget 5 M toman | A 1,079 + C 796 | 49,972,923 | — | loss 411,266,073 (41.1 M toman, 13.71%) |

**Chain 3 — mixed sizes (correction 1):** A K 1,500, size 1,000, ask 40 × 3,000 (e = 1,451.71); D K 1,560, size 1,250
(adjusted), ask 52 × 3,000 (e = 1,499.368). Q = 1,875,500.

| Case | Result | Composition | C (rial) | Outcome vs S |
|---|---|---|---|---|
| G10 | max protection (exact) | D 1,498 + A 3 (covers 1,875,500) | 97,587,490 | loss 188,878,290 (6.29%) |
| G10g | what greedy would return (must not) | D 1,500 (covers 1,875,000) | 97,597,500 | loss 189,485,000 |

**Chain 4 — more than four legs (correction 3):** seven puts K = 1,540…1,660 step 20, size 1,000, each 300 contracts at
ask max(K − 1,600, 0) + 30. Q = 1,875,000.

| Case | Result | Composition | C (rial) | Outcome vs S |
|---|---|---|---|---|
| G11 | max protection | 1,600 ×300, 1,620 ×300, 1,640 ×300, 1,660 ×300, 1,580 ×300, 1,560 ×300, 1,540 ×75 (7 legs) | 92,342,250 | loss 95,416,500 (3.18%) |

G11's scenario at expiry must equal the B.3 V(S_T) for all seven legs.

### B.11 Tests

Unit and golden: G1–G11 to the rial; label mapping of B.3 (loss, break-even, gain); fill consistency.

**Property tests** (generated inputs, fixed seeds recorded on failure):

1. **Mixed sizes:** sizes from {1,000, 1,100, 1,250, 1,500, 2,000}; P1 equals the DP reference over capacity in gcd units;
   P2/P3 equal exhaustive search on small capacity.
2. **Multi-level depth:** 1–5 levels per contract, random depths; P1/P2/P3 equal exhaustive integer search (≤ 3 contracts,
   capacity ≤ 300 contracts); the returned hedge fills levels in order and its cost equals `Fill(n)` per contract.
3. **More than four legs:** chains of up to 50 shallow puts; the optimizer's legs are accepted by the engine; engine expiry
   payoff equals B.3 V(S_T); merged and per-level legs give the same P/L.
4. **Node limit without a feasible answer:** with `MaxSearchNodes` 1 and instances where P1 stops with I₁ < T ≤ U₁, the
   result is `Undetermined`, never `Infeasible`; with an incumbent it is `WithinGap` and the gap equals UB − incumbent
   (P1, P3) or incumbent − LB (P2), is ≥ 0, and the exhaustive optimum lies inside it.
5. **Bound validity:** at random nodes and random multipliers λ, μ ≥ 0, UB(λ) ≥ the exhaustive optimum of the node and
   LB(μ) ≤ it; at the root the best multiplier's bound equals the LP optimum from a reference exact-rational solver.
6. **Pareto:** no sampled frontier point is dominated by any exhaustive solution.
7. **Determinism:** shuffled item order and repeated runs give identical output.
8. **Baselines (corrected):** with Q held fixed, changing E (a) never changes the P1 optimum or its tie-broken hedge,
   the S-based frontier, or a budget result; (b) shifts L_E of any given hedge by exactly Q × ΔE, so L_E − L_S = Q(E − S);
   (c) **may change** the minimum-cost zero-loss hedge vs E and its feasibility, because the P2 target Q × E changes; the
   test checks (c) against exhaustive search instead of expecting equality. (When the amount is read as acquisition cost,
   Q itself depends on E; such cases are excluded from (a).)
9. **Completeness:** instances built so that the Lagrangian inner solution at the root is integral but infeasible for the
   dualized constraint, and instances where an integral feasible inner solution does not close the gap; the search still
   finds the exhaustive optimum; closing rule 4 of B.4.4 is exercised.
10. **Exact arithmetic:** random fee rates with up to 6 decimals; scaled-integer results equal exact rational
    computation; every displayed gap is ≥ the true gap.
11. **Aggregate limit:** random limits L_j; no solution exceeds L_j per contract; result equals exhaustive search with the
    aggregate constraint (not a per-level cap).
12. **Zero contracts:** empty chains, all-stale books, ⌊Q ÷ z⌋ = 0, all e_i ≤ 0: no hedge is presented and no credit is
    charged.
13. **Oracle at scale:** on generated chains too large for exhaustive search (up to 60 puts × 5 levels, mixed sizes), every
    `Optimal` result equals the optimum of CP-SAT (Google OR-Tools, test project only) and every `WithinGap` interval
    contains it.

**Benchmarks** (BenchmarkDotNet, release build, recorded in the user story with machine details):

- *Representative:* the option chains of every underlying from a production snapshot of `OptionContracts` and
  `OptionOrderBookLevels` (exported once by an admin read; no user data), holdings of 0.1×, 1× and 10× the median put OI.
  Target: p95 of the whole optimizer per request ≤ 300 ms, every result `Optimal`.
- *Worst case:* synthetic 8 expiries × 60 puts × 5 levels, mixed sizes, near-equal net floors per share and a budget and
  loss limit given. Target: the request stops within the time guard (250 ms) and the node budget, statuses are honest
  (no `Infeasible` without proof), and no allocation grows with the holding size.
- If the representative target fails, or property tests 9–13 show a defect the custom solver cannot fix, production
  switches to the CP-SAT adapter (Alternatives 4) before release.

## Acceptance Criteria (part B)

- **AC-B01** Only the underlying and the holding are required. Budget, acceptable loss and horizon are never asked; the
  required budget of every result is always shown; a given budget only adds a constrained result.
- **AC-B02** Capacity Σ w n ≤ Q always holds; G4, G5 hold.
- **AC-B03** L_X = Q X − Σ b n is computed signed for X = E (when given) and X = S; the card shows «بیشترین زیان»,
  «بدون زیان» or «کمترین سود» from its sign (G6, G7); the API keeps the signed value.
- **AC-B04** Every eligible put of every expiry is evaluated; only current-book ask levels are items; other contracts
  never appear in a result or frontier point and are labelled in the table.
- **AC-B05** Per expiry: maximum protection, zero loss per baseline or the minimum loss, Sampled Pareto Frontier, and
  required budgets; no ranking across expiries.
- **AC-B06** P1 is exact for one size (greedy) and for mixed sizes (branch and bound); G10 returns the exact hedge, not
  G10g.
- **AC-B07** P2/P3 bounds follow B.4.3; the search follows the partition and closing rules of B.4.4; `Infeasible` only
  when proven (B.4.5); gaps are direction-specific and conservative; property tests 4, 5, 9, 10 and 13 pass.
- **AC-B08** Goldens G1–G11 reproduce to the rial; property tests 1–8 pass.
- **AC-B09** The engine accepts any number of legs; G11 (7 legs) and property test 3 pass; 171 tests unchanged.
- **AC-B10** The frontier is named Sampled Pareto Frontier with 1% steps; only points with both steps `Optimal` are
  labelled certified Pareto-optimal; approximate points carry their gap; undetermined samples are counted, not drawn.
  (Change `frontier-chart-redesign`, 2026-12-07: on the web card these terms live under «جزئیات فنی» below the chart
  «هزینهٔ بیمه در مقابل حداکثر زیان سرمایه».)
- **AC-B11** Each result reports book fillability, position-limit status and settlement conditions separately; a
  configured limit caps the aggregate per contract across levels (property test 11); the card says existing positions are
  not checked; nothing is called guaranteed or fully executable.
- **AC-B12** Optimized results come before the contract table on web and Telegram; ≤ 30 table rows with counts.
- **AC-B13** Units and amount reading follow B.1; asks are free.
- **AC-B14** POST only; no input value in log events; `no-store`; a 400 never echoes inputs.
- **AC-B15** Fill, fees, freshness and net floor come from their owners; banned-word tests cover the
  new labels; one credit only under the B.4.7 credit rule; switch off keeps «اختیار فروش X» on Feature 168.
- **AC-B16** Zero-contract and empty cases follow B.4.7: never shown as a hedge, never charged (property test 12);
  every card and Telegram statement matches the status table of B.4.7.
- **AC-B17** One per-request node budget and time guard cover all expiries and targets in the B.4.5 allocation order;
  representative p95 ≤ 300 ms and the worst-case benchmark stops within the guard with honest statuses.

## Alternatives Considered

1. Constraint-based planner (revisions 1–2): replaced at the owner's request.
2. One contract per hedge: misses depth-limited and mixed-strike optima (G9 against G2). Rejected.
3. LP relaxation with rounding: not exact; kept only as the bound.
4. **Proven MILP solver (evaluated, revision-5 request).** CP-SAT from Google OR-Tools (`Google.OrTools` 9.15.6755 on
   NuGet, Apache-2.0, native runtimes for linux-x64 and win-x64) solves integer programs exactly, works on integer
   coefficients (our scaled data already is), and returns `OPTIMAL`, `FEASIBLE`, `INFEASIBLE`, `UNKNOWN`, which map
   one-to-one to our statuses, with a deterministic search under a fixed seed and a single worker. Cost: a native
   dependency of tens of MB in the API image, an Application port plus an Infrastructure adapter (the Domain stays
   free of it), and solver start-up overhead per call. **Decision proposed (OQ-412):** the custom exact solver in
   production, CP-SAT in the test project as the oracle at scale (property test 13); if the representative benchmark or
   any correctness property fails and cannot be fixed, production switches to the CP-SAT adapter behind the same port
   before release, without a new Gate A.
5. Ranking expiries by cost per month: treats durations as equivalent. Rejected.

## Risks

- Thin put books: many expiries may have no item; the summary shows evaluated and executable counts.
- Several-leg hedges are harder to execute at once; each leg shows its level, and B.5 keeps fillability separate from
  execution.
- Unusual chains may hit the node limit: statuses, gap and metric make it visible; never shown as infeasible.
- Maximum protection often lands on deep in-the-money puts (highest net floor); the card shows its required budget.
- Refactoring the 171 calculator: guarded by its unchanged tests.

## Out Of Scope

Delta mode (OQ-407), share sale fees (D5), an official position-limit source (D6), hedges mixing expiries, collar,
conversion and covered-call screen (phase 2), several holdings, stored portfolio, fund hedging, proxy hedge (phase 3),
embedded puts, exercise reminders and roll (phase 4), answer refresh button, model-written explanation.

## Open Questions

| OQ | Question | Status |
|---|---|---|
| OQ-401 | Price of the underlyings list | Answered 2026-12-06: free |
| OQ-402 | Coverage when Q is not a multiple of z | Decided 2026-12-06: ⌊Q ÷ z⌋, no over-hedging |
| OQ-403 | Units of money inputs | Decided 2026-12-06: ask when genuinely ambiguous |
| OQ-404 | Strike window | Decided 2026-12-06: none |
| OQ-405 | «بیمه» in labels | Answered 2026-12-06: proposal accepted |
| OQ-406 | Credit | Answered 2026-12-06: one credit with a result |
| OQ-407 | Delta mode | Answered 2026-12-06: no |
| OQ-408 | Release order | Answered 2026-12-06: part A first |
| OQ-409 | Holding amount: market value or acquisition cost | **Approved 2026-12-07:** proposal of B.1 |
| OQ-410 | Optimizer vs OQ-193 neutrality | **Approved 2026-12-07:** results named by their objective; banned words unchanged |
| OQ-411 | Position limit source | **Accepted 2026-12-07 with correction:** `NotChecked` by default; an optional configured limit applies to the aggregate per contract across levels (B.5); existing positions not checked. |
| OQ-412 | Production solver | **Approved 2026-12-07:** custom exact branch and bound; CP-SAT as test oracle; switch production to a CP-SAT adapter if benchmarks or correctness properties fail (Alternatives 4). |
