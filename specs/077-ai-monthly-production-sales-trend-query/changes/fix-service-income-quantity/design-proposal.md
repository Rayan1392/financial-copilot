# Design Proposal: service income quantities in the production and sales chart (BUG-077)

Status: Proposed — not approved (2026-12-01); on hold

Owner, 2026-12-01: the unit of the خزامیا line is corrected in the data, and similar lines are reviewed by the owner. The
code rule below is neither approved nor rejected. Review list of the local data: `review-list.csv` (245 rows); query for
production: `docs/sql-queries/production-sales-quantity-review.sql`.

Stored corrections are not durable: a new revision of the same report is a new row. The مهر 1404 report of خزامیا was
replaced this way on 2026-11-16. The scheduled sync reads only the latest published month; a backfill reads older ones.

Layers: backend (text note only on the frontend payload) · Area: FinancialData · Complexity: S
Depends On: 077 change `production-sales-quantity-chart`, 175 (the title classifier)

## Problem

The owner found on 2026-12-01 that the chart of خزامیا shows sales of 5,766,695 دستگاه in مهر 1404. The line
«مواد اولیه درآمد ارائه خدمات» of that report has `Unit` «دستگاه», `ProductionQuantity` 0 and `SalesQuantity` 5,765,249.
The same line has the unit «کیلو گرم» in the stored reports from آبان 1404 on, so the unit of مهر looks like a reporting or
provider error. The policy adds every row of the company unit and does not look at what the row is.

Effect: the axis is stretched, the cumulative sales change is −99.6 % and last year's sales to production ratio 24,212 %.

## Findings (local database, 464 companies, 460 with an answer; read only)

The provider appends the report category to the title; «… درآمد ارائه خدمات» marks service income. Rules compared in a
script that repeats the policy:

| Rule | Companies changed | Harm |
|---|---|---|
| 1. Remove every service income line | 84 + 2 | Removes real toll production in 63 companies (تکنار 98.8 %, غمارگ 83.2 %, دامین 63.2 %); سخواف loses its answer; کتوکا changes unit |
| 2. Remove service lines without production | 24 | فباهنر: its production includes toll work. «تسمه ورق برنجی»: production 12,277, product sales 6,008, service sales 5,807 (together 11,815). Removing the service line makes its ratio wrong |
| 3. Rule 2, but keep a line the production can explain (proposed) | 19 | No production value, unit or answer changes in any company |
| 4. Only lines that had another unit in most months | 1 (خزامیا) | Does not correct چنوپا (1,849,424 against a production of 218,435 ورق) |

Largest changes of rule 3 (sales in the two-year window, before → after): خزامیا 5,810,506 → 45,257; چنوپا 1,849,424 → 211,386;
کفرا 53,762 → 33,910; فرآور 16,514 → 11,250; کماسه 290,689 → 259,374; غنوش 14,002,852 → 13,653,872; قزوین 131,811 → 130,220.
The other twelve change by less than 1 %.

خزامیا after the fix: مهر 1404 sales 1,446. فروردین to مهر 1404: 5,780,418 → 15,169.

## Design

1. A service income line of the company unit is left out of both sums when neither holds in the two-year window:
   - the line itself has a production quantity, or
   - a product line with the same name (title without the category) and unit has production, and the sales quantity of the
     service line is not larger than it.
   Export, return and discount lines are not touched.
2. The rule is applied before the unit is chosen.
3. The meaning of the title stays in one place: `NonProductLineClassifier` (Domain, Feature 175) gets the public questions
   "is this a service income line" and "its product name". Its present answer, and Feature 175, do not change.
4. `ProductionSalesRow` gets the title; the reader passes it. The rule itself is in `ProductionSalesQuantityPolicy`.
5. A note is shown when a left-out line had a sales quantity in the compared months:
   «ردیف‌های درآمد ارائه خدمات بدون تولید متناظر («…») در جمع فروش نیامده‌اند.» At most two titles, then «و N ردیف دیگر».
6. No migration, no payload version change, no new switch. Answers already stored in conversations keep their old figures.

## Scope

In: the rule above, the note, tests. Out: correction of the provider's data; the sales amount chart, product mix and Feature 175
(they use amounts or already leave service lines out); outliers of real product lines, for example لبن «گروه دوغ فروش
صادراتی» with sales of 250,000,000 تن in اردیبهشت 1404, which need a separate decision.

## Acceptance criteria (draft)

- With the rows of خزامیا, مهر 1404 is 1,446 sales and 3,373 production, and «مواد اولیه …» is named in the note.
- فباهنر, تکنار and سخواف give exactly the values of today.
- چنوپا does not contain the 1,638,038 service sheets.
- On the local database no company changes unit, production or status; the 19 companies above are the only changes.

## Owner decision

- کفرا: «تامین و اجرای کوره های قوس الکتریکی فولاد مبارکه» (19,852 تن, 37 % of its sales) has no product line of that name
  and is left out. Is it acceptable as installation income, or is it refractory sales that must stay?

## Risks

Low. A toll line whose name differs from its product line is left out; the note tells the reader. Rollback: revert the commit.
