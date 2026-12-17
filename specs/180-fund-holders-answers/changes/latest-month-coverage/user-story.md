# User story: fund holders answers agree when the newest report month is thin

## Feature Folder   `180-fund-holders-answers/changes/latest-month-coverage`
## Layers / Area    backend|frontend · FinancialData
## Priority         P1
## Complexity       M
## Depends On       180-fund-holders-answers
## References       [design-proposal.md](design-proposal.md); `FundHoldersContracts.cs`, `FundHoldersCardBuilder.cs`,
##                  `FundHoldersTextComposer.cs`, `EfCoreFundHoldersQuery.cs`, `EfCoreGreenValueFundBuyersQuery.cs` (184),
##                  `src/frontend/src/components/app/fund-holders-card.tsx`, `src/frontend/src/lib/chat/fund-holders.ts`

Bug: BUG-169. Gate A: approved by Kamran 2026-12-17 09:29 UTC.

## Story

As an investor asking which funds hold, entered, left, bought or sold a share, I want every answer to read each fund's
newest monthly report the same way, so «کدام صندوق‌ها شگل دارند؟» and «کدام صندوق‌ها وارد شگل شدند؟» never contradict,
and I want the answer to say which months it is based on.

## Scope

1. **Full and partial months.** A report month is *full* when the number of funds with an active report in it is at least
   half of the largest such number among the newest six report months; otherwise it is *partial* (OQ-605).
2. **Window.** The window ends at the newest full month and holds N report months back from it (holders N=1, movements
   and overview N=3, a named count up to 6), plus every newer partial month (OQ-606). Older partial months inside the
   window stay in it and are marked partial.
3. **Each fund by its own newest report.** Holders, top holders and every list judge a fund by its newest report in the
   window (already the movement rule); the holders question now does too.
4. **Wording.** The text and the card say the basis: the funds on file in the window, how many funds' newest report is
   in each month, and that a newer partial month is not complete, e.g. «بر اساس آخرین گزارش هر صندوق: ۵۸۰ صندوق آبان
   ۱۴۰۵ و ۱۹ صندوق آذر ۱۴۰۵ (گزارش‌های آذر هنوز کامل نیست).» An older partial month gets «گزارش مهر ۱۴۰۵ فقط برای ۲۷
   صندوق ثبت شده است.» The no-holder sentence uses the window's fund count and the same basis.
5. **Card.** The per-month bars mark a partial month «ناقص»; the footer shows the basis line. Picture layout: the list
   count and the list hint never wrap under the heading; an empty list shows no hint.
6. **Feature 184 (green-value fund buyers)** reads one month through the same query; it uses the newest **full** month
   (one month's buys, not a mix of months).
7. The MCP `get_fund_holders` tool returns the same card (it calls the same use case); its new fields appear there too.

## Out of scope

Fetching more history (Mehr/Shahrivar reports for the funds that have none); a change to how a report's month is derived
from its period end; the Codal fetch.

## Acceptance criteria

- [ ] AC-1: With months Mehr 27 reports, Aban 588, Azar 19 (none of the Aban holders filed Azar), the holders question
      returns the 16 Aban holders, and the entries question shows the same 16 holders.
- [ ] AC-2: A fund that filed both Aban and Azar is judged by Azar in both answers.
- [ ] AC-3: With a full newest month the window and the result are unchanged from today (existing 180 tests pass).
- [ ] AC-4: The threshold is one named constant; a month with exactly half of the largest count is full.
- [ ] AC-5: The text names the basis months and counts; the no-holder sentence reads «در گزارش‌های ۵۹۹ صندوق …» with the
      window's fund count, never only the partial month's count.
- [ ] AC-6: The card marks partial months «ناقص» and shows the basis line; web card and picture show no overlap of
      «صندوق» with the hint or the next row (light and dark, Telegram picture width and 360 px web).
- [ ] AC-7: Feature 184 reads the newest full month when the newest month is partial; unchanged otherwise.
- [ ] AC-8: Card JSON stays backward compatible for stored messages (new fields optional in the web parser).

## Assumptions

- The month count is taken over all active monthly reports of the provider (funds of every type), the same set the
  window reads today.
- Six report months is enough history to find the largest month.
