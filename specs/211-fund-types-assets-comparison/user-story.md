# User Story: Fund types list and total-assets comparison

Status: Gate A: Approved by Kamran on 2026-12-16 (card «تأیید هر دو گام (A و B)»)

## Feature Folder   `211-fund-types-assets-comparison`
## Layers / Area    backend · frontend · FinancialData · Conversations · Telegram
## Priority         P2
## Complexity       M
## Depends On       187-fund-categories, 209-fund-total-assets
## References       specs/211-fund-types-assets-comparison/design-proposal.md, specs/209-fund-total-assets/user-story.md, specs/187-fund-categories/user-story.md, docs/domain-glossary.md («Fund Category», «Fund Total Assets»)

## Story

As an investor I want to see which fund types Sapio knows and how large each type is (sum of the funds' total assets),
so that I can compare the types without asking one question per type.

## Scope

- FR-1 Types list: «انواع صندوق‌ها», «چه نوع صندوق‌هایی داریم؟», «دسته‌بندی صندوق‌ها», «صندوق‌ها چند نوع‌اند؟» answer
  with the titles of the types that have at least one fund, grouped (سهامی / درآمد ثابت و مختلط / کالایی / سایر). Titles
  only. «انواع صندوق‌های سهامی» / «انواع صندوق‌های کالایی» show that group only. Free (OQ-562).
- FR-2 Comparison of all types: «مقایسه جمع دارایی انواع صندوق‌ها», «جمع دارایی همهٔ صندوق‌ها», «کدام نوع صندوق
  بزرگ‌تر است؟», «دارایی صندوق‌ها به تفکیک نوع», «نمودار دارایی انواع صندوق‌ها». One row per type with total assets,
  largest first: amount (billion toman), share of the total, included/total funds. A summary gives the total and the
  coverage. Types with funds but no report in their window are named in one line. 1 credit (OQ-562).
- FR-3 Each type's number is the Feature 209 sum of that type (same reports, same 62-day window per type, OQ-563).
- FR-4 Subset: two or more type phrases with a compare or assets word («مقایسه صندوق‌های طلا و اهرمی», «جمع دارایی
  صندوق‌های طلا و درآمد ثابت») compare only those types (OQ-565).
- FR-5 One type («جمع دارایی صندوق‌های طلا») and list questions keep their Feature 187/209 answers.
- FR-6 A fund name in the message or any word outside the allowed words leaves the message to its route today.
- FR-7 Web: types card with chips that ask «فهرست صندوق‌های X» and a button that asks the comparison; comparison card
  with horizontal bars, rows that ask «جمع دارایی صندوق‌های X». No horizontal scroll at 320 px; light and dark.
- FR-8 Telegram: types as text; comparison as the card picture plus caption, text when no picture (OQ-566).
- FR-9 Same switch `FundCategories:ChatEnabled`; no model call, no migration.

## Out of Scope

History of a type's assets over months, market value instead of Codal total assets, unclassified funds.

## Acceptance Criteria

- AC-1 Each FR-1/FR-2/FR-4 wording in the rule tests routes to `fund_category_list` with the right view; FR-5/FR-6
  negatives keep their route.
- AC-2 The comparison row of a type equals `FundCategoryListCardBuilder.Build(type, members, Assets).Assets.TotalAssets`.
- AC-3 Rows are ordered by total assets; shares add up to 1 (±rounding); types without reports appear only in the
  footer line; coverage counts every fund of the shown types.
- AC-4 A types answer settles at 0 credits, a comparison with at least one row at 1 credit.
- AC-5 Web cards render in light/dark at 360 and 760 px without horizontal scroll; stored schema 1/2 cards still render.
- AC-6 «چه بپرسم؟» lists «انواع صندوق‌ها» and «مقایسه جمع دارایی انواع صندوق‌ها».

## Assumptions

- OQ-562–566 answered as proposed (Gate A+B card).
