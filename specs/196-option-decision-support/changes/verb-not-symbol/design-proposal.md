# Design proposal: verbs read as a symbol in option questions, and the hedge reading of a put-selection question

Status: **Approved — Gate A**, owner 2026-12-14 (card «انتخاب قرارداد» 11:45Z for F2; «تاییده» 11:47Z for the rest)
Bug: BUG-151 (provisional number; next free in `specs/bugs.md` on 2026-12-14)
Layers / Area: backend · AI (Semantic Intent options pack, option fixed rules)
Depends on: 168, 188, 196 (+ BUG-142, BUG-145)

## 1. What happened (prod v1.105.0, SEMANTIC_INTENT_MODE=Primary, selection on)

| # | Question | Context | Answer | Expected |
|---|---|---|---|---|
| A | «میخوام اختیار خرید بگیرم» | fresh, 11:21 UTC | `semantic:option_comparison`, entity_not_found «نماد «بگیرم» را … پیدا نکردم» | Understand "I want to buy a call", ask which share (free) |
| B | «با ۳۵ میلیون تومان کدام اختیار فروش وبملت را بگیرم؟» | inside a hedge conversation, 10:04:00 UTC | hedge answer again | contract selection (puts of وبملت, 35M toman budget) |
| B' | same question | fresh conversation, 10:04:25 UTC | option_selection | — (correct) |

Admin semantic-intent log (`GET /api/v1/admin/ai/semantic-intent/turns`, read 2026-12-14):
- A: entry Detector, outcome **FastPath**, 0 model calls.
- B: entry Detector, outcome Planned, path **Deterministic**, fallback **timeout**, primary `hedge`.
- B': path Llm, primary `contract_selection`.
- Since 2026-12-10: 12 model readings, latency 3.7–7.0 s, one timeout (8.15 s against the 8,000 ms cap).

## 2. Causes (reproduced with the real rules in a unit probe on develop 95d4444)

**A.** `OptionComparisonIntentRules.TryMatch` (Feature 168) keeps every unknown word as the company: «میخوام» is a filler,
«اختیار خرید» is the view, so «بگیرم» becomes `CompanyText`. «بخرم» is a reject word there, «بگیرم» is not. The detector
(`OptionDomainDetector`) sees no complexity signal («بگیرم» is not a decision word), so the layer takes the **fast path**
and the fixed rule's request runs. The BUG-145 rewrite then ran (the ~2,000 tokens on the card) and found no company, so the
not-found reply stayed. The F178/BUG-145 leftover-word resolver cannot help: the mention is one word and is no catalog key.

**B.** Two fixed-rule readings call this a hedge:
1. `OptionHedgeIntentRules.TryMatch`: «اختیار فروش» + «بگیرم» = `buysPut` (owner rule of 2026-12-08: «برای وبملت چه اختیار
   فروشی بخرم» is a hedge question). «کدام» is only a filler there, and «۳۵ میلیون تومان» is read as the **value of the
   holding** (`Amount`, `HasHolding = true`), although nothing says the user owns وبملت. It is a budget.
2. `OptionDeterministicExtractor` (the layer's fallback when the model fails) follows the same reading → `hedge`.
In the fresh conversation the model answered in time and read `contract_selection`, which replaced the gate. In the hedge
conversation the model call timed out, so the fixed-rule fallback answered: hedge again. The hedge context itself was not
the cause (the same fallback would give hedge in a fresh conversation); it only made the repeat visible.

## 3. Proposed fix

### F1 — a verb is never a symbol (A)
- One owner list `OptionVerbWords` (Application, options): first-person buy/take/trade verbs and their spoken forms —
  «بگیرم، بگیریم، میگیرم، می‌گیرم، بگیره، بخرم، بخریم، میخرم، بزنم، معامله کنم، داشته باشم، وارد شم/شوم».
- Feature 168 rule: these words are consumed (never company text). «اختیار خرید بگیرم» → company null.
- Detector: these words are a **decision** signal, so the layer reads the question with the model instead of the fast path.
  The model reads `contract_selection` without an underlying → BUG-142 path: the selection answer asks for the share free of
  charge and keeps any capital/expiry said; the bare symbol reply then completes it.
- If the model fails, the fixed-rule fallback gives chain_view with no company → today's free «which share?» question.
- The ask-for-share reply adds a free chip «نمادهای دارای اختیار خرید/فروش» (Feature 188 part A underlyings list), as the
  coordinator suggested. (OQ-a)

### F2 — money without a holding is a budget, not a holding (B)
- `OptionHedgeIntentRules.Read`: an amount is the holding value only next to a holding cue («دارم»، «سهامم»، «ارزش سهام/
  پرتفوی»، a share count). Otherwise «با X تومان» is the budget/capital.
- `buysPut` with a choice word («کدام، کدوم، چه … را/ی بگیرم/بخرم») **and no holding** is a contract-selection question, not a
  hedge: the hedge rule returns null; the layer (model or fixed fallback) reads `contract_selection` with side put and the
  budget. With a holding («۱۰۰ هزار سهم وبملت دارم، کدام اختیار فروش را بگیرم؟») it stays a hedge, as today.
- `OptionDeterministicExtractor` uses the same rule, so a model timeout gives the same answer as a successful reading.
- This narrows the owner's 2026-12-08 rule; owner chose selection on 2026-12-14.

### F3 — not changed here, noted
- Model reading timeout: one of 12 readings exceeded 8 s; p50 ≈ 5 s. No change proposed now (BUG-142 already raised it from
  6 s to 8 s). With F2 a timeout no longer changes the answer type. (OQ-b: raise to 10 s or keep and watch.)

## 4. Tests planned (Gate B)
- Rule tests: «میخوام اختیار خرید بگیرم», «اختیار فروش بگیرم», «اختیار خرید اخابر بگیرم» (company اخابر), «اختیار خرید
  بگیرم یا نه» etc.; no verb ever in `CompanyText`.
- Detector: verb → Complex. Coordinator/gate test: fast path not taken; Primary with scripted model → selection asks share.
- Hedge rules: reel question (no holding) → not hedge, deterministic → contract_selection put, budget 35M toman; with
  «۱۰۰ هزار سهم وبملت دارم» → hedge. Existing F188/BUG-131/BUG-139 hedge tests unchanged.
- Regression over the F196 offline corpus (211 rows) with 0 firm money errors.

## 5. Out of scope
- Other verb-as-symbol cases outside the option rules (monthly/quarterly rules): backlog item with the BUG-145 follow-up.
- Changing the model prompt.

## 6. Open questions
- OQ-a: add the underlyings chip to the ask-for-share reply? Recommended yes (free).
- OQ-b: timeout 8 s kept? Recommended keep and watch.
- DECIDED 2026-12-14 11:45 UTC (owner, card): «کدام اختیار فروش X را بگیرم» with money and no holding → contract selection (F2 as proposed).

## Side finding
`dotnet restore` now fails on develop with NU1902/NU1903 (warnings as errors) for Microsoft.Extensions.Identity.Core /
Microsoft.AspNetCore.Identity.EntityFrameworkCore 10.0.13 (new advisories GHSA-fq9x-gv3c-8fxr, GHSA-47j5-f64q-w7xc). CI
restore may fail the same way until the packages are bumped. Not part of this bug.
