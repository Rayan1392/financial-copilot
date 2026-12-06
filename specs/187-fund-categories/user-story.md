# User Story: Fund Categories, Category Lists In Chat, And A Fund-Types Guide («دسته‌بندی صندوق‌ها»)

## Feature Folder

`187-fund-categories`

## Layers / Area

Layers: backend · database · frontend · telegram-gateway
Area: FinancialData · AI · Administration

## Priority

P1

## Complexity

L

## Depends On

179-fund-portfolio-answers, 177-tsetmc-market-watch-feed, 039-nadpco-api-company-catalog-sync, 183-askable-question-catalog

## References

- `specs/187-fund-categories/design-proposal.md` (approved at Gate A on 2026-12-06)
- `docs/domain-glossary.md` terms: fund, fund unit, Trading Instrument
- Data model: `FinancialProviderDbContext` (`InvestmentFunds`, `FundCommodityCertificatePositions`),
  `FinancialIngestionDbContext` (`TradingInstruments`, `Companies.FundTypeId` / `FundTypeTitle`, `DailyInstrumentTrades`)
- Code: `FundPortfolioIntentRules` (BUG-100 typo path), `FundFairUsePolicy.CapabilityCodes`,
  `EfCoreFundSecurityCatalog` (fund unit = ISIN «IRT…»), `src/frontend/src/lib/options-guide/` (guide page pattern)
- Related specs: `specs/185-fund-fair-use/`, `specs/186-sapio-product-guide/` (branch `claude/project-thread-v1yhou`)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want to ask «فهرست صندوق‌های درآمد ثابت» (or any fund type) and read a plain guide to the fund types,
so that I can find the funds of one kind in the whole market and understand what each kind is.

## Business Context

The owner (2026-12-06) wants fund types known in Sapio, category lists in chat, and later fixed-income yields. Competitor
sites show ~369 traded funds in ~14 categories. Sapio holds portfolios for ~147 funds and has no fund type today.

## Scope

- `FundCategory` value object and families; `FundClassification` aggregate and its table.
- The fund universe: traded fund units from `TradingInstruments` plus unlisted `InvestmentFunds`.
- Automatic classification from name rules and the Nadpco fund type, with an admin review and override.
- Chat capability `fund_category_list` (web card, Telegram text) behind a switch.
- Guide page `/funds-guide` with original content.
- Question catalog (F183) entries.

## Out Of Scope

- Daily change per category / treemap (phase 2, later feature).
- NAV, bubble («حباب») and fixed-income yield (phase 3, needs a new source).
- External fund-list providers (Fipiran-type APIs).
- Non-traded («صدور و ابطال») funds that Sapio does not already hold.
- Any change to `InvestmentFunds`, portfolio import, Codal fetch, backfill, F184 or F185 behavior.

## Functional Requirements

1. `FundCategory`: EquityActive «سهامی عادی», EquityIndex «سهامی شاخصی», EquitySector «بخشی», Leveraged «اهرمی»,
   Mixed «مختلط», FixedIncome «درآمد ثابت», CapitalProtected «تضمین سرمایه», Gold «طلا», Silver «نقره»,
   OtherCommodity «کالایی», RealEstate «املاک», VentureCapital «جسورانه», PrivateEquity «خصوصی», FundOfFunds
   «فراصندوق», Project «پروژه», Unknown. Families: Equity (first four), FixedIncome, Mixed, Commodity (Gold, Silver,
   OtherCommodity), Other. Persian labels live in one place in the domain.
2. Universe: active `TradingInstruments` whose ISIN starts with «IRT». Copies of one fund on other boards (same name,
   symbol = main symbol + a digit, e.g. «اهرم2», «اهرم4») collapse to the main symbol. Unlisted `InvestmentFunds` join by fund
   id. Nothing is written to `InvestmentFunds`.
3. Name rules run on the normalized name (Arabic «ي/ك» → «ی/ک», ZWNJ and dots removed, «د.ثابت»/«درآمد.ث»/«درآمدثابت»
   → «درآمد ثابت»), most specific first: «تضمین اصل سرمایه» → CapitalProtected; «صندوق در صندوق»/«فراصندوق» →
   FundOfFunds; «اهرمی» → Leveraged; «شاخص»/«شاخصی» → EquityIndex; «بخشی» → EquitySector; «جسورانه»/«ص.س.ج» →
   VentureCapital; «خصوصی» → PrivateEquity; «پروژه» → Project; «املاک»/«مسکن»/«زمین و ساختمان» → RealEstate;
   «نقره» → Silver; «طلا» → Gold; «درآمد ثابت»/trailing «-ثابت» → FixedIncome; «مختلط» → Mixed; «سهام»/«سهامی»/«در سهام»
   → EquityActive. A name with «کالای» and no metal word stays Unknown with suggestion Gold (most are gold funds) unless
   its stored portfolio shows only gold certificates (then Gold) or no gold (then OtherCommodity). Two rules that disagree
   → Unknown with both reasons.
4. Nadpco `FundTypeTitle` maps through an explicit table in Infrastructure; an unmapped title is logged once per run and
   ignored. When it disagrees with the name rule, the result is Unknown with both reasons.
5. An admin classification is never changed by an automatic run. An automatic run fills or replaces automatic results only.
6. Admin tab «دسته‌بندی صندوق‌ها» on `/admin/fund-portfolio`: counts per category and per source, the Unknown queue with
   suggestions, a per-fund override with a required reason, a dry-run button that shows what an automatic run would
   change, and an apply button. Every override and apply is written to the fund admin audit.
7. The automatic run is idempotent, runs after the daily TSETMC instrument sync when
   `FundCategories:ClassificationEnabled` is true, and leaves the previous result in place if it fails.
8. Chat (`FundCategories:ChatEnabled`, default false): «فهرست/لیست صندوق‌های X», «صندوق‌های X», «صندوق‌های X کدامند»,
   «چه صندوق‌هایی X هستند», «کدام صندوق‌ها X هستند» → capability `fund_category_list`. «صندوق‌های سهامی» → EquityActive with
   one line naming the other equity categories and their counts. If the words after «صندوق» are a fund name or alias in the
   fund catalog, the rule does not match. The rule runs before `FundPortfolioIntentRules`.
9. Answer: «N صندوق <دسته>» then rows sorted by market value (units × last close): symbol, name, today's price change %,
   market value; a «پرتفوی در ساپیو» mark for funds with an active report; 30 rows per page with «ادامه». Funds with no
   price today show «—». The answer links to the category's section of `/funds-guide`. Telegram gets the same as text,
   15 rows per message.
10. Billing: reserve `AiQuery.Scanner`, settle 1 credit on status `FundCategoryListAnswered`; an empty category or a
   clarification is free. `FundFairUsePolicy.CapabilityCodes` is not changed.
11. `/funds-guide` «راهنمای انواع صندوق‌ها»: content in `src/frontend/src/lib/funds-guide/content.ts`, written from scratch.
   Sections: what a fund is; traded vs issue/redeem units; NAV, price and the gap; one section per category (what it holds,
   behavior in rising and falling markets, main risks, what to compare); how to ask Sapio; not-investment-advice note.
   Linked from `/market-guide` and from the chat answer; linked from `/guide` when F186 is merged.
12. F183 catalog: topic «صندوق‌ها» gets «فهرست صندوق‌های درآمد ثابت» and «فهرست صندوق‌های اهرمی» when the chat switch is on.

## Data / Schema

`FinancialProviderDbContext`, new table `FundClassifications`:
`Id` (uuid PK), `TradingInstrumentId` (uuid null, unique filtered), `InvestmentFundId` (uuid null, unique filtered),
check: exactly one of the two set; `Category` (varchar 32), `SuggestedCategory` (varchar 32 null), `Source`
(varchar 16: NameRule | ProviderType | Portfolio | Admin), `Evidence` (varchar 512), `ReviewedByActorId` (varchar 256 null),
`ReviewReason` (varchar 500 null), `ClassifiedAtUtc`, `UpdatedAtUtc`. Index on `Category`.
One migration `Feature187FundClassifications`, additive only. No change to existing tables.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/admin/fund-categories` | `category?`, `source?`, `page` | counts + rows | admin |
| POST | `/api/v1/admin/fund-categories/dry-run` | — | changes an apply would make | admin, read-only |
| POST | `/api/v1/admin/fund-categories/apply` | — | counts | admin, audited |
| PUT | `/api/v1/admin/fund-categories/{key}` | `category`, `reason` | row | admin, audited |

## AI Query Path

V2 workflow, semantic capability `fund_category_list`, deterministic intent rule (no LLM), executor reads the
classification store and today's prices. Unknown category word or empty category → a short free reply naming the categories.

## UI

Chat card `FundCategoryListCard` (RTL table, paging chip «ادامه»), guide page `/funds-guide` (mobile and desktop), admin tab.

## Non-Functional Requirements

- The list query is one bounded read (≤ ~400 universe rows) with the day's prices; cached 5 minutes per category.
- The classification run logs counts per category and source and the number of Unknown rows; no external calls.
- With both switches off, chat routing and every existing fund feature behave exactly as before.

## Acceptance Criteria

- [ ] Domain tests: each rule in requirement 3 with real prod names (e.g. «صندوق س سهامي كاريزما- اهرمي» → Leveraged,
      «ص.س.د.ثابت آبي هامون ايرانيان» → FixedIncome, «صندوق شاخص50نمادبزرگ رئيس-سهام» → EquityIndex,
      «صندوق س.بازده نقره نوا» → Silver, «صندوق س. كالاي پارسيان» → Unknown with suggestion Gold).
- [ ] Board copies («اهرم», «اهرم2», «اهرم3», «اهرم4») are one fund in the universe and in lists.
- [ ] An admin override survives an automatic apply.
- [ ] Dry run on prod shown to the owner (counts per category, Unknown list) before `ClassificationEnabled` is turned on.
- [ ] «فهرست صندوق‌های سهامی عادی», «صندوق‌های درآمد ثابت», «لیست صندوق‌های اهرمی», «چه صندوق‌هایی طلا هستند» route to
      `fund_category_list`; «پرتفوی اهرم», «صندوق اهرمی کاریزما», «صندوق اهرم», «اهرم مؤثر ضمخا9021», «قیمت اهرم» keep their
      current routes.
- [ ] Every existing fund portfolio, fund holders, F184 and BUG-100 routing test passes with `ChatEnabled` on and off.
- [ ] A listed answer settles 1 credit; an empty one settles 0; F185 counts are unchanged.
- [ ] `/funds-guide` renders on mobile and desktop; the owner approved its text.
- [ ] Telegram text answer splits at 15 rows.

## Assumptions

- Nadpco `FundTypeTitle` coverage for funds is unknown (no read path from Claude's environment); the dry run reports it per
  source. If it is empty, name rules + admin carry the classification.
- «سهامی عادی» = actively managed equity funds that are not index, sector or leveraged funds.
