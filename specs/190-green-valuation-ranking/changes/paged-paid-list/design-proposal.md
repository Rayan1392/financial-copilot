# Change: paged, paid list of all-green shares

Status: Gate A: Approved by Kamran on 2026-12-07 (decision card «تأیید با پیشنهادها»: OQ-422–OQ-425 as proposed)
Feature: `190-green-valuation-ranking` · Layers: backend, frontend · Area: AI, Billing

## Request

Owner, 2026-12-07: «کدام سهم‌ها سه‌سبزند؟» costs 3 credits; the answer shows 5 shares at a time; each click on
«ادامه / بیشتر» charges 3 more credits.

## What changes today

| Today (v1.68.0, switch off) | After this change |
|---|---|
| 1 credit per answer | 3 credits per page |
| Text: the asked count (1–20) or 10 rows | 5 rows per page |
| Card carries every green share (≤ 100) and sorts in the browser | Card carries only the page's 5 rows plus the total |
| Sort selector reorders all rows for free | Order is part of the question; another order is a new (paid) question |

Sending all rows to the browser would give the later pages away for free, so the server returns one page only.

## Design

1. **Page in the question (stateless).** A page is a normal chat turn. The «بیشتر» button sends a visible question
   that names the range, e.g. «سهام سه‌سبز، ردیف ۶ تا ۱۰» (with the order word when it is not the default). The
   matcher reads «ردیف a تا b» / «a تا b» next to the green phrase as the offset. Nothing is stored between turns,
   the same text works in Telegram, history and a shared link, and a repeated click is just another question.
2. **Domain/Application.** `GreenRankingRequest(Order, Offset, PageSize = 5)`. The use case orders all green shares
   as today and returns rows `Offset+1 … Offset+5`, `Total`, and `HasNext`. Ranks stay global (6–10, not 1–5).
3. **Billing.** `GreenValuationRankingBillingPolicy`: 3 credits when the page has at least one row (`CreditsPerPage`,
   one constant). An empty result («امروز هیچ سهمی سه‌سبز نیست») or an offset past the end is free, as other answers do.
   The usual low-credit reply applies when the balance is under 3.
4. **Card.** Shows the 5 rows, «ردیف ۶ تا ۱۰ از ۲۳», and a button «۵ سهم بعدی (۳ اعتبار)» while `HasNext`. The
   button states the price so a click is never a surprise. The sort selector becomes order chips that ask a new
   question (page 1, 3 credits). The picture shows the page's rows, without buttons.
5. **Text / Telegram.** The text lists the page's rows and ends with «برای ۵ سهم بعدی بنویسید: سهام سه‌سبز، ردیف ۶ تا ۱۰».
6. **Data between pages.** Each page reads the current screen (cached 10 minutes). If the gauges refresh between
   clicks a share may move between pages; the page shows its valuation time. No snapshot is stored.

## Open questions (owner)

- **OQ-422 Count in the question.** «سه سهم سه‌سبز اول»: proposal shows 3 rows for 3 credits (a count above 5 is cut
  to 5 with the «بیشتر» button). Alternative: always 5.
- **OQ-423 Order chips.** Proposal: changing the order is a new question, page 1, 3 credits. Alternative: the chips
  re-sort only the 5 rows on screen, free.
- **OQ-424 Button wording.** Proposal: «۵ سهم بعدی (۳ اعتبار)». Alternative: «ادامه» with the price in a small line.
- **OQ-425 Last page.** A last page with fewer than 5 rows still costs 3 credits. Alternative: 3 credits only for a
  full page, otherwise proportional.

## Out of scope

- Turning the switch on (owner's production step, AC-10 of Feature 190).
- Stored snapshots for consistent paging; a «show all» purchase.

## Risks

- Moving the price from 1 to 3 credits needs the guide/credits text that shows prices, if any, to follow one
  constant (checked during Gate B).
- The offset text is parsed by fixed rules; Feature 189's rewrite must not turn «ردیف ۶ تا ۱۰» into a count.
