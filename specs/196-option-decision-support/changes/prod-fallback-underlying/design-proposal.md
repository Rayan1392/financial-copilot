# BUG-142: option question answered «نمی‌توانم پاسخ بدهم» on prod (Primary)

Status: Approved — Gates A + B, owner card «تأیید طرح و برنامه» 2026-12-09 21:08Z (OQ-466, OQ-467 as proposed)

## Feature Folder   `196-option-decision-support`
## Layers / Area    backend · AI
## Depends On       196 (released v1.87.0)

## What happened (owner, prod v1.87.0, 2026-12-09 20:55Z)

`SEMANTIC_INTENT_MODE=Primary`, `OPTION_ANSWERS_SELECTION_ENABLED=true`.
«۲۰۰ میلیون تومان دارم و فکر میکنم وبملت ۱۵٪ رشد کند، کدام اختیار خرید؟» → generic Unsupported answer, 0 credits.
«می‌خواهم ۵۰۰ هزار سهم وبملت از راه اعمال بخرم، کدام اختیار خرید سررسید بعدی؟» → correct selection card.

## Reproduction (unit, exact prod text, Primary)

| Reading | Plan | Gate result |
|---|---|---|
| Model reads it (underlying وبملت, total_capital 200M, move 15%) | contract_selection **Execute** | option_selection ✔ |
| Model call fails/times out → fixed-rule fallback | contract_selection **NeedsInput** `underlying_missing`, money `role_unknown`, no move | **Unsupported** ✘ (same as prod) |

So the prod answer matches the fallback path. Most likely cause: the model call hit the 6000 ms limit (the
owner's PC measured 4–6 s per reading). To be confirmed on the admin tab «درک پرسش اختیار» (row: path
`deterministic`, fallback reason `provider:Timeout`). The second question works on the fallback too, because
«سهم وبملت» has a cue word before the symbol.

## Causes

1. **Fixed-rule reading finds the underlying only after a cue word** («اختیار خرید X», «سهم X», «نماد X», or a fixed
   rule's subject). «… فکر میکنم وبملت ۱۵٪ رشد کند …» has none, so no underlying.
2. **A NeedsInput primary step is dropped.** `RouteSemanticIntentAsync` routes only an `Execute` step; a step that needs
   one input returns null and the turn falls to today's route, which says Unsupported. Gate B addition G5 said the
   answer asks for the missing value and keeps the rest; that branch was never wired for the primary step.
3. **Money with «دارم» has an unknown role in the fallback** (G3: never assume a role). The model reads it as total capital.
4. **Move without «اگر»**: «فکر میکنم X ۱۵٪ رشد کند» is not read as the expected move by the fallback.
5. **Time limit**: 6000 ms with 4–6 s readings leaves no margin.

## Proposed fix

1. Fallback underlying: besides the cue rule, take a word of the question that is a **listed option underlying**
   (`IOptionMarketSnapshotReader.IsListedUnderlyingAsync`, both names), first such word wins. Needs the check to run
   before the plan (the extractor is static now; the check moves to the pack, which can be async).
2. NeedsInput primary step → a clarification turn: «برای کدام نماد؟» (or the missing input's question), with the
   understood values kept in the task state, so the next short reply («وبملت») completes it. No credit for the question.
3. Fallback money role: «N تومان دارم» / «سرمایه‌ام N است» → `total_capital` (OQ-466). Other amounts stay unknown.
4. Fallback move: «فکر میکنم/فکر می‌کنم/انتظار دارم/احتمالاً X N٪ رشد/افت کند» → expected move (signed).
5. Time limit 6000 → 8000 ms in code default and appsettings.json (OQ-467; 8000 worked from the owner's PC).
   Prod has no appsettings.json, so the code default applies there.

Tests: gate test with the exact prod text on both paths (model and timeout) must give option_selection; a NeedsInput
test (no symbol) gives the clarification and the follow-up «وبملت» completes it; corpus rows for the new fallback reads.

## Open questions

- OQ-466: may the fallback read «N تومان دارم» as total capital? (proposed: yes, only with «دارم/سرمایه»)
- OQ-467: intent time limit 8000 ms? (proposed: yes; the general answer path has its own limits)

## Out of scope

Latin TSE symbol in card titles («BMLT»), task-state expiry, prices.
