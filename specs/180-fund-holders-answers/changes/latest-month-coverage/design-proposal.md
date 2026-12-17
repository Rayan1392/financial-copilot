# Design proposal — fund holders answers read a thin newest month as "the latest month"

Status: Gate A approved by Kamran on 2026-12-17 09:29 UTC (card «آخرین گزارش هر صندوق + ماه کامل», as recommended; OQ-605 and OQ-606 as recommended)

## Feature Folder   `180-fund-holders-answers/changes/latest-month-coverage`
## Layers / Area    backend|frontend · FinancialData (fund portfolio)
## Priority         P1
## Complexity       M
## Depends On       180-fund-holders-answers
## References       `FundHoldersCardBuilder.cs`, `FundHoldersTextComposer.cs`, `FundHoldersContracts.cs` (`FundHoldersWindow`),
##                  `EfCoreFundHoldersQuery.cs`, `src/frontend/src/components/app/fund-holders-card.tsx`, `src/lib/chat/answer-image.ts`

Bug id: BUG-169 (provisional; renumber if another thread takes it first).

## Report (owner, 2026-12-17)

- «کدام صندوق‌ها شگل دارند؟» → «در گزارش‌های ۱۹ صندوق ثبت‌شده، در آخرین ماه ثبت‌شده هیچ صندوقی شگل نداشت و معامله نکرد».
- «کدام صندوق‌ها وارد شگل شدند؟» → card «مهر ۱۴۰۵ تا آذر ۱۴۰۵»: 16 holding funds, entry 0, full exit 2, buy 0, sell 6,
  net −3.74 bn toman; per month Mehr 1 of 27, Aban 16 of 588, Azar 0 of 19.
- Card picture: «ماه ورود · وزن» overlaps «صندوق»; «صندوق» after each list count drops below its row.

## Facts checked (production, via the Sapio MCP `get_fund_holders`, 2026-12-17)

| Report month | Period end used | Funds with a report | Funds holding شگل |
|---|---|---|---|
| Mehr 1405 | 1405/07/30 | 27 | 1 |
| Aban 1405 | 1405/08/30 | 588 | 16 |
| Azar 1405 | 1405/09/21 | 19 | 0 |

All 16 holders' newest report is Aban; none of them filed Azar. Azar has not ended (today is 26 Azar), so the 19 "Azar"
reports are off-cycle reports (period end 1405/09/21), not month-end ones.

## Root cause

1. `FundHoldersWindow.For`: the holders question (`Holders`/`TopHolders`) reads **1** month; the movement questions read 3.
2. `EfCoreFundHoldersQuery` takes the newest N report months **by calendar**, whatever their size. The newest month is
   Azar with 19 reports, so the holders question reads only those 19 funds and finds nobody → `NoFundHolds`.
3. The movement card reads 3 months and judges each fund by **its own** newest report in the window
   (`FundHoldersCardBuilder`), so it sees the 16 Aban holders. Same data, two different "latest" rules → contradiction.
4. The text also says «۱۹ صندوق ثبت‌شده» because `fundsOnFile` is the funds of the window only.
5. Secondary: Mehr has only 27 reports (older history was not fetched for most funds), so «سه ماه اخیر» is really one
   full month of movement (Aban) plus two thin months; the card does not say so.

Layout: the picture is captured with `modern-screenshot` (SVG foreignObject). Text widths there differ slightly from
the live layout, so the tightly-fitted `{count} صندوق` span and the hint line wrap; the wrapped line overflows the
`min-h-8` heading row and overlaps the next line. The web card itself is probably fine (to be confirmed on a render).

## Proposed fix

A. **One "latest" rule for every fund holders answer: each fund's own newest report.**
   - A report month is *full* when its report count is at least half of the largest month count among the last six
     months (threshold a named constant). Azar 19/588 is *partial*; Aban 588 is full.
   - The window ends at the newest **full** month and covers N report months back from it, plus any newer partial
     month. The holders question (N=1) therefore
     reads Aban + Azar and judges each fund by its newest report: 16 holders for شگل; the 19 Azar filers count with
     their Azar report.
   - Movement questions keep N=3 with the same rule: Shahrivar–Aban (Shahrivar/Mehr are thin, see B), Azar added as partial.
B. **Say what the answer is based on.** Text and card footer name the basis, e.g.
   «بر اساس آخرین گزارش هر صندوق: ۵۸۸ صندوق تا آبان ۱۴۰۵ و ۱۹ صندوق آذر ۱۴۰۵ (آذر هنوز کامل نیست)».
   The no-holder sentence uses the same counts (no more «۱۹ صندوق ثبت‌شده» when 599 are on file).
   A thin older month (Mehr 27) gets a short note «گزارش مهر فقط برای ۲۷ صندوق ثبت شده است».
   The per-month bars mark a partial month («ناقص»).
C. **Picture layout.** `whitespace-nowrap` on the list count («۱۶ صندوق») and the list hint; let the heading row grow
   instead of a fixed `min-h-8`; hide the hint when the list is empty. Check light/dark pictures at the Telegram width
   and the web card at 360 px and desktop.
D. Tests: builder/query unit tests for a thin newest month (holders and movement agree), the full/partial threshold,
   text for both answers; a picture render test or screenshots for the layout.

No migration, no config switch, no Telegram gateway change. The MCP `get_fund_holders` tool shares the use case and gets
the same fix.

## Alternatives

- **Holders window = 2 months, no full/partial rule.** Smallest change and fixes شگل today, but a thin month at the
  start of next month (e.g. 1st of Dey with 5 reports) makes the movement «سه ماه اخیر» still mostly empty, and the text
  stays misleading.
- **Skip partial months entirely.** Simple to explain, but drops real, newer reports (the 19 Azar funds).

## Open questions (for the owner)

- OQ-605: Half of the largest month as the "full month" threshold — OK? (recommended)
- OQ-606: Keep counting a newer partial month's reports (recommended) or ignore partial months until they are full?
