# Design proposal: count سلف (forward) trades in the monthly sales preview (BUG-168)

Status: Gate A approved by Kamran 2026-12-17 04:50 UTC (card «برای همه شرکت‌ها», OQ-604)

## Layers / Area

backend · FinancialData (Feature 205 sales preview); frontend · Feature 214 card KPI

## Problem (owner report 2026-12-17)

«فروش فولاد در بورس کالا این ماه چقدر بوده؟» answers «فروش داخلی و صادراتی ۰ میلیارد تومان … سلف (در برآورد نیست):
۶۲٬۰۱۱ میلیارد تومان … در این ماه فروشی در بورس کالا ثبت نشده است», while «محصولات فولاد در بورس کالا» shows ورق
sales of 184,198 billion toman with a last trade on 23 Azar 1405.

## Cause (read from prod admin API, 2026-12-17)

- Every IME trade of فولاد since 1404/09 has contract type «سلف»; spot (نقدی/نسیه) and export are 0 in every month.
- The 205 preview feeds the estimate with spot + export only («forward contracts are delivered later»), so فولاد shows 0
  and has no estimate. The 214 card counts every market, so the two answers disagree.
- The forward value is in fact the company's sales: فولاد Aban 1405 forward 65,110 bn vs Codal 69,629 bn (94%); فخوز
  16,254 vs 16,102. 18 of 121 mapped companies sell mostly (≥ 50%) by سلف: فولاد، فخوز، کچاد، ارفع، فخاس، فجر، کویر،
  فولاژ، ذوب، شگویا، هرمز، کاوه، شپترو، شاملا، فاهواز، فارس8، فخوز9، فارس20. Most get no estimate today.
- The 214 KPI «صادراتی / سلف» prints «۰٪ / ۱۰۰٪» as one bidi string; in RTL it reads as export 100%, which is wrong.

## Backtest (prod data, Dey 1404–Aban 1405, estimate = month value ÷ median past ratio to Codal, ≥ 3 past months,
months Shahrivar–Aban 1405)

| Base | Companies with an estimate | Estimates | Median error | Within 20% |
|---|---|---|---|---|
| Today: spot + export | 90 | 259 | 22.4% | 46% |
| **Proposed: spot + export + forward** | **96** | **286** | **21.6%** | **48%** |
| Forward only for forward-led companies | 96 | 284 | 22.9% | 46% |

فولاد with forward: errors 1%, 13%, 27%. Each company is still calibrated against its own Codal history, so a company
whose سلف is delivered later gets a lower ratio, and the existing stability rule still blocks unstable companies.

## Proposed change

1. 205 preview: the estimate's IME value = spot + export + forward (`ImeSalesPreviewQuery.SalesValue`, comparisons
   with previous month / last year, admin list order). No migration: the monthly aggregate already stores the forward
   group. `forwardValue` stays in the payload for the split.
2. Card and text: «فروش در بورس کالا» total with a split line «نقدی و نسیه X · صادراتی Y · سلف Z»; remove «(در برآورد
   نیست)»; the note says سلف counts as sales of the month it is traded in. The «no sales this month» line only when all
   three are 0.
3. 214 card KPI: two labelled values («صادراتی ۰٪» and «سلف ۱۰۰٪») instead of one «X / Y» string; text and picture too.
4. Tests: preview with forward-only company (فولاد-like fixture), backtest-shaped calibration, card text; 214 KPI.

## Alternatives

- Count forward by delivery month (`DeliveryDate`): closer to Codal's revenue timing, but needs parsing of a stored text
  field, a new aggregate key and a migration/rebuild; can follow later if errors stay high.
- Keep forward out and say «این شرکت در بورس کالا سلف می‌فروشد»: consistent but leaves 18 large companies without a
  preview.

## Open question

OQ-604: count سلف in the estimate for every company (recommended), only for forward-led companies, or keep it out?
