# Feature 116 — Sales-Growth Symbol Scanner

Feature 116 is the governed list/screening path for symbols whose latest monthly sales have improved against a common comparison period. It is available through the existing `POST /api/ai/v1/query` facade and reuses the validated scanner table contract.

## Default comparison policy

When the user asks for positive sales growth without naming a baseline, the backend uses:

- baseline: `SameMonthPreviousYear`;
- comparison: strict `GrowthPercent > 0`;
- origin: `InferredDefault`;
- target period: the newest common monthly period meeting the configured coverage policy, unless the question names a month (below);
- sort: `GrowthPercent` descending, then symbol ascending.

The three governed baselines are:

| User meaning | Baseline | Displayed baseline |
|---|---|---|
| ماه قبل / previous month | `PreviousMonth` | Previous Month Sales |
| ماه مشابه سال قبل / YoY | `SameMonthPreviousYear` | Same Month Previous Year Sales |
| میانگین ۱۲ ماهه قبل | `AveragePrevious12Months` | Average Previous 12 Months Sales |

The average window contains exactly the twelve periods before the target month; the target month itself is never included. Missing, invalid, non-positive, or incomplete baselines are unavailable and do not create rows or infinite growth.

## Named month (change named-month-top-growth, 2026-12-15)

A Jalali month name in the question («در آبان», «آبان ۱۴۰۴», «آبان پارسال», «آذر امسال», «آبان‌ماه») becomes the plan's `TargetCommonPeriod` (`SalesGrowthRequestedMonth`). Without a year it is the latest such month not after today's Tehran date (on 1405/09/24 «آبان» is 1405/08 and «دی» is 1404/10). «مهر», «تیر» and «دی» count as months only after «در/ماه/برج/طی» or before a year or «ماه». The month words are removed before the basis and threshold are read, so «پارسال» there names the year, not the basis.

The named month is never swapped for another month. `ISalesGrowthCommonEvaluationPeriodSelector.Assess` reports its own coverage: Available at or above `MinimumCommonPeriodCoveragePercent`, Partial below it (rows of the companies that reported are kept), Unavailable when no company reported it. The table metadata carries `TargetPeriodRequested` and `NewestCompleteCommonPeriod`; the answer names the month and the basis month in words («رشد فروش آبان ۱۴۰۵ نسبت به آبان ۱۴۰۴») and suggests «… نسبت به ماه قبل» when the basis was inferred and the newest complete month when the named one is not fully reported.

A sales-growth superlative with nothing left that could be a company («بیشترین/بالاترین رشد فروش در آبان») is the market list (`LooksLikeMarketWideSuperlative`); «بیشترین رشد فروش فولاد» stays on the single-symbol route.

## Governed aliases and parameters

The semantic catalog owns aliases and comparison qualifiers. Common families include:

- sales growth: `sales growth`, `monthly sales growth`, `رشد فروش`;
- same-month previous year: `YoY`, `year over year`, `ماه مشابه سال قبل`, `سال گذشته`;
- previous month: `MoM`, `month over month`, `previous month`, `ماه قبل`;
- average baseline: `12-month average`, `average previous 12 months`, `میانگین ۱۲ ماهه`.

Thresholds are represented as positive, percentage, or multiple semantics. A multiple uses `CurrentSales / BaselineSales`; therefore `2x` is 100% growth. Strict and inclusive operators remain distinct (`>` versus `>=`). Persian/Arabic digits, decimal separators, percent signs, multiplication signs, Arabic letter variants, and ZWNJ spacing are normalized before resolution.

## Supported examples

| Example | Resulting route | Interpretation |
|---|---|---|
| `سهام با رشد فروش بالای ۳۰ درصد` | `screen_stocks` | Same-month previous year, `>30%` |
| `کدوما فروششون بهتر شده؟` | `screen_stocks` | Inferred same-month previous year, positive growth |
| `sales growth بالای 30 درصد` | `screen_stocks` | Mixed-language percentage filter |
| `سهام با رشد فروش حداقل ۱.۵ برابر میانگین ۱۲ ماهه` | `screen_stocks` | Average previous 12 months, `>=1.5x` |
| `بیشترین رشد فروش در آبان` | `screen_stocks` | Aban (named month), inferred same-month previous year, positive growth, highest first |
| `بیشترین رشد فروش آبان نسبت به ماه قبل` | `screen_stocks` | Aban vs Mehr |
| `رشد فروش ماه قبل` | clarification | Baseline is named but no discovery scope or threshold is supplied |
| `رشد فروش شغدیر` | `lookup_symbol_metrics` | Single-symbol lookup, not a discovery scan |
| `روند فروش ماهانه کچاد` | Feature 077 trend route | Chart/trend request |
| `ترکیب فروش محصولات کچاد` | Feature 075 product-mix route | Product-level mix |
| `رشد سود خالص شرکت‌ها` | generic financial-growth scanner | Net-profit growth, not sales growth |

Prompt text cannot introduce SQL, symbols, formulas, or financial values. Structured parameters are validated by the backend before execution.

## Web and Telegram

Web conversation messages persist the structured scanner response and reload the same ordered rows, values, evidence, and policy metadata. Telegram uses the same validated result, renders compact rows containing symbol/current sales/baseline/growth, and uses replay-safe `sgp1` pagination callbacks. Telegram does not calculate or re-query financial values during rendering.

## Dependencies and non-overlap

- `069` and `070` own symbol-level monthly-sales point/snapshot lookups; Feature 116 owns multi-symbol discovery.
- `075` owns product revenue mix; Feature 116 never treats product composition as symbol sales growth.
- `077` owns monthly production/sales trend and chart requests; Feature 116 returns a ranked scanner table.
- `015`, `072`, `073`, and `074` own semantic definitions, aliases, and direct-period registry behavior; Feature 116 adds no provider-specific alias or calculation source.
- `089` owns the Telegram AI adapter/channel boundary; Feature 116 only supplies its governed scanner result and pagination metadata.

All calculations read persisted normalized data. No synchronous external provider call is made from the AI query path.
