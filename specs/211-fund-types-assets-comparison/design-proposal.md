# Feature 211 — Fund types list and total-assets comparison chart

**Status: Approved — Gate A and Gate B by Kamran on 2026-12-16 11:26 UTC (card «تأیید هر دو گام (A و B)»; OQ-562–566 as proposed)**

## Feature Folder   `211-fund-types-assets-comparison`
## Layers / Area    backend · frontend · telegram-gateway (text/picture only) · FinancialData · Conversations
## Depends On       187-fund-categories, 209-fund-total-assets
## References       specs/209-fund-total-assets/, specs/187-fund-categories/, `FundCategoryIntentRules`, `FundCategoryListCardBuilder`, `fund-category-list-card.tsx`, docs/domain-glossary.md

## Owner ask (2026-12-16)

After Feature 209 the owner checked «جمع دارایی صندوق‌های اهرمی/طلا/درآمد ثابت» on prod and asked for:

1. a list of the fund types (titles only);
2. a chart comparing the total assets of all fund types;
3. chat questions that reach these two answers.

## Discovery

- The 15 listed types live in `FundCategories.Listed` (Domain) with Persian labels and four families
  (Equity, FixedIncome/Mixed, Commodity, Other). Today «انواع صندوق‌ها» has no data answer; it falls to the
  product guide, which points to `/funds-guide`.
- `IFundCategoryCatalogReader.ReadAsync` already returns every classified fund of every type in one cached read,
  with `TotalAssets` / `TotalAssetsPeriodEnd` (latest Codal monthly report). So the comparison needs **no new query,
  no migration and no provider call**: it runs `FundCategoryListCardBuilder`'s assets rule once per type.
- `FundCategoryIntentRules.ParseRequest` accepts exactly one type phrase. «انواع» and «مقایسه» are not framing words,
  so «انواع صندوق‌ها» and «مقایسه جمع دارایی انواع صندوق‌ها» do not match any rule today.
- Fund counts per type on prod (MCP `list_funds`, 2026-12-16): سهامی عادی 161, شاخصی 9, بخشی 71, اهرمی 9, مختلط 8,
  درآمد ثابت 114, تضمین سرمایه 3, طلا 31, نقره 11, کالایی 2, املاک 11, جسورانه 24, خصوصی 7, فراصندوق 2, پروژه 5 (468).
  Project funds have no total assets stored; most venture funds have none either.

## Proposed design

Two new views of the existing `fund_category_list` capability (same switch `FundCategories:ChatEnabled`, same V2 rule
route, no LLM):

### A. «انواع صندوق‌ها» — types list

- Card: title «انواع صندوق‌ها (۱۵ نوع)», the type titles as chips grouped under their family heading. Titles only,
  no counts or amounts (owner: «فقط عنوان»).
- Each chip asks «فهرست صندوق‌های X» (the F187 answer, its own credit). A button under the chips asks the comparison.
  Link to `/funds-guide`.
- Only types with at least one fund are shown (today all 15).
- Free (no data cost; like a clarification). See OQ-562.

### B. «مقایسهٔ جمع دارایی انواع صندوق‌ها» — comparison chart

- Data basis **identical to Feature 209**: per type, the latest Codal monthly report of each fund, the type's own
  62-day window (OQ-548), amounts in billion toman. So the bar of «طلا» shows exactly the number of
  «جمع دارایی صندوق‌های طلا» (751,517 = same answer). See OQ-563.
- Card: summary «جمع همهٔ انواع» + «x از y صندوق», then one row per type, largest first: label, amount, share of the
  total (%), a horizontal bar scaled to the largest type, and coverage «۱۱۰ از ۱۱۴» (gold colour when not all funds
  are in). Horizontal bars because 15 Persian labels never fit under vertical bars without sideways scroll.
- Small types keep a minimum bar width; their number is always printed, so «تضمین سرمایه ۴۰۰» stays readable next to
  1.47 M.
- Types with no report in the window are not bars; one footer line names them («بدون گزارش ماهانه: پروژه (۵ صندوق)»).
- Tapping a row asks «جمع دارایی صندوق‌های X» (F209 answer, 1 credit).
- Subtitle gives the month range of all summed reports («آبان تا آذر ۱۴۰۵»); source and no-advice lines as in F209.
- Built with plain divs (no chart library): RTL-safe, no horizontal scroll at 300 px, same picture for Telegram.
- **Subset:** two or more named types («مقایسه جمع دارایی صندوق‌های طلا، درآمد ثابت و اهرمی») give the same card with
  only those rows and «جمع این سه نوع». See OQ-565.
- 1 credit, like one F209 answer. See OQ-562.

### C. Questions that reach them (deterministic rules, run before F187/F209 rules)

| Asks | Answer |
|---|---|
| «انواع صندوق‌ها», «انواع صندوق‌ها را نشان بده», «چه نوع صندوق‌هایی داریم؟», «صندوق‌ها چند نوع‌اند؟», «دسته‌بندی صندوق‌ها», «فهرست انواع صندوق» | A |
| «مقایسه جمع دارایی انواع صندوق‌ها», «جمع دارایی انواع صندوق‌ها», «جمع دارایی همهٔ صندوق‌ها», «نمودار دارایی انواع صندوق‌ها», «کدام نوع صندوق بزرگ‌تر است؟», «دارایی صندوق‌ها به تفکیک نوع» | B (all types) |
| «مقایسه جمع دارایی صندوق‌های طلا و درآمد ثابت», «مقایسه صندوق‌های طلا و اهرمی» (2+ type phrases + compare/asset word) | B (subset) |
| «جمع دارایی صندوق‌های طلا» (one type) | unchanged F209 |
| «انواع صندوق‌های سهامی» (type word + one family) | A, that family only |

- A word outside the framing list (or a fund name of the catalog) leaves the message to its route today, as in F187.
- «چه بپرسم؟» gets two questions: «انواع صندوق‌ها» and «مقایسه جمع دارایی انواع صندوق‌ها».
- Rule tests cover each wording above and the negatives («چند صندوق اهرمی داریم», «صندوق‌های اهرمی کاریزما»).

### Telegram

- A: text list grouped by family. B: the card as a picture (F191 answer pictures) plus a short text with the top
  types and the total. See OQ-566.

## Mockups

Project files `fund-types-comparison/screens/` (light/dark, desktop 760 px and phone 360 px; checked: no horizontal
scroll). Numbers of درآمد ثابت, طلا and اهرمی are the owner's prod answers; the rest are illustrative.

## Risks

- Coverage differs per type (جسورانه 6 of 24): the coverage column keeps it visible; the total is not «all funds».
- Funds with category Unknown are not in any bar; the summary counts only classified funds («۴۱۸ از ۴۶۳»).
- Number collision with other threads: 211 and OQ-562–566 were free at 2026-12-16 11:20 UTC.

## Open questions (proposed answers)

- **OQ-562** Credits: types list free; comparison 1 credit (all types or subset).
- **OQ-563** Window: each type keeps its own 62-day window so bars equal the single-type answers (alternative: one
  window for all types).
- **OQ-564** Types list shows titles only, grouped by family (alternative: flat list; or titles with fund counts).
- **OQ-565** Subset comparison of 2+ named types is in scope.
- **OQ-566** Telegram: comparison as picture + short text; types list as text.

## Out of scope

Comparison over time (monthly history per type), market value instead of Codal total assets, unclassified funds.
