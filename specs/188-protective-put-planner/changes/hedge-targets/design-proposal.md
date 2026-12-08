# Change: hedge answer honours entry price, budget and a maximum-loss target (BUG-131)

Status: Approved 2026-12-08 (Gate A+B card «تأیید طرح و برنامه», OQ-445..447 as proposed). Owner addition 2026-12-08: a question without its symbol is understood, the symbol is asked and the rest kept. Implemented: all plan steps; release v1.83.0.

## Feature Folder   `188-protective-put-planner/changes/hedge-targets`
## Layers / Area    backend|frontend · AI|FinancialData
## Priority         P1
## Complexity       M
## Depends On       188 (parts A/B, investor-centric answer, hedge-answer-clarity)
## References       src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeChat.cs,
##                  OptionChatNumbers.cs, Domain/Financial/Options/Hedging/{ProtectivePutHedgeOptimizer,HedgePresentation}.cs,
##                  OptionHedgeInsightMapper.cs, OptionHedgeTextComposer.cs, option-hedge-insight.tsx, docs/option-hedge-optimizer.md

## Trigger (owner, 2026-12-08)

«۱ میلیون و ۹۰۰ هزار سهم وبملت قیمت خرید ۱۶۰۰ ریال بودجه ۳۰ میلیون تومان حداکثر زیان ۱۰ درصد» — can the hedge
answer this? Suspected (1) the question shape, (2) the stated maximum loss is not used in the analysis.

## Reproduction (OptionHedgeIntentRules.TryMatch, develop 35ab85c9)

| Wording | Read as |
|---|---|
| the owner's text as written | **no match** — no hedge or put word, so it never reaches the hedge answer |
| «پوشش ریسک » + the text | **900,000 shares** (not 1,900,000): «۱ میلیون» is read as an amount, then «و ۹۰۰ هزار سهم» overwrites it silently; entry 1,600 rial, budget 30M toman, loss 10% **from today's price** |
| «پوشش ریسک ۱۹۰۰۰۰۰ سهم …» | 1,900,000 shares, entry, budget, loss 10% from today's price |
| «… حداکثر زیان ۱۰ درصد از قیمت خرید» | same, loss baseline = entry |

Engine and answer (Optimizer step 3, HedgePresentation.MainPlanOf, insight v2):

- The optimizer already solves both targets per expiry: *budget* = maximum protection within the cash, *loss limit* = cheapest
  hedge whose worst loss stays within the limit. They are solved separately and never compared.
- The answer picks the **budget** plan as the main plan whenever a budget exists; the loss-limit plan is at most an
  unlabeled alternative. Neither the card nor the text says the target, whether it is met, or what meeting it costs.
- If the target cannot be reached (empty / infeasible result) the candidate is dropped silently.
- Loss limit defaults to today's price even when the user gave an entry price in the same sentence.

## Causes

| # | Cause |
|---|---|
| C1 | Intent needs a hedge/put word; a holding + symbol + «حداکثر زیان» + «بودجه» is not recognised |
| C2 | Compound numbers «N میلیون و M هزار» are not combined; a second holding number overwrites the first with no question |
| C3 | Loss-limit baseline defaults to today's price when an entry price is given |
| C4 | Answer has no "your target" part: budget plan wins, loss-limit plan unlabeled, infeasible target silent |

## Design

- **D1 Routing (OQ-445).** A message with a holding (shares or amount), a symbol and a loss target («حداکثر زیان/ضرر N
  درصد/تومان»), and no other advice word, routes to the hedge answer **only if the symbol has listed puts** (the existing
  `HasListedOptionsAsync` check for weak matches). The title still says «پوشش ریسک … با اختیار فروش», so the reading is
  visible. Budget alone is not enough (too generic).
- **D2 Numbers.** «۱ میلیون و ۹۰۰ هزار» (and «۲ میلیارد و ۵۰۰ میلیون») = one number: N×big + M×smaller when joined by «و»
  and the second multiplier is smaller. A second holding number never overwrites the first: it becomes the existing
  "unplaced number" question. No silent guess.
- **D3 Baseline (OQ-446).** If an entry price is given and the baseline is not said, the loss target is measured from the
  **entry price** (capital preservation); otherwise from today's price. The answer always names it: «حداکثر زیان ۱۰٪ نسبت به
  قیمت خرید ۱۶۰۰ ریال». If today's price is already more than the target below entry, say so: the target is not reachable
  by any put and the lowest reachable loss is shown.
- **D4 Targets block (first, under the verdict), per shown expiry, from engine results only:**
  - Target met within budget → «هدف شما برآورده می‌شود»: cash today (≤ budget), max loss at expiry. Main plan = the
    cheapest plan that meets the target (loss-limit result).
  - Target met only above budget → «با بودجهٔ ۳۰ میلیون تومان حداکثر زیان X٪ می‌شود؛ برای رسیدن به ۱۰٪ پول لازم امروز Y
    است (Z بیشتر از بودجه)». Main plan = budget plan; the target plan is one tap away (labelled «رسیدن به هدف»).
  - Target not reachable at this expiry → «با هیچ ترکیبی در این سررسید به ۱۰٪ نمی‌رسد؛ کمترین زیان ممکن W٪ با پول لازم
    V». Main plan = budget plan (or strongest if no budget).
  - Only budget, or only target: the matching single line.
  - Labels: plan chips «در بودجهٔ شما» and «رسیدن به هدف»; never «بهتر/بدتر/مناسب/پیشنهاد».
- **D5 Expiry choice (OQ-447).** With a target, the shown expiry is the nearest one with ≥ 14 days where the target is met
  within budget; if none, the existing rule, and the reason line says no expiry meets it. Other expiries keep their own
  target line; expiries are not ranked.
- **D6 Payload.** insight v2 gains optional `targets` (budgetRial, lossLimit {percent|amountRial, baseline}, per-plan
  `meetsTarget`, `withinBudget`) and plan kinds already exist; older answers render unchanged. Text composer mirrors D4.
- **Out of scope:** form fields for budget/target (backlog), engine changes (none needed), Telegram picture.

## Acceptance

- AC-1 The owner's sentence (as written, Persian/ASCII digits) routes to the hedge answer when وبملت has puts, and reads
  1,900,000 shares, entry 1,600 rial, budget 30M toman, loss 10% from entry.
- AC-2 «۱ میلیون و ۹۰۰ هزار», «۲ میلیارد و ۵۰۰ میلیون» parse exactly; two holding numbers ask instead of guessing.
- AC-3 Fixed snapshot tests for the three D4 cases (met within budget, met above budget, unreachable) incl. entry above
  today's price; numbers come from the engine, none hard-coded in logic.
- AC-4 Card and text show the targets block; switching plan/expiry updates it; reload shows the same answer; older
  payloads render.
- AC-5 Without a hedge/put word and without listed puts, the old route is kept; advice words keep their route.

## Plan

1. Parser: compound numbers, no overwrite, D1 routing, D3 baseline (+ unit tests incl. the owner's sentence).
2. Domain/presentation: main-plan rule D4, expiry rule D5, infeasible kept as "unreachable" (+ tests).
3. Insight `targets`, text composer lines (+ tests, fixture from a وبملت-like snapshot).
4. Web card targets block, plan chips, guide text (+ vitest, browser case).
5. bugs.md BUG-131, OQ-445..447, docs, CHANGELOG Fixed line; PR, merge, release (standing ask), tag command.
