# F196 local test fixes (BUG-140) — design proposal

Status: Approved — Gate A + Gate B approved by the owner 2026-12-09 17:34Z (card «تأیید طرح و برنامه», OQ-463..465 as proposed)
Feature: `196-option-decision-support` · Layers: backend, frontend · Area: AI, Options
Branch: `claude/project-thread-b13v9n` → `feature/196-option-decision-support` (no develop merge, no release)

## Source

Owner's local test on 2026-12-09 (worktree `C:\Source\fc-f196`, DB copy `financial_copilot_f196`, Primary mode,
15 of 30 live questions). Causes below were checked against the local DB (read only) and reproduced in unit probes.

## Findings and causes

| # | What the owner saw | Cause (checked) |
|---|---|---|
| 1 | «۲۰۰ میلیون تومان برای اختیار خرید وبملت … ۱۵ درصد رشد …» → «نمی‌توانم پاسخ بدهم» (semantic_stop), although both readings were right (contract_selection + scenario). | `HasListedOptionsAsync` compares the asked name with `ListUnderlyingSymbolsAsync`, which returns the company `TseSymbol` when set. 17 of 33 option underlyings have a Latin `TseSymbol` (وبملت → BMLT, فولاد → FOLD, شستا → TAMN, خودرو → IKCO …). «وبملت» is never "listed", so the plan is dropped. `ResolveUnderlyingAsync` (used by the answers themselves) already matches both names. |
| 2 | «با سرمایه یک میلیارد تومان در اختیار خرید اهرم برج ۹ کدام قرارداد را بخرم» → card without the capital and with all 3 expiries (no Azar filter). | (a) The detector treats «در اختیار» as the everyday phrase even when «خرید/فروش» follows, so the layer did not run first; the general interpretation handed the turn over. (b) In the handover branch the handed request is not kept as the turn's option request, so the frame slot that carries the selection inputs (`MetricSet`) is not written from it; the card ran with defaults (no capital, no month, goal assumed). The deterministic reading itself had capital = 1bn toman and month = 9. |
| 3 | Shadow mode logged no turn for the same question. | Same as 2(a): not in domain for the detector. |
| 4 | «می‌خواهم با اختیار خرید ۵۰۰ هزار سهم اهرم بخرم، بودجه ۳ میلیارد تومان»: the 500k shares are missing from «برداشت از پرسش». | The schema has no "shares to acquire"; `shares_held` (shares already owned) is also not a parameter of `contract_selection`/`position_sizing`, so a holding stated with a selection question is dropped. |
| 5 | «زمان داده» shows tonight's time with a price from 1405/08/20. | Card time = order-book time, else the quote row's `AsOf`. Locally the book never synced and the instruments sync moved `AsOf` to now while `TradingDate` stayed 2026-11-11. In prod the same mix can happen on a day the book sync fails. |
| 6 | «اگر ۲۰۰ درصد رشد کند چطور؟» after the card → «نمی‌توانم پاسخ بدهم». | Asked 25 minutes after the card; the conversation task state expires after 20 minutes (`ConversationTaskState:ExpiryMinutes`, all answers). Inside 20 minutes the follow-up is read (unit test through the real gate). **Not a bug; no change proposed.** Retest inside 20 minutes. |
| 7 | Intent call timeout 2500 ms always expired from the owner's PC (8000 ms worked, ~5 s); the 800-token output cap was hit once on a two-intent question; a turn can call the model twice (detector, then handover). | Design values (C9, configurable). |
| 8 | «صندوق اهرم» read as one symbol. | Fixed by PR 110 (develop); not repeated here. |

## Proposed fixes

1. **Listed underlying by either name.** New reader method `IsListedUnderlyingAsync(name)` (default interface member
   falls back to today's list, so test fakes keep working); the EF reader matches instrument `Symbol` or company
   `TseSymbol`, normalized, like `ResolveUnderlyingAsync`. `HasListedOptionsAsync` uses it. This also fixes the same
   check in the F170 volatility, F172 screen and F188 weak-hedge rules for those 17 underlyings (they live in the same
   method).
2. **«در اختیار خرید/فروش/معامله» is an option word.** The everyday exception applies only when the next word is not an
   option word. Corpus rows added; detector misses may not grow.
3. **Handover keeps its request.** The handed analytics/comparison request becomes the turn's option request, so the
   frame carries the selection inputs exactly as on the direct path. Regression test through the real gate with a
   handover interpretation.
4. **Shares.** `shares_held` added to `contract_selection` and `position_sizing`. New parameter `shares_to_acquire`
   (OQ-463): with goal «acquire_underlying» the card states the number of shares asked, the contracts that number needs
   (shares ÷ contract size, rounded up) and whether the budget covers it; it never replaces the budget. Shown in
   «برداشت از پرسش».
5. **Data time.** The card and text show the price's trading date next to the spot («قیمت پایه … · روز معاملاتی …»);
   «زمان داده» = order-book time when the book is current for that trading date, otherwise «قیمت پایانی روز …» (no
   clock time). Payload field added (version unchanged; additive).
6. **One model call per turn (OQ-464).** When the detector entry already called the model in this turn, the handover
   reuses that analysis instead of a second call.
7. **Timeout and output cap (OQ-465).** Proposal: `SemanticIntent:TimeoutMilliseconds` default 2500 → 6000 and `SemanticIntent:MaxOutputTokens`
   800 → 1200 (two-intent readings used 503–800). Prod latency is unknown (OpenAI from the Linode host); the Shadow
   turn log there would confirm before Primary.

## Out of scope

Task-state expiry (finding 6), «صندوق اهرم» (PR 110), the Latin `TseSymbol` shown in answer titles («… — BMLT») on
develop answers (F168/F170): a separate bug on develop, proposed to the owner apart from this change.

## Tests / done

Unit: reader fake with a Latin `TseSymbol`; detector rows for «در اختیار خرید»/«در اختیار دارم»; gate test with a handover
that keeps capital + month 9; plan tests for `shares_held`/`shares_to_acquire`; payload/text/card tests for the price
date. Corpus counts not worse. Then the owner retests the same 4 questions locally (≤ 6 live questions).
