# Change: hedge input form (symbol + share count or amount → hedge question in chat) (Feature 188)

Status: **Approved** — Gates A and B together, by the owner on 2026-12-08 (card «تأیید طرح و برنامه»); OQ-435..437 as proposed. Scope addition the same day by the owner's own messages (see «Additions»).

## Feature Folder   `188-protective-put-planner/changes/hedge-input-form`
## Layers / Area    frontend · backend (small additive API field, catalog slot kind) · AI (question catalog)
## Priority         P1
## Complexity       M
## Depends On       188-protective-put-planner (part A underlyings list, part B hedge answer v2), change hedge-beta-launch (v1.75.0)
## References       src/backend/FinancialCopilot.API/Controllers/MarketOptionsController.cs (`GET /api/v1/market/options/underlyings?detail=true`), src/backend/FinancialCopilot.Application/FinancialData/Options/Analytics/OptionUnderlyings.cs, src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionHedgeChat.cs (OptionHedgeIntentRules, OptionHedgeSpec), src/backend/FinancialCopilot.Application/AI/Orchestration/AskableQuestions/*, src/frontend/src/components/app/new-chat-home.tsx, src/frontend/src/components/mobile/question-catalog-sheet.tsx, src/frontend/src/lib/chat/option-underlyings.ts, specs/open-questions.md (OQ-193, OQ-403, OQ-405)

## Request (Kamran, 2026-12-08)

> برای پوشش ریسک سهم این استوری رو گذاشته تحلیل اپ. کاربر بتونه نماد رو انتخاب کنه (قابل جستجو) تعداد سهام رو بزنه (اگر
> مبلغی بود با توجه به سرمایه تعداد سهامی که میتونه بخره با کسر کارمزد خرید 0.4 درصد کاملا حدودی و روند شده لازم نیست تعداد
> دقیق حساب کنی) پرسش پوشش ریسک رو براش تولید کنه و در چت ارسال کنه.

The TahlilApp story shows a small form: «نماد سهم» (search box), «مبلغ سرمایه‌گذاری» (rial), button «مشاهده پیشنهاد».

## Today

- The catalog question «پوشش ریسک سهام ‹نماد› با اختیار فروش» (slot `symbol`) opens the general symbol picker, which
  lists every symbol, not only those with puts. The question it sends has no holding, so the answer is a free
  clarification («چند سهم دارید؟») and the user must type again: two turns for one answer.
- The chat already reads «پوشش ریسک ۲۰۰ هزار سهم وبملت» (shares) and money amounts with a unit (`amt`, read as market
  value, OQ-405). It does not know a fee-adjusted "money I will invest" reading.
- `GET /api/v1/market/options/underlyings?detail=true` (free, read-only) lists underlyings with `activePuts`; it does
  not carry the underlying's price. The price is in `OptionUnderlyingQuote(LastPrice, TradingDate, ObservedAt)`.

## Proposed design

### D1 — One form, opened from the hedge question (web and phone)

The hedge catalog question gets a new slot kind `hedge`. Choosing it opens the **hedge form**, not the general
picker: a popover/dialog on the web chat home, the same panel inside the phone catalog sheet (like the symbol picker
today). The Telegram button keeps today's behaviour (example question, then the free holding question).

Form fields, top to bottom:

1. **نماد** — searchable combobox (symbol or company name, two letters or more), limited to underlyings with at least
   one unexpired put (`activePuts > 0`). Under the chosen symbol: «آخرین قیمت: ۲٬۴۸۰ ریال (۱۷ آذر)».
2. **مقدار داشته** — a two-way switch «تعداد سهم» / «مبلغ»:
   - تعداد سهم: whole number, Persian or Latin digits, thousands separators allowed.
   - مبلغ: number + unit switch «تومان / ریال» (D4). Below it, live: «حدود ۱۹۹ هزار سهم با آخرین قیمت و کارمزد خرید
     حدود ۰٫۴٪».
3. Button **«ارسال پرسش به چت»** with the cost line «هر پاسخ پوشش ریسک ۳ اعتبار».

No «پیشنهاد», «بهترین», «مناسب» anywhere (OQ-193 / D1 of the plan): the button sends a question, it does not promise a
recommendation, unlike the partner's story.

### D2 — The question that is sent

The form builds one plain Persian question and sends it like a typed message (the user sees it in the thread):

- shares: «پوشش ریسک ۲۰۰٬۰۰۰ سهم وبملت با اختیار فروش»
- amount: the estimated share count from D3, the same sentence. The amount itself is not sent; the share count is
  what the hedge engine needs, and the answer then shows the real value of that holding.

A test pins that every sentence the form can build is matched by `OptionHedgeIntentRules.TryMatch` with the same
symbol and share count, so the form can never send a question the chat reads differently.

### D3 — Amount → share count (approximate, as asked)

`shares = roundDown( amountRial / (lastPrice × 1.004) )`, where 0.4% is the buy fee the owner gave (a frontend
constant, not the exact broker fee). Rounding: **down to three significant figures** (199,203 → 199,000; 8,765 →
8,760; 452 → 452), so the estimate never buys more than the money allows and reads as a round number (OQ-435).
If the result is below one share, the form says the amount is less than one share at the last price and does not send.

### D4 — Price source

The detail rows of `underlyings?detail=true` gain two additive fields: `lastPrice` (rial) and `priceDate`, from the
same snapshot the hedge engine reads. Older clients ignore them. When a row has no price, the «مبلغ» mode is
disabled with «قیمت این نماد در دست نیست؛ تعداد سهم را بنویسید»; «تعداد سهم» still works (OQ-436 for the
alternative).

### D5 — Unit of the amount

Default unit **تومان** (Sapio's answers show toman), with a visible switch to ریال; the partner's story uses ریال
(OQ-437).

### Out of scope

Entry price, budget and loss limit fields (the chat already reads them as follow-ups); the symbol menu shortcut
«اختیار فروش X» opening the form (backlog); Telegram form; saving the holding; any change to the hedge engine or its
billing (3 credits per answer with contracts, clarifications free).

## Open questions (new)

| id | question | proposal | alternative |
|---|---|---|---|
| OQ-435 | Rounding of the estimated share count | down to 3 significant figures | down to 2 significant figures (199,203 → 190,000) |
| OQ-436 | Price for the amount → shares estimate | add `lastPrice`/`priceDate` to `underlyings?detail=true` rows | a separate `GET …/options/underlyings/{symbol}/quote` |
| OQ-437 | Default unit of the amount | تومان, switchable to ریال | ریال (like the partner's story) |

## Additions (owner, 2026-12-08, after Gate A+B)

- BUG-128: the hedge's own free question («چند سهم … دارید؟») is the clarification the chat shows (it reached `textAnswer` only).
- «برای وبملت چه اختیار فروشی بخرم» / «چه اختیار فروشی برای فملی بگیرم» are hedge questions: a put and a buy verb («بخرم»، «بخریم»، «بگیرم»، «خرید») with no other advice word; the answer stays the neutral hedge analysis. «فروشی» is read as «فروش».
- «پوشش ریسک نماد دبالک رو بررسی کن»: «نماد»، «بررسی»، «چک»، «ببین» … are hedge fillers.
- «پوشش ریسک» alone gets a free how-to-ask answer (new `OptionHedgeQuestion.Symbol`): an example sentence, the form in the question list, 3 credits per answer. The hedge capability's symbol slot becomes optional so the executor can ask.
- The release goes out right after the merge (owner: «بعد از آماده شدن مرج کن روی prod و تگ بزن»).

## Acceptance criteria

- AC-1 Choosing the hedge question opens the form (web and phone); the symbol list offers only underlyings with an unexpired put and is searchable by symbol and company name.
- AC-2 With a share count, the form sends «پوشش ریسک N سهم X با اختیار فروش»; the chat reads the same symbol and N (unit test over generated sentences, Persian and Latin digits).
- AC-3 With an amount, the form shows and sends the estimate of D3; with no price, the amount mode is disabled with the stated sentence; below one share, nothing is sent.
- AC-4 The form shows the 3-credit line and contains none of the banned words; disabled while offline or while a question is being sent; keyboard and screen-reader usable (combobox pattern, labelled fields), 44 px targets on the phone.
- AC-5 `underlyings?detail=true` rows carry `lastPrice`/`priceDate`; the plain list and the chat card are unchanged.

## Plan (for Gate B)

1. Backend: `OptionUnderlyingsRow` + price fields from the snapshot; API test; catalog slot kind `hedge` for the hedge question (Telegram keeps the example).
2. Frontend: `lib/chat/hedge-form.ts` (amount → shares, rounding, sentence builder, digit parsing) with unit tests; `HedgeQuestionForm` component shared by the web popover and the phone sheet; wiring in `new-chat-home.tsx` and `question-catalog-sheet.tsx`; component tests.
3. Backend test: generated sentences ↔ `OptionHedgeIntentRules`.
4. CHANGELOG `[Unreleased]` Added line; PR into develop; merge on your pick.
