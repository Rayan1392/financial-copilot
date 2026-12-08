# Change: «راهنمای پوشش ریسک» — how to use the hedge and what each part of the answer means (Feature 188)

Status: **Approved 2026-12-08** (Gates A and B together, card «تأیید طرح و برنامه»; OQ-441 and OQ-442 as proposed) (numbered OQ-441/442 because BUG-127 took 438/439 first)

## Feature Folder   `188-protective-put-planner/changes/hedge-guide`
## Layers / Area    frontend (new public page, links) · backend (guide routes, link lines) · AI (product guide)
## Priority         P1
## Complexity       S
## Depends On       188 change hedge-input-form (v1.76.0)
## References       src/frontend/src/routes/funds-guide.tsx and src/frontend/src/lib/funds-guide/content.ts (the page pattern), src/frontend/src/lib/chat/option-hedge-insight.ts (the answer's labels), src/frontend/src/lib/chat/hedge-form.ts (the form's labels), src/frontend/src/lib/options-guide/content.ts (section «protective-put»), src/backend/FinancialCopilot.Application/AI/ProductGuide/ProductGuideContent.cs (section «hedge»), src/backend/FinancialCopilot.Application/AI/Orchestration/OptionGuideLine.cs

## Request (Kamran, 2026-12-08)

> یک راهنما هم برای استفاده از پوشش ریسک ایجاد کن. در صورت امکان برای بخش های مختلف پاسخ یک توضیح مختصر هم بده

With seven screenshots: the topic chips, the catalog row, the form (symbol list, share count, amount), the sent
question and a full answer for 561,000 shares of وبملت.

## Proposed design

### D1 — A public page `/hedge-guide`, «راهنمای پوشش ریسک»

Same pattern as `/funds-guide`: a top-level route outside `_app` (guests open it), static content in
`src/frontend/src/lib/hedge-guide/content.ts`, no API call, anchors per section, light/dark, phone layout. Every label
the page explains is imported from the answer's and the form's wording modules (`OPTION_HEDGE_INSIGHT`, `HEDGE_FORM`),
so the guide cannot drift from what the user sees (same rule as the options guide). No «بهترین / مناسب / پیشنهاد /
فرصت / تضمین» (OQ-193), checked by a test.

### D2 — Sections (draft text below, short on purpose)

1. **پوشش ریسک چیست** (`#what`) — 2 sentences + link to `/options-guide#protective-put` for the concept.
2. **چطور بپرسید** (`#ask`) — three ways:
   - the form: «پرسش‌هایی که الان پاسخ می‌دهم» → «پوشش ریسک» → نماد (only symbols with unexpired puts) → «تعداد
     سهم» or «مبلغ» (toman/rial; approximate share count at the last price after ~0.4% buy fee, rounded down) →
     «ارسال پرسش به چت»;
   - typing: «پوشش ریسک ۲۰۰ هزار سهم وبملت»، «پوشش ریسک ۵۰۰ میلیون تومان فملی»، «برای وبملت چه اختیار فروشی
     بخرم»; optional extras: «قیمت خرید ۲۰۰۰ تومان»، «بودجه ۵ میلیون تومان»، «حداکثر ۱۰٪ زیان»، «سررسید اسفند»;
   - cost: each answer with contracts 3 credits; the holding question and answers without contracts are free; the
     feature is experimental.
3. **بخش‌های پاسخ** (`#answer`) — one short item per part, in the answer's order, with the label as the user sees it:
   - **عنوان و خط اول** — holding, today's price and value, time of the order book used.
   - **حکم** («پوشش مؤثر هست / پوشش محدود است / پوشش مؤثری … نیست») — the verdict for the expiry shown, with
     «دلیل»; the thresholds are listed under «جزئیات محاسبه» → «معیارهای اثربخشی».
   - **«این پوشش» / «ارزان‌تر» / «کاهش زیان بیشتر»** — the plan shown and the alternatives in the same expiry.
   - **خط «خرید: …»** — contracts and count per leg, strike, and the price range taken from the sell side of the order
     book; more than one leg when one price level does not have enough volume.
   - **کف قیمت مؤثر** — the lowest price per share you end with at expiry after the put pays, net of premium and fees;
     «… زیر قیمت امروز».
   - **هزینه اگر قیمت ثابت بماند** — what the hedge costs when the share does not fall (premium + fees), its share of the
     holding's value and per year.
   - **پول لازم** — cash paid today, with fees.
   - **سهام تحت پوشش** — shares covered = contracts × contract size; never more than you hold, so a remainder may stay
     uncovered.
   - **جدول «اثر پوشش در ریزش قیمت تا سررسید»** — for drops of 10–50%: loss without the hedge, with it, and the
     reduction; the line under it says from which drop the hedge pays for itself.
   - **نمودار «سود و زیان در سررسید»** — dashed line without the hedge, solid line with it, marks «امروز», «خرید» and
     «کف»; hover/arrow keys show each price.
   - **«با قیمت خرید …»** (only when an entry price was given) — «حفظ اصل سرمایه» and «حفظ سود فعلی».
   - **سررسیدها** — one chip per expiry with its verdict; tapping one shows that expiry. Expiries are not ranked
     against each other.
   - **نمودار «گزینه‌های این سررسید»** — each point is one combination: cost if the price stays (x) vs loss reduction
     in the stress drop (y); the ringed point is «این پوشش». Shown only when there is a real trade-off.
   - **جزئیات محاسبه** — thresholds, the worst case at price zero, solver status, contract table.
   - **خط پایانی** — the calculation is for expiry day with successful exercise; not a buy/sell recommendation.
4. **پرسش‌های رایج** (`#faq`) — 5 short Q&As: why fewer shares are covered than I hold; why the real price may differ
   (wide spread warning, book time); why «محدود» even though the loss is reduced; what happens before expiry (figures are
   for expiry day; selling the put earlier is not computed); why 3 credits and when it is free.

### D3 — Links to the page

- Hedge answer card: its guide link opens «راهنمای پوشش ریسک» (`/hedge-guide#answer`); the options guide stays
  linked from the page's first section.
- Hedge form: a small «راهنمای پوشش ریسک» link under the send button.
- `/guide` (Feature 186) section «hedge»: the page added to its places; `ProductGuideRoutes.Known` gains
  `/hedge-guide`. (The Telegram-connect thread edits `/guide` too; I merge develop before the PR.)
- Chat/Telegram text of a hedge answer and the free «پوشش ریسک» how-to answer: the guide line points to
  `https://sapioai.ir/hedge-guide` instead of the options guide's protective-put section (OQ-441).
- Options guide section «protective-put» «در ساپیو»: one sentence linking to the new page.

### Out of scope

Screenshots/images inside the guide (the page uses text and the real labels; OQ-442); a Telegram-specific guide;
changes to the answer itself.

## Open questions (new)

| id | question | proposal | alternative |
|---|---|---|---|
| OQ-441 | Where the hedge answer's guide link goes | `/hedge-guide#answer` (the options guide is linked from the page) | keep `/options-guide#protective-put` and add a second link |
| OQ-442 | Pictures in the guide | text only, with the exact labels (no screenshots that go stale) | annotated screenshots of a sample answer |

## Acceptance criteria

- AC-1 `/hedge-guide` opens without login on web and phone, with sections «پوشش ریسک چیست»، «چطور بپرسید»، «بخش‌های پاسخ»، «پرسش‌های رایج» and anchors `#what`, `#ask`, `#answer`, `#faq`.
- AC-2 Every answer/form label the page names comes from the wording modules (test); no banned word (test).
- AC-3 The hedge card, the hedge form, `/guide` and the hedge chat text link to the page; `ProductGuideRoutes` knows it.
- AC-4 Existing guide/route tests stay green.

## Plan (for Gate B)

1. `lib/hedge-guide/content.ts` + `routes/hedge-guide.tsx` (+ tests: anchors, labels from wording modules, banned words, render).
2. Links: card, form, options guide sentence; backend `ProductGuideRoutes`, product guide «hedge» places, `OptionGuideLine` hedge URL (+ tests).
3. CHANGELOG `[Unreleased]` Added line; PR into develop; merge; release (owner's standing ask) and the tag command.
