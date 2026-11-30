# Design Proposal: monthly production and sales quantity chart

Status: Gate A and Gate B: Approved by the owner on 2026-11-30

Revision 2 (2026-11-30), after the owner's review: unit rule per company without a refusal threshold, wordings,
chart form and colors decided by the agent on the owner's request. This is the revision the owner approved.

Found after Gate A, while planning: `specs/README.md` has a core rule against trends from raw line items. The owner
accepted an exception for this answer on 2026-11-30 (OQ-236 a).

## Feature Folder

`077-ai-monthly-production-sales-trend-query/changes/production-sales-quantity-chart`

Layers: backend, frontend · Area: AI, FinancialData, Conversations, Billing, Telegram (rendered in the API)

References: Feature 113 (aliases this change replaces), Feature 133 (Telegram channel), Feature 076 (trend snapshot),
Features 129/136 (product trend), `specs/POLICY-V1-FREEZE.md`, `MonthlySalesSourceSelection`.

## 1. Request (owner, 2026-11-30)

- A new chart in the monthly production and sales feature: total monthly production quantity next to total monthly
  sales quantity, as grouped bars per month (reference picture: بکابل, unit تن, 1404/01 to 1405/08).
- Source: `MonthlyReports` and `MonthlyReportLineItems` of the single-month product report. Rows are added only when
  the unit of measure is the same; NULL values are not added. The unit may be تن, کیلوگرم or another one.
- Questions: «روند تولید و فروش {نماد}» and similar. The keyword is «تولید».
- The sales chart («روند فروش ماهانه {نماد}», «چارت فروش {نماد}», no «تولید») stays as it is and must not be mixed up.
- Second message: the colors need not follow the picture, and each month may stand next to the same month of the
  previous year (فروردین ۱۴۰۵ next to فروردین ۱۴۰۴). The agent decides both as designer and analyst.
- Second message, unit rule: the unit is chosen per company. For کگل the تن rows are added and any کیلوگرم rows are left
  out; for another company, whose report is in کیلوگرم, all کیلوگرم rows are added.

## 2. Findings

Data figures: local development database, read-only, 2026-11-30, accepted Noavaran `ProductSales` / `OutputType = 0`.

1. **Current routing is the opposite.** Feature 113 made «روند تولید و فروش» and «نمودار تولید و فروش ماهانه» aliases of
   the sales-amount chart ("not a request for a new production series"). «روند تولید» and «نمودار تولید» are aliases too.
2. **The Telegram channel depends on that alias.** `TelegramChannelMonthlyReportHandler` asks «روند تولید و فروش {symbol}»
   and publishes nothing unless the answer carries `MonthlyActivityTrendResult`. Moving the alias without changing the
   handler silently stops every channel post.
3. **The picture uses `SalesQuantity`.** بکابل 1404/01: production 416, `SalesQuantity` 378, `SalesAmount` 1,567,772
   (million Rial). The picture shows about 416 and 378. The request text says `SalesAmount`; see OQ-229.
4. **The picture does not follow the strict "all units equal" rule.** Every بکابل report also has a row with unit «تعداد»;
   in 7 of 19 stored months its `SalesQuantity` is 1. The picture adds only the تن rows. The «تعداد» rows are 0.18 % of
   the sales amount. The strict rule would leave those 7 months empty, in the owner's own example.
5. **Units are free text.** The same unit is written «تن» with or without a trailing space, «کیلوگرم» / «کیلو گرم» /
   «کیلو» / "kg", «رأس» / «راس». Some units are amounts of money («میلیون ریال», «ریال») or placeholders («سایر», «--»).
6. **Coverage of the per-company unit rule** (462 companies with a usable unit; monetary and placeholder units left out):

   | Share of the company's sales amount in its chosen unit | Companies |
   |---|---|
   | at least 95 % | 369 |
   | 80 % to 95 % | 51 |
   | 50 % to 80 % | 38 |
   | under 50 % (ساذری 31.8 %, مبین 41.6 %, خاذین 46.3 %, کتوکا 49.0 %) | 4 |

   306 companies have one unit only. 460 of 462 have a production quantity in the chosen unit, so they get a chart.
7. 77 companies report services only (`ServiceSales`), and 2 companies report no production quantity: no chart is possible.
8. **The stored snapshot cannot be used.** `CompanyMonthlyActivityTrendSnapshots.MonthlyProductionQuantity` is null for
   1,594 of 3,716 rows of 1405 (for بکابل in 1405/06 and 1405/07), adds rows without a unit, and checks the units of rows
   with a sales quantity only.
9. Reading the line items of one company for all stored months takes about 10 ms with the existing index. Accepted reports
   are unique per company and month. Stored data starts at 1404/01, so the picture's window (20 months) is all there is.
10. A production total can contain a product used to make another one (کگل 1405/08: 978,602 t concentrate and 1,051,890 t
    pellet), so production above sales does not prove a stock build-up. The answer must not state that.

## 3. Design

### 3.1 Quantity rule (Application, pure policy)

`ProductionSalesQuantityPolicy`, input: the line items of the accepted single-month product reports in the window.

1. Normalize the unit text: ي/ك, ZWNJ and whitespace, lower case, and one small spelling map (کیلو, kg → کیلوگرم;
   رأس → راس). No conversion between units (تن and کیلوگرم, عدد and هزار عدد stay different).
2. Drop rows without a unit. Rows with zero production and zero sales never decide the unit.
3. **The unit is chosen for each company on its own**: among its units with a production quantity in the window, the one
   with the largest absolute sales amount (ties: more months, then more rows). If no unit has production, the result is
   `NoProductionQuantity`. Monetary and placeholder units cannot be chosen. There is no minimum share (OQ-230).
4. Month value = sum of `ProductionQuantity` and sum of `SalesQuantity` of the primary-unit rows. Nulls are not added;
   when every value is null, the value is missing, not zero. Returns («برگشت از فروش») reduce sales, as reported.
5. The same unit for all months, so the bars are comparable. A month without a primary-unit row is a gap.
6. Rows of other units are left out and named in a note with their share of the sales amount. When that share is 20 % or
   more, the note is placed above the chart as a notice, because the totals then miss a material part of the company.
7. Results: `Available`, `NoUsableUnit`, `NoProductionQuantity`, `NoProductReport`.

### 3.2 Window and comparison

Current Jalali year next to the previous one, month by month, as in the sales chart: all 12 months of the previous year
and the reported months of the current year. Cumulative figures compare the same months of both years (فروردین to the
latest month). "Last N months" wordings (1 to 12) use the last N months, each next to the same month one year before; a
longer request gets the default window and says so.

### 3.3 Read side

Port `IProductionSalesQuantityReader` (Application); the EF Core adapter reads `MonthlyReports` and
`MonthlyReportLineItems` (provider Noavaran, `IsAccepted`, the `MonthlySalesSourceSelection` product report, one company,
the window), no tracking. No migration, no backfill, no snapshot change: figures are current right after each ingestion.

### 3.4 Routing (V2 only)

- New gate-routed capability `production_sales_trend`, tried in the V2 gate before the sales trend.
- Matches when the text has «تولید», names one company, and is one of: a trend or chart word (روند، نمودار، چارت); the
  phrase «تولید و فروش»; or plain «تولید X» / «تولید ماهانه X» (OQ-232). English: "production trend" / "production chart".
- A question about one named month («تولید مهر ماه کگل چقدر بود؟») or with a numeric condition keeps today's route.
- Never matches: no «تولید» in the text; a named product («روند تولید گندله کگل» stays the product trend); rankings
  («بهترین گزارش تولید و فروش»); disclosure lists; product comparison («محصول», «مقایسه»); statement reports; questions
  that ask for an interpretation («تفسیر», «تحلیل», «چرا»).
- The sales chart keeps every phrase without «تولید». The workflow's direct sales-trend branch must not override a
  `production_sales_trend` frame. The shared intent rules of the frozen V1 path do not change.
- Switch `ProductionSalesTrend:Enabled`, default off. Off = exactly today's behavior (rollback path).

### 3.5 Answer

- New payload `ProductionSalesTrendResult` (schema version, company, unit, months, latest month, change from the previous
  month and from the same month last year per series, notes, source), stored with the message and returned by the API,
  the history and the admin log.
- **Default view «مقایسه با سال قبل»**: two panels, «تولید» above «فروش», with the same months and the same vertical
  scale. Each panel has two bars per month: previous year and current year. Four tiles above: production and sales of the
  latest month (change from the same month last year) and of فروردین to the latest month (change from the same months).
- **Second view «تولید در برابر فروش»** (a two-way switch in the card): production and sales bars side by side for every
  month of the window, the form of the owner's picture. On phones it shows the last 12 months.
- One line: the sales-to-production ratio of the cumulative period for both years. It is a figure, not a statement about
  inventory (finding 10).
- Legend with totals («۱۴۰۴ (کل سال)»، «۱۴۰۵ تا مهر»), tooltip of both panels together, notes, and a table of all numbers.
  No number on every bar. No sideways scroll on phones. Image copy and share of the view on screen (Features 125/159).
- **Colors**: the first view uses the palette object of the sales chart (current year emerald, previous year gray), one
  shared owner in code. Production and sales are told apart by panel, so a third or fourth color is not needed, and "green
  = this year" keeps one meaning in Sapio. The second view has no year series, so it uses two other hues: production blue
  (#2563eb light, #3b82f6 dark) and sales amber (#b45309 light, #d97706 dark). The pair passes the color-blindness (ΔE 31
  and 30) and contrast checks on both surfaces. Emerald for production would contradict the first view. The light-theme
  gray has 2.5:1 contrast, as in the sales chart today; the table of numbers is the accessible equivalent.
- Text answer (API, fallback): latest month, changes, unit, notes. No statement about inventory, no advice.
- Follow-up buttons: «روند فروش ماهانه X» here; «روند تولید و فروش X» on the sales chart; symbol menu item (OQ-234).

### 3.6 Non-answers

`NoUsableUnit`, `NoProductionQuantity` and `NoProductReport` return a one-sentence reason and the «روند فروش ماهانه X»
button, with zero credits (OQ-231). Missing data reuses the Feature 158 coverage reasons.

### 3.7 Telegram

- Channel (Feature 133): the handler's internal text becomes «روند فروش ماهانه {symbol}», so the posts stay the same
  (OQ-233).
- Private chat: text answer plus a PNG of the default view from the existing server-side drawing code, because the same
  question returns a picture today.

### 3.8 Billing

Operation `AiQuery.MonthlySalesTrend` (2 credits), the price of the same question today (OQ-235). Non-answers are free.

## 4. Out of scope

- Any change to the sales chart, its snapshot or the product trend; unit conversion; a chart for `ServiceSales`;
  quantities since the start of the fiscal year; the V1 path.
- Report Discussion (162), the analysis data pack (162/163) and the symbol card (156) for the new answer: backlog. Today
  «روند تولید و فروش X» can be discussed (162) because the answer is the sales chart; after this change it cannot.

## 5. Risks

| Risk | Mitigation |
|---|---|
| Telegram channel posts stop | Handler text change in the same commit, tests with the switch on and off |
| Sales and production questions mixed up | One matcher with a table test of both phrase sets on the V2 path |
| Wrong totals from mixed units | The policy of 3.1 and its unit tests |
| The chosen unit misses much of a company (42 companies under 80 %) | Notice above the chart (3.1 item 6) |
| «تولید X» takes questions that had a figure answer | Named month and numeric condition stay; routing table tests |
| Production total read as final output (finding 10) | No inventory statement; a fixed note when there are several products |
| Provider unit text changes between months | One unit for the window; other months become gaps with a note |

## 6. Verification

Policy unit tests (بکابل figures of 1404/01 to 1405/07; کگل 1405/08 production 2,139,520 and sales 1,465,732; mixed, null
and zero rows; returns; spelling variants); routing tests; V2 end-to-end tests with fakes (no live LLM calls); Telegram
channel regression tests; frontend unit tests and browser pictures (light/dark, 360 and 1280 px).

## 7. Alternatives

- **Extend the snapshot table.** Faster reads, but needs a migration, a backfill of all months and a second unit rule.
- **Add a production series to the sales chart.** Two axes (billion Toman and tons); the owner asked to keep them apart.
- **Refuse below a share of 95 %** (revision 1). The owner asked for the per-company unit without it; a notice is enough.
- **Four bars per month in one plot** (production and sales, two years). 48 bars and four colors: neither the change from
  last year nor the production-sales gap is readable, least of all on a phone.
- **One linear timeline only** (the picture). No same-month comparison, although monthly production is seasonal
  (بکابل: فروردین is about 400 t, other months 1,000 to 1,600 t). Kept as the second view.

## 8. Open questions

None. OQ-229 to OQ-235 were answered on 2026-11-30. Found on the way and not part of this change: BUG-060.

Mockup with real بکابل data (1404/01 to 1405/07): `mockup/` (pictures). What it shows, as a check of the form: production
of the seven months fell 22.4 % and sales 10.3 %; sales to production rose from 86.2 % to 99.6 %.
