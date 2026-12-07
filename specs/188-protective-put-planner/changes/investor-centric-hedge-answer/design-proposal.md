# Change: investor-centric protective put answer (Feature 188, part B)

Status: **Gate A and Gate B approved 2026-12-07 by Kamran** (decision card «تأیید طرح و برنامه», with OQ-428 to OQ-433 as proposed)

## Feature Folder   `188-protective-put-planner/changes/investor-centric-hedge-answer`
## Layers / Area    backend · frontend · telegram (text) · FinancialData (options)
## Priority         P1
## Complexity       L
## Depends On       188-protective-put-planner (part B, PR 52/64/67, released in v1.70.0)
## References       specs/188-protective-put-planner/design-proposal.md (B.3–B.7, AC-B*), docs/option-hedge-optimizer.md, src/backend/FinancialCopilot.Domain/Financial/Options/Hedging/*, src/backend/FinancialCopilot.Domain/Financial/Options/Analytics/StrategyPosition.cs, src/backend/FinancialCopilot.Application/FinancialData/Options/Hedging/ProtectivePutHedgeUseCase.cs, src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeTextComposer.cs, src/frontend/src/components/app/option-hedge-card.tsx, src/frontend/src/components/app/option-hedge-frontier-chart.tsx, specs/open-questions.md (OQ-193, OQ-406, OQ-410)

## Request (Kamran, 2026-12-07)

Review the protective put answer as a capital-market risk manager and a UI/UX specialist and redesign it. Today it is
too technical, crowded and shaped by the optimizer's mathematics instead of the investor's need. Requirements, in the
owner's order:

1. Simple, short, practical, investor-centred; no repetition and no unnecessary jargon.
2. The "price falls to zero, 100% loss" scenario leaves the main answer; the maximum-loss mathematics stays.
3. Distinguish the mathematically optimal hedge from the economically effective one; a lower theoretical maximum loss
   does not make an insurance strategy worthwhile.
4. When no effective hedge exists (poor strikes, option cost, liquidity), say so plainly, with the reason.
5. With an entry price, assess capital preservation and keeping today's profit separately.
6. Revisit the default expiry: a weak hedge must not become the main result only because of days to expiry.
7. Show how effective the hedge is under different price drops.
8. An interactive P&L chart, hedged and unhedged, over the share price at expiry.
9. Show the Pareto chart only when there are several meaningful choices.
10. Never confuse the percent of shares covered with the percent of capital risk removed.
11. Technical details, evaluated contracts and engine data go into an expandable section.
12. Review money units, rounding, repeated phrases and readability.

The goal stays: find the optimal put mix to minimise loss or fully preserve capital, with no budget required up
front. Sapio must not force an insurance strategy; "no effective hedge right now" is a valid and valuable answer. Fit
the existing architecture; do not change correct engine logic without need.

## Review of the current implementation

What is right and stays:

- The engine (B.3–B.4.7): exact items per ask level, `L_X = Q·X − Σ n·w·e` with the Feature 168 effective sale price,
  maximum protection (P1), zero loss per baseline (P2), budget/limit (P3), the Sampled Pareto Frontier with
  certification, the CP-SAT service and its 2 s cap. Every figure an investor needs can be derived from its results.
- Book-based fillability, fees in cost and exercise, POST-only input, neutral wording, status-faithful statements.

What does not serve the investor (risk-manager view):

| # | Finding | Where |
|---|---|---|
| R1 | "Maximum loss" is the loss at a share price of **zero**. For a partial hedge it is dominated by the uncovered shares going to zero, so the headline number is an extreme scenario, not a decision figure. The header opens with "بدون پوشش، اگر قیمت سهم در سررسید به صفر برسد: زیان ۱۰۰٪". | header, every result line, chart y-axis |
| R2 | "Cost" is the cash paid (`requiredBudgetRial`). For an in-the-money put most of that cash is intrinsic value that comes back at expiry if the price does not move; the real cost of insurance is much lower. No cost-if-unchanged, no annualised cost. | `costText`, frontier x-axis |
| R3 | Maximum protection minimises the zero-price loss whatever it costs, so it often buys deep in-the-money puts (a synthetic sale) and is shown as the first result. Nothing says whether any result is worth buying. | `OpenExpiry`, text composer |
| R4 | The open expiry is "the nearest with ≥ 14 days". Its hedge may be weak (far strikes, thin book) while a later expiry has an effective one. | `ProtectivePutHedgeOptimizer.OpenExpiryOf` |
| R5 | Coverage ("پوشش ۱۳۷٬۵۰۰ سهم (۶۸٫۸٪)") is the only "how much" figure, so it reads as risk removed. Loss reduction under drops is never shown. | `coverageText` |
| R6 | No scenario view at expiry for ordinary drops (−10/−20/−30%); the only scenario table mixes model values before expiry with expiry values and sits inside each result. | `Scenario` |
| R7 | With an entry price, outcomes are appended as a second baseline on every line; capital preservation and profit protection are never answered as questions. | `outcomes`, `EntryOutcome` |

What does not serve the reader (UX view):

| # | Finding |
|---|---|
| U1 | Fourteen-plus blocks before the contract table: header (7 lines), qualifier, expiry summary, 3–5 result blocks, chart, chips, technical details, contract table, 6 notes. No single answer line. |
| U2 | The same figures repeat: cost and outcomes appear in the expiry summary, each result block, the chart tooltip and the technical list. |
| U3 | Mixed units in one sentence (toman totals, rial prices, "(… ریال)" restatements); 9-digit exact figures («۱٬۹۹۳٬۰۸۰ تومان») where 2–3 significant digits decide. |
| U4 | Solver vocabulary in the main body: «بهینه»، «در محدودهٔ خطای اعلام‌شده»، status badges, gaps. |
| U5 | The Pareto chart is drawn even with one or two points, or when every point is far from useful. |
| U6 | The Telegram/text answer is longer than the card and lists frontier samples with certification text. |

## Design

### D1. Two layers: the engine finds, the assessment judges

The engine keeps optimising exactly as today. A new, pure **assessment** layer in the Domain evaluates each engine
result economically at expiry and decides what the investor sees first. No solver, item, objective or tie rule
changes.

For a hedge H of an expiry (legs n·w at strikes K with effective sale price e, from the engine), Q shares, today's
price S and value V = Q·S, all at expiry, with fees, exactly through `StrategyScenarioCalculator.ProfitLossAtExpiry`:

| Metric | Persian label | Definition |
|---|---|---|
| Scenario P&L | سود و زیان در ریزش d | PL_H(d) = P&L of shares + puts at S_T = S(1+d); PL_0(d) = Q·S·d |
| Loss reduction | کاهش زیان در ریزش d | R(d) = 1 − max(0, −PL_H(d)) ÷ (−PL_0(d)); may be negative for small d (the premium is larger than the payoff) |
| Cost if unchanged | هزینهٔ بیمه اگر قیمت ثابت بماند | C₀ = −PL_H(0): time value plus fees; the intrinsic part of the premium is not a cost |
| Annualised cost | هزینهٔ سالانه | C₀ ÷ V × 365 ÷ days |
| Cash needed | پول لازم برای خرید | `requiredBudgetRial` (unchanged) |
| Effective floor | کف قیمت مؤثر | Σ n·w·e ÷ covered shares (rial per covered share); floor ratio = floor ÷ S |
| Breakeven drop | پوشش از ریزش … به بعد سود می‌دهد | smallest drop d* with PL_H(d*) ≥ PL_0(d*) (exact: piecewise linear, solved at the strikes) |
| Shares covered | سهام تحت پوشش | covered ÷ Q (unchanged, always labelled as shares) |
| Worst case | بدترین حالت | today's `L_X` (zero-price loss); **only** in the details section, or in the main body for a fully covered hedge, where it is a floor that holds at every price |

### D2. Effectiveness verdict (OQ-428)

Each candidate gets a verdict and reason codes. Thresholds live in `OptionHedge:Effectiveness:*` (validated options,
defaults below), so the owner can tune them without code.

| Gate | Default | Fails as reason |
|---|---|---|
| G1 liquidity | shares covered ≥ 50% of the holding | `illiquid`: «سفارش فروش کافی در دفتر نیست؛ حداکثر X٪ سهام قابل پوشش است» |
| G2 strike distance | floor ratio ≥ 80% | `far_strike`: «نزدیک‌ترین قیمت اعمال قابل خرید Y٪ زیر قیمت امروز است؛ پوشش فقط بعد از ریزش بیش از Z٪ اثر دارد» |
| G3 cost | annualised cost ≤ 30% | `expensive`: «هزینهٔ بیمه سالانه W٪ ارزش سهم است» |
| G4 effect | R(−30%) ≥ 60% | `weak_effect`: «در ریزش ۳۰٪ فقط R٪ از زیان کم می‌شود» |
| warning | relative spread of a used put > 15% | `wide_spread` (warning, not a gate) |

Verdict: **مؤثر** when G1–G4 pass; **محدود** when G1 passes and R(−30%) ≥ 30% but G2 or G3 fails; **مؤثر نیست**
otherwise. The verdict sentence always names the failing gates with their numbers. An expiry with no executable put,
a stale book or a holding below one contract keeps today's emptiness reasons.

### D3. Main plan of an expiry (OQ-430)

Candidates are the engine's own results of that expiry: maximum protection, zero loss per baseline, every frontier
point, and the user's budget/limit results. The main plan is:

1. the user's budget or loss-limit result, when the user gave one (their constraint comes first);
2. otherwise, among candidates with verdict **مؤثر**, the one with the largest R(−30%); ties by lower C₀, then the
   engine's own order;
3. otherwise no main plan: the expiry shows its verdict and reasons, and the strongest candidate (largest R(−30%)) is
   reachable as «اگر با این وجود می‌خواهید بیمه کنید» in the details, never as the headline.

The mathematically optimal results (maximum protection, zero loss, minimum achievable loss) stay in the details as
«بیشترین حفاظت ریاضی», with their status, so the distinction of requirement 3 is visible.

### D4. Default expiry (OQ-429)

Replace "nearest with ≥ 14 days" by: **the nearest expiry with ≥ 14 days whose verdict is مؤثر**; if none, the
nearest with verdict محدود; if none, no default expiry and the answer leads with «در شرایط فعلی پوشش مؤثری
نیست» and the reasons per expiry. Expiries are still never ranked by "better"; the expiry list shows each one's
verdict and annualised cost in date order, and the user can open any of them.

The optimizer's work order (frontier of the open expiry first, B.4.5) is kept; the assessment runs after the plan. If
the displayed expiry's frontier is partly undetermined, its main plan is chosen among what was determined (as today).

### D5. Entry price: two separate answers (requirement 5)

From the engine's zero-loss results per baseline, for the displayed expiry:

- **حفظ اصل سرمایه** (against the entry price E): «ممکن است با پول لازم X (هزینه اگر قیمت ثابت بماند Y)» or «ممکن
  نیست؛ در بدترین حالت تا Z زیر قیمت خرید»;
- **حفظ سود فعلی** (only when S > E): the share of today's unrealised profit Q·(S − E) that the main plan keeps in the
  worst case, and whether keeping all of it is possible (zero loss against today) and at what cost.

When S ≤ E the second line says there is no profit to keep and the first says what a floor at E would need.

### D6. Pareto chart only when it helps (requirement 9, OQ-430)

The cost–protection chart (PR 67) is shown only when the displayed expiry has **at least three** candidates with
verdict مؤثر or محدود that differ meaningfully: consecutive kept points at least 1 percentage point apart in R(−30%)
or 10% apart in C₀, with a total span of at least 10 points in R(−30%). Its axes change to the investor metrics:
x = cost if unchanged (toman), y = loss reduction in a 30% drop (%), cash needed in the tooltip. Otherwise the chart is
not drawn; the alternatives (at most three: lower cost, main, stronger) are listed in one short table.

### D7. Payoff chart at expiry (requirement 8)

A new interactive chart: x = share price at expiry (rial, with today's price, the entry price and the floor marked;
range −60% … +40% of today), y = P&L in toman against today's value; two lines, «بدون پوشش» and «با این پوشش» (the
selected plan). Points are computed on the server with `ProfitLossAtExpiry` at every strike of the plan and on a 2.5%
grid (exact at expiry: the curve is piecewise linear with kinks at the strikes). Hover/tap shows price, change, both
P&Ls and the difference. Built like the PR 67 chart (custom SVG, responsive, light/dark, keyboard); static in answer
pictures. The pre-expiry model table (B.7 «today / +14 days») moves to the details as «برآورد مدل پیش از سررسید».

### D8. Answer layout (web card)

```
پوشش ریسک ۲۰۰ هزار سهم وبملت
قیمت امروز ۲٬۵۰۰ ریال · ارزش ۵۰ میلیون تومان · دفتر سفارش ۱۶ آذر ۱۲:۳۰

[✓ پوشش مؤثر هست، تا سررسید ۲۱ بهمن (۶۵ روز)]                     ← verdict, one line
خرید ۲۰۰ قرارداد ضملت۲۰۰۳ (اعمال ۲٬۴۰۰ ریال، حدود ۱۲۰ ریال)       ← the plan, one line

 کف قیمت مؤثر        هزینه اگر قیمت ثابت بماند     پول لازم        سهام تحت پوشش
 ۲٬۲۸۰ ریال (−۸٫۸٪)  ۲٫۴ میلیون تومان (۴٫۸٪، سالانه ۲۷٪)  ۲٫۴ میلیون تومان  ۱۰۰٪

اثر پوشش در ریزش قیمت تا سررسید                                ← requirement 7
 ریزش     زیان بدون پوشش    زیان با پوشش     کاهش زیان
 ۱۰٪      ۵ میلیون          ۴٫۴ میلیون       ۱۲٪
 ۲۰٪      ۱۰ میلیون         ۴٫۴ میلیون       ۵۶٪
 ۳۰٪      ۱۵ میلیون         ۴٫۴ میلیون       ۷۱٪
 ۵۰٪      ۲۵ میلیون         ۴٫۴ میلیون       ۸۲٪
 پوشش از ریزش بیش از ۸٫۸٪ به بعد سود می‌دهد.

[نمودار سود و زیان در سررسید: بدون پوشش / با پوشش]               ← requirement 8

با قیمت خرید ۲٬۰۰۰ ریال:                                         ← only with an entry price
 حفظ اصل سرمایه: ممکن است، با همین پوشش.
 حفظ سود فعلی: دست‌کم ۵۶٪ از سود فعلی (۱۰ میلیون تومان) حفظ می‌شود؛ حفظ کامل آن ممکن نیست.

سررسیدهای دیگر: ۲۱ بهمن مؤثر · ۲۶ اسفند محدود (هزینهٔ سالانه ۴۱٪) · ۲۸ فروردین مؤثر نیست (اعمال دور)
گزینه‌های دیگر این سررسید (جدول کوتاه یا نمودار، D6)

▸ جزئیات محاسبه                                                   ← requirement 11, collapsed
   بیشترین حفاظت ریاضی، زیان صفر، کمترین زیان ممکن (بدترین حالت، قیمت صفر)، وضعیت حل و خطا،
   نمونه‌های مرز کارا، برآورد مدل پیش از سررسید، جدول قراردادهای ارزیابی‌شده، معیارهای اثربخشی و آستانه‌ها
محاسبه برای روز سررسید و با اعمال موفق است، نه توصیه به خرید یا فروش. · راهنما
```

With no effective hedge the card opens with «در شرایط فعلی پوشش مؤثری برای وبملت نیست» and up to three reasons with
numbers (for example «نزدیک‌ترین قیمت اعمال قابل خرید ۲۲٪ زیر قیمت امروز است» and «هزینهٔ بیمه سالانه ۴۸٪ ارزش
سهم است»), then the expiry list with verdicts, then the details.

All figures in the example are illustrative (no fees); fees are included in the real answer.

### D9. Text and Telegram answer

The same order, at most about 12 lines: verdict, plan, the four facts, the drop table as one line per drop (10/20/30/50%),
the two entry-price lines, other expiries in one line, «جزئیات و نمودارها در کارت». No frontier samples, statuses or
gaps in the text. The persisted message text is this same text (one composer).

### D10. Units, rounding, wording (requirement 12)

- Totals in toman with a scale word and three significant digits («۲٫۴ میلیون تومان»، «۱۱۸ میلیون تومان»); exact
  values only in the details and in tooltips.
- Per-share prices (strike, ask, floor) in rial, as the market quotes them, always labelled «ریال».
- Percents with one decimal below 10% and none above; never «۰٫۰٪».
- No "(… ریال)" restatement except the holding amount the user typed.
- Each figure appears once in the main body; the details may repeat it with full precision.
- Banned words stay banned (OQ-410); «مؤثر / محدود / مؤثر نیست» are verdicts on stated thresholds, not advice
  (OQ-431).

### D11. Architecture fit

- **Domain** (`Financial/Options/Hedging`): `HedgeEffectivenessPolicy` (thresholds, a value object validated at
  construction), `HedgeAssessment` (metrics, verdict, reasons) and `HedgeAssessor` (pure: request, costs, expiry plan,
  hedge → assessment, using `StrategyScenarioCalculator`), `HedgePresentation` (main plan per expiry, default expiry,
  whether the Pareto view is meaningful). No change to solvers, items, scale or the optimizer's objectives.
- **Application**: the use case assesses after `planner.PlanAsync` and maps a new payload **version 2**: per expiry
  `verdict`, `reasons`, `mainPlan` (a reference to the engine result plus its metrics), `scenarios`, `payoff`,
  `alternatives`; top level `displayExpiry`, `overallVerdict`. All version-1 fields stay, so the details section reads
  them unchanged. `OptionHedgeOptions.Effectiveness` with validation; the remote planner and the solver service are
  untouched (assessment is local and cheap: at most ~100 candidates × a few strikes).
- **Text**: `OptionHedgeTextComposer` rewritten for D9; `OptionHedgeWording` updated, banned-word tests kept.
- **Web**: `option-hedge-card.tsx` renders version 2 in the new layout; version-1 messages already saved keep the
  current layout. New `option-hedge-payoff-chart.tsx`; the frontier chart switches axes (D6) and is shown on the rule.
- **Billing, routing, chat questions, inputs**: unchanged. Credit rule unchanged (an answer with a hedge or with a
  verdict and reasons is a full answer; OQ-432 asks whether "no effective hedge" is charged).

### D12. What is not changed

The solver, the CP-SAT service, the objectives P1/P2/P3, the frontier sampling and certification, the 2 s cap, the
POST route, the inputs and questions, the contract table content, the switch `OptionAnalytics:HedgeEnabled`.

## Risks and limits

- The frontier is optimal for the zero-price loss, not for the drop scenarios; the main plan is the best **engine
  result** under D3, not a new optimum for R(−30%). A scenario objective in the solver would be a separate change
  (backlog).
- Thresholds are judgements; defaults come from typical Iranian put pricing (IV 40–60%: an at-the-money two-month put
  costs about 6–8% of value). They are configurable and listed in the details.
- Version-2 payloads are larger (payoff points, scenarios): about 2–4 KB more per answer.

## Open questions (owner decides)

| OQ | Question | Proposal | Alternatives |
|---|---|---|---|
| OQ-428 | Effectiveness gates and thresholds | G1 coverage ≥ 50%, G2 floor ≥ 80% of today, G3 annualised cost ≤ 30%, G4 R(−30%) ≥ 60%; spread > 15% warning | thresholds scaled by the share's 90-day volatility (−2σ stress instead of −30%) |
| OQ-429 | Default expiry | nearest ≥ 14 days with verdict مؤثر, else محدود, else none | lowest annualised cost among مؤثر expiries; keep nearest ≥ 14 days and only mark weak ones |
| OQ-430 | Main plan and alternatives | D3 (user constraint, else strongest مؤثر by R(−30%)); Pareto view only by the D6 rule, axes C₀ × R(−30%) | main plan = cheapest مؤثر candidate; keep the PR 67 axes |
| OQ-431 | Verdict wording vs neutrality (OQ-193/410) | «پوشش مؤثر هست / پوشش محدود است / پوشش مؤثری نیست» with the stated thresholds; no «بهترین/مناسب/پیشنهاد» | numbers only, no verdict word |
| OQ-432 | Credit for "no effective hedge" | charged as a full answer when a verdict with reasons is computed (the analysis was done) | free, like the emptiness cases |
| OQ-433 | Drop scenarios and payoff range | 10/20/30/50% drops; payoff −60% … +40% | 5/10/20/30/40%; range from the 90-day volatility |

## Acceptance criteria (draft)

- AC-1 The main body never states the zero-price loss for a partially covered plan; the details show it.
- AC-2 Every answer opens with one verdict line; «مؤثر نیست» and «محدود» always carry at least one reason with its number.
- AC-3 Coverage is always labelled «سهام تحت پوشش» and loss reduction «کاهش زیان در ریزش …»; they never share a label.
- AC-4 Cost if unchanged, annualised cost and cash needed are shown separately; for an out-of-the-money put C₀ equals
  the cash needed plus fees; for an in-the-money put C₀ < cash needed.
- AC-5 The default expiry follows OQ-429; a weak nearest expiry is never the headline while a later effective one exists.
- AC-6 With an entry price, capital preservation and profit protection are two separate statements (S ≤ E handled).
- AC-7 The drop table and the payoff chart agree with `ProfitLossAtExpiry` to the rial (goldens), including fees.
- AC-8 The Pareto chart appears only under the D6 rule.
- AC-9 Text/Telegram answer ≤ 14 lines; no solver status words or gaps in it.
- AC-10 Version-1 messages render as before.
- AC-11 Engine goldens G1–G11, property tests and the CP-SAT oracle pass unchanged (no engine diff).
- AC-12 Light, dark and 320–1280 px browser checks; banned-word tests over all new text.

## Plan sketch (Gate B)

1. Domain: policy, assessor, presentation + unit tests (goldens from hand-computed examples: OTM, ITM, partial
   coverage, thin book, entry above/below today).
2. Application: payload v2 mapping, options with validation, use-case tests; docs/option-hedge-optimizer.md.
3. Text composer + wording + tests (golden texts for effective / limited / none / entry).
4. Web: card v2 layout, payoff chart, frontier chart axes and rule, details section; v1 fallback; component tests.
5. Browser check (light/dark, 320–1280 px, picture), lint/typecheck, backend and frontend test suites.
6. PR into develop; CHANGELOG line under [Unreleased] (the switch is on, so the change is user-visible).

## Implementation record (2026-12-07)

- Domain: `HedgeAssessment.cs` (policy, metrics, verdict, reasons), `HedgePresentation.cs` (main plan, default expiry,
  alternatives, Pareto rule). Engine untouched.
- Application: payload version 2 (`OptionHedgeInsight`), `OptionHedgeOptions.Effectiveness` with validation,
  `OptionHedgeInsightMapper`; the open expiry follows the display expiry when there is one.
- Text: `OptionHedgeTextComposer` rewritten (verdict, plan, facts, drops, entry, other expiries, footer).
- Web: `option-hedge-insight.tsx`, `option-hedge-payoff-chart.tsx`, `option-hedge-options-chart.tsx`; version-1
  layout moved under «جزئیات محاسبه»; v1 messages keep the old card.
- Deviations: (1) a partially covering plan gets no worst-case figure in the entry answers (capital minimum loss and
  profit kept are null), since its worst case is the zero price (AC-1). (2) Payload grows by 6–86 KB on the test chain
  (proposal estimated 2–4 KB): every Pareto point carries its legs and worst case; the version-1 part is 58–193 KB.
- Verification: 140 hedge unit tests (Domain, use case, text), architecture tests, 26 card tests,
  `npm run test:option-hedge-answer-browser` (14 cases, light/dark, 1280–320 px, picture); evidence in
  `evidence/browser/`.
