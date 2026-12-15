# User Story: Fund total assets in chat

## Feature Folder

`209-fund-total-assets`

## Layers / Area

Layers: backend | frontend
Area: AI | FinancialData

## Priority

P2

## Complexity

M

## Depends On

187-fund-categories, 179-fund-portfolio-answers

## References

- `specs/209-fund-total-assets/design-proposal.md` (approved at Gate A)
- `specs/187-fund-categories/user-story.md` (category list answer, switch `FundCategories:ChatEnabled`)
- `specs/179-fund-portfolio-answers/` (fund portfolio answer, `FundPortfolioIntentRules`)
- Code: `FundCategoryIntentRules`, `FundCategoryListCapabilityExecutor`, `FundCategoryListCardBuilder`,
  `FundCategoryListTextComposer`, `EfCoreFundCatalogReader`, `FundCategoryMember`, `FundPortfolioIntentRules`,
  `FundPortfolioTextComposer`; frontend `src/frontend/src/components/app/fund-category-list-card.tsx`,
  `src/frontend/src/lib/chat/fund-category-list.ts`
- Data model: `FinancialProviderDbContext.FundPortfolioReports` (`TotalAssetsAmount`, `PeriodEndDate`) — read only

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to ask the total assets of one fund, or the sum of the total assets of a fund type (اهرمی، طلا، بخشی، سهامی…),
so that I can see how big a fund or a whole fund type is without adding numbers myself.

## Business Context

Fund size per type is a common market question (where money sits: leveraged vs gold vs fixed income). Sapio already stores
each fund's total assets from its Codal monthly report; only the question path and the sum are missing.

## Scope

- Assets view of the category list: sum, coverage, month, rows by total assets with share of the sum (web card, Telegram
  picture/text, stored text, MCP `list_funds` gets the new fields through the same card).
- Short one-fund total-assets answer inside the fund portfolio capability.

## Out Of Scope

- Fixing the list's «ارزش بازار» (price × registered units) → `specs/backlog.md`.
- Daily NAV/AUM from TSETMC or Fipiran; history or charts of fund size; sums across several categories or «همهٔ صندوق‌ها».

## Functional Requirements

1. `FundCategoryIntentRules.Parse` returns the category and a view: **List** (today) or **Assets**. Assets when the message
   has an assets word — «دارایی», «داراییهای», «ارزش», «اندازه», «حجم», «بزرگی» — together with a size word «جمع»,
   «مجموع», «کل», «چقدر», «چقدره», «چند», or the words «ارزش کل»/«دارایی کل». Every other rule of F187 stays (one category,
   fund word plural or list word, only framing words, a fund name keeps the portfolio route).
2. The executor passes the view to the use case; billing, fair use, availability and switch are those of `fund_category_list`.
3. `FundCategoryMember` gains `TotalAssets` (rial) and `TotalAssetsPeriodEnd` (date) from the fund's latest active Codal
   report, read in the same `EfCoreFundCatalogReader` pass that already loads `latestReports`.
4. Assets view card (schema version 2, `View = "assets"`): `Assets` summary = sum of `TotalAssets` of the funds whose report
   ends within 62 days of the newest report end in that category, `IncludedCount`, `Total`, `NewestPeriodEndJalali`,
   `OldestIncludedPeriodEndJalali`; rows ordered by total assets (funds outside the sum after them), each with
   `TotalAssets`, `PeriodEndJalali`, `ShareOfSum`, `InSum`. List view cards are unchanged except the schema number.
5. Text (stored, Telegram fallback): «جمع دارایی صندوق‌های اهرمی: ۴۸۹٬۱۲۳ میلیارد تومان» line, «۹ از ۹ صندوق · گزارش ماهانهٔ
   کدال، آبان ۱۴۰۵» line, then up to 30 funds «۱. اهرم · ۴۸٬۰۹۹ میلیارد تومان · ۹٫۸٪»; funds outside the sum named in one
   line «بدون گزارش ماهانه یا گزارش قدیمی: …»; the no-advice and guide lines stay.
6. No fund of the category has a report in the window → free NoData text «برای صندوق‌های X هنوز گزارش ماهانه‌ای در ساپیو
   نداریم.» with a list suggestion.
7. One fund: `FundPortfolioIntentRules` marks a request `AssetsOnly` when the message has an assets word and a size word
   (requirement 1 words) and no portfolio word. The executor answers in text only: «کل دارایی صندوق اهرم طبق گزارش ماهانهٔ
   ۳۰ آبان ۱۴۰۵: ۴۸٬۰۹۹ میلیارد تومان.» plus suggestion «پرتفوی صندوق اهرم». No report or no `TotalAssetsAmount` → the
   existing no-report reply. Charged like today's portfolio answer.
8. Web card: in the assets view a summary bar above the rows (sum, coverage, month) and the row value column shows total
   assets and share; the list view looks as today. The Telegram picture uses the same component.

## Data / Schema

No migration. Reads `FundPortfolioReports.TotalAssetsAmount`, `PeriodEndDate`, `IsActive`, `ProviderName`.

## API (if any)

No new route. `fundCategoryList` payload gets optional `view`, `assets` and row fields; older clients ignore them.

## AI Query Path (if any)

V2 gate route `fund_category_list` (unchanged capability); `fund_portfolio` for the one-fund answer. Neither calls a model.

## UI (if any)

`fund-category-list-card.tsx` assets view; Persian labels «جمع دارایی‌ها», «سهم از جمع», «خارج از جمع (گزارش ندارد)».

## Non-Functional Requirements

Same cache as the catalog (`FundCategories:ListCacheSeconds`); no extra query (requirement 3). Observer log gains `View`.

## Acceptance Criteria

- [ ] AC-1 «جمع دارایی صندوق‌های اهرمی», «دارایی صندوق‌های طلا چقدره؟», «مجموع دارایی صندوق‌های بخشی», «ارزش کل صندوق‌های
  سهامی» → assets view of the right category.
- [ ] AC-2 «فهرست صندوق‌های اهرمی», «صندوق‌های طلا کدامند؟» → list view, unchanged text.
- [ ] AC-3 Sum equals the sum of in-window rows; coverage and month shown; a fund with an older or no report is outside the sum
  and named.
- [ ] AC-4 «جمع دارایی صندوق اهرم», «ارزش صندوق اهرم چقدر است» → one-fund short text with month; «دارایی صندوق اهرم» and
  «پرتفوی صندوق اهرم» → today's portfolio card.
- [ ] AC-5 Web card and Telegram picture show the summary bar in the assets view; list view unchanged.
- [ ] AC-6 Switch `FundCategories:ChatEnabled` off → the category sum question is not routed to this answer.

## Assumptions

- A1 (OQ-548) 62-day window for "current" reports, so one stale fund does not mix months silently.
- A2 (OQ-549) Amounts in میلیارد تومان like the rest of the fund answers.
- A3 Gold/commodity categories use the same Codal total; funds without Codal portfolios (many fixed-income funds) are outside
  the sum and counted.
