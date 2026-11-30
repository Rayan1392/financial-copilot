# User Story: monthly production and sales quantity chart

## Feature Folder

`077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart`

## Layers / Area

Layers: backend | frontend | ops
Area: AI | FinancialData | Conversations | Billing | Telegram (rendered in the API) | Administration

## Priority

P1

## Complexity

L

## Depends On

076, 077, 113, 133, 158 (released)

## References

- `design-proposal.md` in this folder (revision 2, Gate A approved 2026-11-30) and its `mockup/` pictures
- `specs/POLICY-V1-FREEZE.md`; `specs/open-questions.md` OQ-229 to OQ-236; `specs/bugs.md` BUG-060 (separate change)
- Data model: `MonthlyReports`, `MonthlyReportLineItems` (read only); `MonthlySalesSourceSelection`
- Pattern for a new V2 capability: Feature 168, commit `024e420f`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an investor,
I want to see how much a company produced and sold each month, in its own unit, next to the same month of last year,
so that I can judge the trend of its operations apart from price changes.

## Business Context

The sales chart shows an amount of money, so a price rise hides a fall in quantity. The stored line items have the
quantities, and no answer shows their company totals. Web app, phone app and Telegram private chat get the new answer.

## Scope

- Unit and sum policy, read port and EF Core adapter, V2 capability, text answer, payload, billing, non-answers.
- Web and phone card with two views, image copy and share, follow-up buttons, symbol menu item.
- Telegram private chat (text and picture); Telegram channel handler text.
- Switch `ProductionSalesTrend:Enabled`, default off.

## Out Of Scope

- The sales chart, its snapshot, the product trend and BUG-060; unit conversion; `ServiceSales`; the V1 path.
- Report Discussion (162), analysis data pack (162/163), symbol card (156), starter card for this answer → `specs/backlog.md`.

## Functional Requirements

1. **Unit.** Per company, as in design 3.1. The unit is chosen from the two-year window also when the question asks for the
   last N months, so one company has one unit in all its answers from the same data.
2. **Sums.** Sum of `ProductionQuantity` and of `SalesQuantity` over the rows of that unit. Null is not added; all null is
   missing. Missing is never shown as zero.
3. **Window.** The Jalali year of the company's latest accepted product report and the year before. "Last N months"
   (1 to 12) pairs each month with the same month one year before. N above 12 gets the default window and says so.
4. **Latest month** is the month of the latest accepted product report. If it has no value in the unit, its tiles show «—».
5. **Changes.** (current − base) / base. No percent when a side is missing or the base is zero or negative. A cumulative
   change of a series needs every month from فروردین to the latest month in both years; otherwise the total is shown
   without a percent and a note names the missing months.
6. **Ratio.** Cumulative sales / cumulative production, under the same condition, per year; not shown otherwise.
7. **Notes.** Left-out units with their share of the sales amount (notice above the chart from 20 %); missing months; more
   than one product (the total can contain products used to make another product). No inventory statement and no advice.
8. **Routing.** As in design 3.4. The company comes from the existing entity resolution; unknown or ambiguous companies
   get the existing clarification.
9. **Non-answers.** One sentence, the «روند فروش ماهانه X» button, zero credits. Missing reports use the Feature 158 reasons.
10. **Billing.** `AiQuery.MonthlySalesTrend` (2 credits) for `Available` only.
11. **Switch off.** Every message has today's route and answer; no button or menu item for the new answer is shown. Stored
    answers of this type still render in the history.
12. **Telegram channel.** The internal question is «روند فروش ماهانه {symbol}» with the switch on and off.

## Data / Schema

Read only: `MonthlyReports`, `MonthlyReportLineItems`. No migration, no backfill, no seed change. The payload is stored in
the existing message response JSON.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | existing chat query route | unchanged | new optional `productionSalesTrendResult` | additive |
| GET | existing history routes | unchanged | the same optional field | additive |
| GET | existing capability availability route | unchanged | new optional `productionSalesTrend` (boolean) | additive |

## AI Query Path (if any)

Capability and route `production_sales_trend`, V2 only, gate-routed, Noavaran source; unavailable in the mode that has no
Noavaran data. No LLM call for the figures or the text.

## UI (if any)

- Views «مقایسه با سال قبل» (default) and «تولید در برابر فروش»; design 3.5 and `mockup/`.
- `/chat` card and phone card; switch, tooltip and number table usable by keyboard and touch; RTL; light and dark.
- Symbol menu item «تولید و فروش ماهانه» (text «روند تولید و فروش {نماد}»).

## Non-Functional Requirements

- One company and at most 25 months per read (24 and the report that fixes the window); parameters, no tracking,
  cancellation token, the project's command timeout. Database failure follows the existing executor error path, no charge.
- One structured log entry per answer: result, company id, unit, months, rows, share left out. No user text.
- Persian digits and Jalali month names through the existing formatters.

## Acceptance Criteria

- [x] AC-01 بکابل fixture (1404/01 to 1405/07): unit تن; 1404/01 production 416, sales 378; 1405/07 production 1,106,
      sales 937; cumulative change −22.4 % and −10.3 %; ratio 86.2 % → 99.6 %; «تعداد» rows left out with 0.19 % noted
      (exact share 0.1857 %; the approved text said 0.18 %, see the deviations in `tasks.md`).
- [x] AC-02 کگل fixture 1405/08: production 2,139,520 and sales 1,465,732.
- [x] AC-03 A company reported in کیلوگرم gets کیلوگرم. Spelling variants are one unit. No conversion takes place.
- [x] AC-04 Null, zero, return, unit-less, monetary and placeholder rows follow design 3.1.
- [x] AC-05 A left-out share of 20 % or more shows the notice above the chart; a smaller one a note below it.
- [x] AC-06 Routing table, switch on: «روند تولید و فروش X», «نمودار تولید X», «تولید X», «تولید ماهانه X» → new answer;
      «روند فروش ماهانه X», «چارت فروش X» → sales chart; «روند تولید گندله کگل» → product trend; rankings, disclosure
      lists, comparisons, named month, numeric condition and interpretation questions → today's route.
- [x] AC-07 Switch off: the same table gives today's routes and answers.
- [x] AC-08 End to end (fakes): question → payload → stored → history replay → 2 credits; non-answers cost zero.
- [x] AC-09 Telegram channel post is unchanged with the switch on and off. Private chat gets text and picture.
- [x] AC-10 Default view: two panels with one vertical scale, four tiles, ratio line, joint tooltip, number table.
- [x] AC-11 Second view: production and sales per month; the last 12 months on phones.
- [x] AC-12 No sideways scroll at 360 px; light and dark; a missing value is a gap with «—», not a zero bar.
- [~] AC-13 Image copy and share give the view on screen, at the fixed picture width. (Browser check done; real device open.)
- [x] AC-14 Follow-up buttons in both directions and the symbol menu item, only while the switch is on.
- [x] AC-15 No existing sales-chart test changes its expectation, except tests that ask the sales chart with a «تولید»
      text and switch on (listed in the report).
- [x] AC-16 Owner check on the running app with the switch on: بکابل, کگل, one کیلوگرم company, one service company.
      (Confirmed by the owner on 2026-11-30 on production, v1.44.0.)

## Assumptions

- `MonthlySalesSourceSelection` stays the owner of "which report is the product report of the month".
- The rule in `specs/README.md` against trends from raw line items gets an exception for this answer (OQ-236).
