# Design Proposal: Fund Categories, Category Lists In Chat, And A Fund-Types Guide («دسته‌بندی صندوق‌ها»)

Status: Gate A: Approved by Kamran on 2026-12-06 (decision card «تأیید با پیشنهادها»: OQ-391–OQ-395 as proposed)

## Feature Folder

`187-fund-categories` (number provisional: 186 is the product guide on branch `claude/project-thread-v1yhou`)

## Layers / Area

Layers: backend · database (additive tables only) · frontend (guide page, chat card, admin tab) · telegram-gateway (text answer)
Area: FinancialData · AI · Administration

## Priority / Complexity

P1 · L (phase 1); phases 2–3 are separate features after phase 1 ships

## Depends On

- 179-fund-portfolio-answers (`InvestmentFunds`, fund alias catalog, `FundPortfolioIntentRules`)
- 177-tsetmc-market-watch-feed (`TradingInstruments`, `TotalShares`, `DailyInstrumentTrades`)
- 039-nadpco-api-company-catalog-sync (`Companies.FundTypeId` / `FundTypeTitle`, stored, never read today)
- 183-askable-question-catalog, 186-sapio-product-guide (guide links; coordinate, do not duplicate)

## Goal

The owner (2026-12-06): Sapio must know each fund's type («سهامی عادی»، «درآمد ثابت»، «اهرمی»، …), answer questions like
«فهرست صندوق‌های سهامی عادی», later show fixed-income yields, and have a page that explains the fund types in Sapio's own
words. Hard constraint: nothing that works in the funds section today may change or break.

## What The Code Does Today (discovery)

### Fund data model

```
InvestmentFunds (1 row per fund Sapio holds portfolios for; ~147 in prod, ProviderName = 'MonthlyDisclosure')
  Id, FundName, NormalizedFundName, OfficialName, FundSymbol (unique, null = unlisted fund),
  CodalSymbol (umbrella sub-funds / unlisted), AliasesJson (chat names), TradingInstrumentId?  ──► TradingInstruments
  │                                                                                                 (TSETMC, ISIN «IRT…» for a fund unit)
  │ 1..n                                                                                            Symbol, Name, InstrumentKind, TotalShares
  ▼                                                                                                 │ NormalizedCompanyId? ──► Companies (Nadpco)
FundPortfolioReports (1 active revision per fund + month; file SHA, period, TotalAssetsAmount)          │                          FundTypeId, FundTypeTitle (unused)
  ├── FundPortfolioReportSheets, FundPortfolioExtractionIssues, StatusHistory, SourceTraces           └── DailyInstrumentTrades (daily price, volume)
  ├── FundEquityPositionSnapshots / FundEquityPeriodActivities / FundEquitySectionTotals  ──► TradingInstrumentId of each held share
  ├── FundAssetAllocationSnapshots, FundBankDepositPositions, FundCommodityCertificatePositions, FundDerivativePositions
  ├── income tables (FundInvestmentIncomeSummaries, FundDividend/Commodity/DepositIncomeDetails, FundSecurityIncomeAttributions)
  └── analytics (FundPortfolioAnalyticsSnapshots, FundPortfolioSignals, ValuationQualitySnapshots)
Import side: FundPortfolioWorkbookFiles, FundPortfolioImportPreviews, FundPortfolioImportRuns/Items,
  FundPortfolioMappingReviews, FundPortfolioGovernedMappings (security name → instrument), CodalFetchRuns/Items
```

All in `FinancialProviderDbContext` (except `TradingInstruments`, `Companies`, `DailyInstrumentTrades` in
`FinancialIngestionDbContext`). Domain class `InvestmentFund` (`FundPortfolioDomain.cs`) has no category.

### Gaps

| Fact | Consequence |
|---|---|
| No fund type anywhere in the fund model. `Companies.FundTypeTitle` is synced from Nadpco but no code reads it, and its values and coverage for funds are unknown. | Sapio cannot list «صندوق‌های درآمد ثابت». |
| `InvestmentFunds` holds only funds whose portfolios were imported (~147); the market has ~370 funds (competitor screenshot: 369). | A category list from `InvestmentFunds` alone would miss most funds. |
| `TradingInstruments` holds every exchange-traded fund unit (ISIN `IRT…`) with price and units from TSETMC. | A full listed-fund universe already exists; non-traded («صدور و ابطالی») funds are missing. |
| `FundPortfolioIntentRules` (BUG-100) reads «صندوق‌های درآمد ثابت» as «صندوق» + a possibly mistyped fund name «درآمد ثابت». | A category question today could get a "did you mean" fund list; the new rule must run before it. |
| `FundFairUsePolicy.CapabilityCodes` is an explicit list (portfolio, holders). | A new capability is not counted by F185 unless added. |
| No NAV data in Sapio (only exchange price). | Bubble («حباب») and fixed-income yield need a new source (phase 3). |

## Proposed Design

### 1. Domain (new module `FinancialData/FundCatalog`, separate from the portfolio model)

- Value object `FundCategory` (Sapio's own list; vendor codes never enter the domain):
  `EquityActive` سهامی عادی · `EquityIndex` سهامی شاخصی · `EquitySector` بخشی · `Leveraged` اهرمی · `Mixed` مختلط ·
  `FixedIncome` درآمد ثابت · `CapitalProtected` تضمین سرمایه · `Gold` طلا · `Silver` نقره · `OtherCommodity` کالایی ·
  `RealEstate` املاک (زمین و ساختمان) · `VentureCapital` جسورانه · `PrivateEquity` خصوصی · `FundOfFunds` فراصندوق ·
  `Project` پروژه · `Unknown`. The list matches what Iranian market sites show; the owner confirms it (OQ-A).
- `FundCategory.Family`: Equity (first four), FixedIncome, Mixed, Commodity (gold, silver, other), Other. Used for
  «صندوق‌های سهامی» and for the guide's grouping.
- Aggregate `FundClassification`, keyed by `FundListingKey` = TradingInstrumentId (listed fund) or InvestmentFundId
  (unlisted fund). Holds `Category`, `Source` (NameRule | ProviderCode | Admin), `SourceEvidence` (the matched word or
  provider title), `ReviewedBy/At`, `UpdatedAt`. Invariant: an Admin classification is never overwritten by an automatic
  source; an automatic run only fills Unknown or replaces a lower-ranked automatic source.
- `FundNameCategoryRules` (pure domain rules, unit tested): words in the official name → category, most specific first
  («اهرمی» before «سهامی», «شاخصی», «بخشی»/a named industry, «طلا», «نقره», «کالایی», «درآمد ثابت», «مختلط»,
  «تضمین», «جسورانه», «زمین و ساختمان»/«املاک», «پروژه», «خصوصی», «صندوق در صندوق»/«فراصندوق»). Conflicting words
  → Unknown (goes to admin review), never a guess.

### 2. Sources (recommended: A + B + C in phase 1)

- A. Name rules over `TradingInstruments.Name` / `InvestmentFunds.OfficialName`.
- B. `Companies.FundTypeTitle` mapped to `FundCategory` in Infrastructure (anticorruption mapper with an explicit table;
  an unmapped title → Unknown + a log line). First a read-only prod query measures coverage (task D1).
- C. Admin review: a «دسته‌بندی صندوق‌ها» tab under `/admin/fund-portfolio` with counts per category, the Unknown/conflict
  queue, and an override with a required reason (audited like other fund admin actions).
- Not in phase 1 (OQ-B): an external fund-list provider (Fipiran-type API) for funds that are not exchange-traded and for
  NAV. Neither the cloud nor the owner's VM could reach it on 2026-12-06; it would be a new outbound dependency with its
  own timeout, retry and breaker.

### 3. Fund universe

Listed funds = active `TradingInstruments` with ISIN `IRT…` (from the existing TSETMC sync) ∪ `InvestmentFunds` (adds
unlisted funds). No rows are added to `InvestmentFunds`, so the Codal fetch, the admin funds table, F184 and F185 see the
same data as today.

### 4. Classification job

Runs after the daily TSETMC instrument sync and on an admin button. Idempotent, bounded to the universe (~400 rows),
one transaction per batch, logs counts per category and per source, leaves the last classification on failure.
Switch `FundCategories:ClassificationEnabled` (default false until the dry-run result is reviewed).

### 5. Chat: capability `fund_category_list`

- Intent rule `FundCategoryIntentRules`: a category word in its plural/listing shape («صندوق‌های درآمد ثابت»،
  «فهرست/لیست صندوق‌های اهرمی»، «چه صندوق‌هایی طلا هستند»، «صندوق های سهامی شاخصی کدامند»). If the words after
  «صندوق» are a catalog fund name or alias («صندوق اهرمی کاریزما», «اهرم»), the rule yields and the portfolio route keeps
  the question. Runs before `FundPortfolioIntentRules`.
- Answer card (web) / text (Telegram): count of funds in the category, then a table sorted by market value (units ×
  last price): symbol, name, today's price change, market value, and a «پرتفوی در ساپیو» mark for funds with a
  portfolio (tap asks the existing portfolio question). Capped at 30 rows + "show more" paging; link to the guide
  section of that category.
- «صندوق‌های سهامی» alone → سهامی عادی, with one line naming the other equity categories and their counts (OQ-C).
- Billing and fair use: OQ-D (proposal: 1 credit like other list answers, not counted by F185).
- Switch `FundCategories:ChatEnabled` (default false). F183 catalog gets the questions under topic «صندوق‌ها»;
  F186 guide content gets one entry pointing to them.

### 6. Guide page `/funds-guide` («راهنمای انواع صندوق‌ها»)

Like `/options-guide`: content in `src/lib/funds-guide/content.ts`, written from scratch in Sapio's voice (the pasted
third-party text is not used or paraphrased line by line). Sections: what a fund is; exchange-traded vs issue/redeem
units; NAV, price and the gap between them; then one short section per category (what it holds, how it behaves in
rising and falling markets, typical risks, what to look at when comparing), and "how to ask Sapio" with example
questions. A not-investment-advice note. Linked from `/guide` (F186), from the category answer and from `/market-guide`.
The owner reviews the text before it ships (content gate in Gate B).

### 7. Later phases (separate features)

- Phase 2 «نقشهٔ دسته‌های صندوق»: today's average price change, count and value per category (treemap and chat answer
  «امروز کدام دسته صندوق‌ها رشد کردند؟»). Uses `DailyInstrumentTrades` of the universe; no new source.
- Phase 3 fixed-income yield («درصد سود صندوق‌های درآمد ثابت») and NAV/bubble: needs a NAV source (OQ-B).

## Non-Regression Guarantees

- No change to `InvestmentFunds`, portfolio tables, Codal fetch, import, backfill, F184 or F185 code paths; new tables only.
- The new intent rule is behind `ChatEnabled`; with it off, routing is byte-for-byte today's.
- A routing regression set: every existing fund portfolio, fund holders, F184 and BUG-100 test question must keep its
  route with the switch on; plus negative cases («پرتفوی اهرم», «صندوق اهرمی کاریزما», «اهرم مؤثر ضمخا9021»).
- Architecture tests stay green; the domain module references no Infrastructure type.

## Open Questions (OQ-391–OQ-395 in `specs/open-questions.md`; answered at Gate A as proposed)

- OQ-A: the category list above (16 incl. Unknown), or merge some (e.g. silver into commodity, drop «پروژه»)?
- OQ-B: phase 1 sources A+B+C only (exchange-traded funds + Sapio's funds), or also add an external fund-list provider
  now to cover non-traded funds and NAV?
- OQ-C: «صندوق‌های سهامی» → only «سهامی عادی» (recommended) or the whole equity family?
- OQ-D: price of a category list answer (1 credit vs free) and whether F185 counts it (recommended: 1 credit, not counted).
- OQ-E: guide as its own page `/funds-guide` (recommended) or a section inside `/guide`?

## Risks

- Name rules miss funds whose name has no type word → Unknown queue; measured in the dry run before the switch goes on.
- `FundTypeTitle` may be empty or coarse for funds → then source C carries more weight; D1 tells us before Gate B.
- Category words collide with fund names («اهرم» is a symbol) → the yield-to-catalog rule and the regression set.

## Discovery After Gate A (2026-12-06, prod admin instrument search, read-only)

- Instrument names carry the type in most cases: «صندوق س سهامي كاريزما- اهرمي», «ص.س.د.ثابت آبي هامون ايرانيان»,
  «صندوق شاخص50نمادبزرگ رئيس-سهام», «صندوق س.بخشي گستره فيروزه3», «ص.س.صندوق در صندوق صنم», «صندوق تضمين اصل سرمايه دماوند»,
  «ص س. پروژه برق خورشيدي», «ص.س.جسورانه فيروزه», «ص.س.خصوصي كمان كاريزما», «صندوق س كاخ-املاك», «صندوق س.بازده نقره نوا».
- Names use Arabic «ي/ك» and abbreviations («د.ثابت», «درآمد.ث», «درآمدثابت»): normalization is required.
- Every fund appears on several boards with symbols «X», «X2», «X3», «X4» and the same name: they must collapse to one fund.
- Most gold funds are named «كالاي ...» without «طلا» («صندوق س. كالاي پارسيان» = symbol «طلا»), and «كالاي گنجينه زمين»
  (saffron) is a non-gold commodity fund: «کالای» alone cannot tell gold from other commodities → suggestion + portfolio
  evidence + admin.
- Generic names with no type word exist («ص.س.مشترك گنجينه ارمغان الماس») → Unknown queue.
- `Companies.FundTypeTitle` cannot be read from Claude's environment (no API exposes it); the dry run reports its coverage.

## Discovery Tasks Before Gate B (done in part; the rest is the dry run in tasks T18)

- D1: read-only prod query: `IRT…` instruments count, `FundTypeTitle` distribution joined through `NormalizedCompanyId`.
- D2: dry run of the name rules over prod instrument names → counts per category and the Unknown list for the owner.
