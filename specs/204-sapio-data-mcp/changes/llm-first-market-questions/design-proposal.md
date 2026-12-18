# Design Proposal: Free-form market and Codal questions go to the model planner first

Status: Approved at Gate A by Kamran on 2026-12-18 (decision card, 15:53 UTC, «تأیید طرح برنامه‌ریز-اول»). Replaces the fixed-rule plan in `../symbol-trading-stats/` (BUG-172), which the owner rejected on 2026-12-18.

## Owner's goal (2026-12-18)

The F204 filter should remove Sapio's main weakness: it answers only pre-defined wordings. A user must not have to
type a menu item for Sapio to understand. Today almost every free question still goes down the old routes.

## Evidence

| Question (prod, 2026-12-18) | Reply | Cause (from code; prod log not read) |
|---|---|---|
| «نمادهایی که رشد فروش دو برابری نسبت به ماه قبل داشتند» | «برای پاسخ دقیق، لطفاً اطلاعات بیشتری … بنویسید» | The F116 sales-growth rule needs a digit before «برابر» (`MatchFeature116Threshold`: `\d+`). «دو برابر» fails, so the rule declines. The model path then ends in the generic clarification (`AiDialogueOutcomePolicy`). |
| «ارزش معاملات اخابر؟», «میانگین حجم معاملات 30 روز اخیر اخابر» | «معیار … را نمی‌شناسم» | One symbol + metric → `symbol_lookup`, which knows only the alias catalog (no volume/value/windows). The F204 expression engine has these, but only for whole-market lists. |

Common pattern: fixed rules and old capabilities decide first. The F204 model planner is only reached when a list word
matches (`MarketScreenPhrasing`). When a rule half-matches, the answer is a dead end, not the model.

## Proposal

1. **One planner for market and Codal data questions.** Every question about market or Codal data that no dedicated
   answer card takes *exactly* goes to one structured model call: the F204 planner (`LlmScannerQueryParser`, extended).
   This covers lists, filters, and the value of a figure for 1–3 named symbols. The planner writes a plan:
   - `mode`: `list` (screen) or `value` (figures for named symbols)
   - `symbols` (value mode), `universe`, `asOf`, `priceBasis`
   - `marketExpression` (F204 language). In value mode, `valueExpressions` are evaluated for each symbol
     (e.g. `value`, `avg(volume,30)`, `ta.rsi14`).
   - Codal conditions/values: monthly sales growth (MoM, YoY, ×12-month average), monthly sales, P/E, P/S, EPS, DPS
     where stored. «دو برابر» = 2 is the model's job, not a regex's.
   Deterministic code validates, runs and writes the answer (no free model text in numbers). It allows ≤1 repair call.
2. **Fixed rules become fast paths only.** A fixed rule (F116 sales growth, F199 technical lists, P/E lists…) answers
   when it fully reads the question. When it half-matches or fails, it hands the question to the planner. It never
   ends the turn with a clarification.
3. **No generic dead end.** The generic «اطلاعات بیشتری بنویسید» is not used for market/Codal questions. If the
   planner cannot read something, the reply names exactly what is missing («منظور از "قیمت" قیمت پایانی است یا
   آخرین قیمت؟»), at no charge.
4. **Dedicated cards stay.** Symbol card, technical overview, statements, shareholders, funds and options keep their
   routes when their own rule fully matches. The planner is the default for everything else in market/Codal data.
5. **Measured, not hoped.** The eval set grows from 46 to ~150 real prod questions (last 14 days of admin logs plus
   the owner's examples). It records reach (did it get to a real answer) and correctness. The switch
   `ChatScreener:PlannerFirst` goes on only after the eval passes (target: reach ≥ 90%, valid plans ≥ 95%).

## Cost and speed

One extra gpt-6-luna call (~$0.0007, ~2–5 s) for questions that today end in a dead end. Questions a fast path fully
reads stay as they are. Credits unchanged: list 2, with Codal condition 3. Value mode: 1 credit per symbol (proposed).

## Out of scope

Patterns/divergences, order-book queues, intraday data, free-text analysis (the paid «تحلیل» answer).

## Open questions (proposed answers)

- Value-mode credits: 1 per symbol, free if no data.
- Several symbols in value mode: up to 3 (like the comparison card).
- Questions outside market/Codal data (guide, account): unchanged routes.
