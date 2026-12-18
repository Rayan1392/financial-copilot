# Feature 217 phase 0 — capability inventory (task 1.1)

Generated on 2026-12-18 from the code on branch `claude/217-semantic-front-door-phase0`:
`InitialConversationalCapabilityCatalog.Create()` plus the Feature 196 handover entry (`options_domain`, registered
only in Canary/Primary), and `FrontDoorIntentCatalog.Default` (catalog version 1). The coverage test
(`SemanticFrontDoor217Tests.Catalog_CoversEveryEnabledCapability_AndNamesNoUnknownOne`) keeps this mapping true in code;
this file is a reading aid and is not regenerated automatically.

Reading notes:

- 47 catalog definitions + `options_domain` = 48 registry rows; row 49 is Feature 162 Report Discussion, a conversation
  route outside the registry (added 2026-12-19, catalog v2). `unavailable_topic` and `options_domain` are routing devices,
  not user intents. `ps_gauge_visualization` is disabled, so no intent offers it (FR-1a: disabled capabilities never
  appear in the prompt).
- The runtime registry may disable more capabilities by configuration (for example the relative-valuation ones of
  BUG-170); the prompt is built from the runtime registry, so those disappear from it too.
- "Gate-routed" capabilities are reached today only through their keyword gate (`*IntentRules`). The front door does
  not use `GateRoutedOnly` as a filter: every enabled capability is reachable from an intent.
- "Executable today" = enabled and reached by an intent. An intent with `Planned`/`NotPlanned` executability is read
  and reported but never executed (S3).

## Capabilities → intents

| # | Capability | Enabled | Gate-routed | Route | Output | Front door intent(s) | Executable today | Example (registry) |
|---|---|---|---|---|---|---|---|---|
| 1 | `assistant_help` | yes | yes | assistant_help | summary | `help.guide` | yes | سلام |
| 2 | `comprehensive_analysis` | yes | no | comprehensive_analysis | summary | `symbol.analysis` | yes | فولاد را بررسی کن |
| 3 | `disclosure_listing` | yes | no | disclosure_listing | list | `symbol.disclosures` | yes | آخرین اطلاعیه‌های فولاد |
| 4 | `financial_statement_period_analysis` | yes | no | financial_statement_period_analysis | summary | `company.statement` | yes | تحلیل صورت مالی فولاد |
| 5 | `financial_statement_table` | yes | no | financial_statement_table | table | `company.statement` | yes | جدول صورت سود و زیان فولاد |
| 6 | `financial_statement_value_search` | yes | no | financial_statement_value_search | table | `company.find_by_value` | yes | نمادی را پیدا کن با درآمد 3300508 |
| 7 | `fund_category_list` | yes | yes | fund_category_list | list | `funds.category_list` | yes | فهرست صندوق‌های درآمد ثابت |
| 8 | `fund_holders` | yes | no | fund_holders | list | `funds.holders` | yes | کدام صندوق‌ها در سه ماه اخیر وارد فولاد شدند؟ |
| 9 | `fund_portfolio` | yes | yes | fund_portfolio | summary | `funds.portfolio` | yes | پرتفوی صندوق اهرم |
| 10 | `green_valuation_ranking` | yes | yes | green_valuation_ranking | list | `valuation.green_ranking` | yes | کدام سهم‌ها سه‌سبزند؟ |
| 11 | `green_value_fund_buyers` | yes | yes | green_value_fund_buyers | list | `funds.green_buyers` | yes | کدام صندوق‌ها سهامی خریدند که هر سه عقربه‌اش سبز است؟ |
| 12 | `green_value_major_holder_buyers` | yes | yes | green_value_major_holder_buyers | list | `shareholders.green_buyers` | yes | کدام سهامداران عمده سهام سه‌سبز خریدند؟ |
| 13 | `ime_monthly_sales_preview` | yes | yes | ime_sales_preview | summary | `company.ime_sales` | yes | فروش بورس کالای فولاد |
| 14 | `ime_product_price_trend` | yes | yes | ime_product_price | summary | `company.ime_price` | yes | روند قیمت گندله کگهر در بورس کالا |
| 15 | `industry_relative_valuation_ranking` | yes | no | industry_relative_valuation_read | ranking | `valuation.industry_relative` | yes | نمادهای صنعت شوینده را رتبه بندی کن |
| 16 | `industry_relative_valuation_summary` | yes | no | industry_relative_valuation_read | summary | `valuation.industry_relative` | yes | وضعیت ارزش گذاری صنعت شوینده |
| 17 | `major_shareholders` | yes | no | major_shareholders | list | `shareholders.major` | yes | فولاد دست کیه؟ |
| 18 | `monthly_activity_trend` | yes | no | monthly_activity_trend | chart | `company.monthly_activity` | yes | چارت روند فروش فولاد |
| 19 | `monthly_product_comparison` | yes | no | monthly_product_comparison | comparison | `company.product_sales` | yes | فروش محصولات فولاد را بین دو ماه مقایسه کن |
| 20 | `monthly_sales_quality_ranking` | yes | no | monthly_sales_quality_ranking | table | `market.sales_quality_ranking` | yes | رتبه‌بندی کیفیت فروش ماهانه |
| 21 | `option_comparison` | yes | yes | option_comparison | summary | `options.compare` | yes | اختیار خرید اخابر |
| 22 | `option_contract_analysis` | yes | yes | option_contract_analysis | summary | `options.contract_analysis` | yes | تحلیل ضمخا9021 |
| 23 | `option_hedge` | yes | yes | option_hedge | summary | `options.hedge` | yes | پوشش ریسک ۱۰۰ هزار سهم شستا |
| 24 | `option_scenario` | yes | yes | option_scenario | summary | `options.scenario` | yes | سود و زیان ضمخا9021 در سررسید |
| 25 | `option_screen` | yes | yes | option_screen | summary | `options.screen` | yes | اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ |
| 26 | `option_selection` | yes | yes | option_selection | summary | `options.select` | yes | با بودجهٔ ۲۰۰ میلیون تومان کدام اختیار خرید اهرم |
| 27 | `option_underlyings` | yes | yes | option_underlyings | list | `options.underlyings` | yes | نمادهای دارای اختیار فروش |
| 28 | `option_volatility` | yes | yes | option_volatility | summary | `options.volatility` | yes | نوسان ضمنی و تاریخی اخابر |
| 29 | `options_domain` | yes | no | option_comparison | summary | — (not an intent) | no | با سرمایهٔ یک میلیارد تومان کدام قرارداد اختیار خرید اهرم مناسب است |
| 30 | `personalized_insight_explanation` | yes | no | personalized_insight_explanation | summary | `insight.explain` | yes | این هشدار را توضیح بده |
| 31 | `product_revenue_mix` | yes | no | product_revenue_mix | table | `company.product_sales` | yes | ترکیب فروش محصولات فولاد |
| 32 | `product_sales_trend` | yes | no | product_sales_trend | chart | `company.product_sales` | yes | روند فروش محصولات گرم فولاد |
| 33 | `product_sales_value` | yes | no | product_sales_value | table | `company.product_sales` | yes | فولاد محصولات گرمش چقدر فروخته؟ |
| 34 | `production_sales_trend` | yes | yes | production_sales_trend | timeseries | `company.monthly_activity` | yes | روند تولید و فروش کگل |
| 35 | `ps_gauge_visualization` | no | no | ps_gauge_visualization | gauge |  | no | گیج P/S فولاد |
| 36 | `registered_financial_source` | yes | no | registered_financial_source | table | `company.statement` | yes | قلم ثبت‌شده صورت مالی فولاد را پیدا کن |
| 37 | `shareholder_holdings` | yes | yes | shareholder_holdings | list | `shareholders.holdings` | yes | سازمان توسعه ونوسازی معادن سهامدار چه سهم‌هایی است؟ |
| 38 | `stock_screening` | yes | no | scanner | table | `market.screen`, `market.sales_growth_screen` | yes | سهام با P/E زیر ۵ |
| 39 | `symbol_comparison` | yes | yes | symbol_comparison | comparison | `symbol.compare` | yes | نماد بجهرم و بپیوند |
| 40 | `symbol_metric_lookup` | yes | no | symbol_lookup | table | `symbol.metric` | yes | P/E فولاد چقدر است؟ |
| 41 | `symbol_pair_within_industry` | yes | no | industry_relative_valuation_read | comparison | `symbol.compare` | yes | شگل و شوینده را مقایسه کن |
| 42 | `symbol_snapshot` | yes | yes | symbol_snapshot | summary | `symbol.snapshot` | yes | فولاد |
| 43 | `symbol_vs_industry_relative_valuation` | yes | no | industry_relative_valuation_read | comparison | `valuation.industry_relative` | yes | نماد شگل را با صنعت خودش مقایسه کن |
| 44 | `technical_overview` | yes | yes | technical_overview | summary | `symbol.technical` | yes | وضعیت تکنیکال فولاد |
| 45 | `technical_radar` | yes | yes | technical_radar | summary | `market.technical_radar` | yes | رادار تکنیکال بازار |
| 46 | `technical_screen` | yes | yes | technical_screen | list | `market.screen` | yes | سهم‌های با RSI زیر ۳۰ |
| 47 | `unavailable_topic` | yes | yes | unavailable_topic | summary | — (not an intent) | no | تکنیکال فولاد |
| 48 | `valuation_gauges` | yes | yes | valuation_gauges | summary | `valuation.gauges` | yes | گیج‌های ارزش‌گذاری شاراک |
| 49 | `report_discussion` (conversation route, not in the registry) | `ReportDiscussion:Enabled` | no | report_discussion | summary | `report.discuss` | while its switch is on | روند فروش ماهانه فولاد را تفسیر کن |

## Intents (catalog v2)

`*` = required parameter. Types: symbol, fund, holder, name, period, metric, number, condition, expression, enum.

| Intent | Executability | Capabilities | Parameters |
|---|---|---|---|
| `market.screen` | Executable | `stock_screening`, `technical_screen` | conditions:condition, expression:expression |
| `market.sales_growth_screen` | Executable | `stock_screening` | growth:number*, compared_with:enum, period:period |
| `market.sales_quality_ranking` | Executable | `monthly_sales_quality_ranking` | industry:name, period:period, limit:number |
| `market.technical_radar` | Executable | `technical_radar` |  |
| `market.value` | Planned |  | symbols:symbol*, expression:expression* |
| `symbol.snapshot` | Executable | `symbol_snapshot` | symbol:symbol* |
| `symbol.metric` | Executable | `symbol_metric_lookup` | symbols:symbol*, metrics:metric*, period:period |
| `symbol.compare` | Executable | `symbol_comparison`, `symbol_pair_within_industry` | symbols:symbol*, metrics:metric |
| `symbol.analysis` | Executable | `comprehensive_analysis` | symbol:symbol*, topic:name, period:period |
| `symbol.technical` | Executable | `technical_overview` | symbol:symbol* |
| `symbol.disclosures` | Executable | `disclosure_listing` | symbol:symbol, disclosure_type:name, period:period |
| `valuation.gauges` | Executable | `valuation_gauges` | symbol:symbol*, metrics:metric |
| `valuation.industry_relative` | Executable | `symbol_vs_industry_relative_valuation`, `industry_relative_valuation_ranking`, `industry_relative_valuation_summary` | symbol:symbol, industry:name, limit:number |
| `valuation.green_ranking` | Executable | `green_valuation_ranking` |  |
| `company.monthly_activity` | Executable | `monthly_activity_trend`, `production_sales_trend` | symbol:symbol*, measure:enum, period:period |
| `company.product_sales` | Executable | `product_sales_value`, `product_sales_trend`, `monthly_product_comparison`, `product_revenue_mix` | symbol:symbol*, product:name, view:enum, period:period |
| `company.statement` | Executable | `financial_statement_table`, `financial_statement_period_analysis`, `registered_financial_source` | symbol:symbol*, statement:enum, view:enum, metrics:metric, period:period |
| `report.discuss` | Executable | `report_discussion` | symbol:symbol*, report:enum |
| `company.find_by_value` | Executable | `financial_statement_value_search` | numbers:number*, metrics:metric |
| `company.ime_sales` | Executable | `ime_monthly_sales_preview` | symbol:symbol* |
| `company.ime_price` | Executable | `ime_product_price_trend` | symbol:symbol*, product:name |
| `funds.portfolio` | Executable | `fund_portfolio` | fund:fund*, period:period |
| `funds.holders` | Executable | `fund_holders` | symbol:symbol*, change:enum, period:period |
| `funds.category_list` | Executable | `fund_category_list` | category:name* |
| `funds.green_buyers` | Executable | `green_value_fund_buyers` |  |
| `shareholders.major` | Executable | `major_shareholders` | symbol:symbol*, period:period |
| `shareholders.holdings` | Executable | `shareholder_holdings` | holder:holder* |
| `shareholders.green_buyers` | Executable | `green_value_major_holder_buyers` |  |
| `options.compare` | Executable | `option_comparison` | symbol:symbol*, side:enum, period:period |
| `options.contract_analysis` | Executable | `option_contract_analysis` | symbol:symbol* |
| `options.volatility` | Executable | `option_volatility` | symbol:symbol* |
| `options.scenario` | Executable | `option_scenario` | symbol:symbol*, quantity:number, move:number |
| `options.screen` | Executable | `option_screen` | symbol:symbol, conditions:name |
| `options.hedge` | Executable | `option_hedge` | symbol:symbol*, quantity:number |
| `options.select` | Executable | `option_selection` | symbol:symbol, side:enum, budget:number |
| `options.underlyings` | Executable | `option_underlyings` | side:enum |
| `insight.explain` | Executable | `personalized_insight_explanation` |  |
| `help.guide` | Executable | `assistant_help` |  |
| `advice.personal` | NotPlanned |  | symbol:symbol |

## Overlaps and ambiguities

- `stock_screening` serves two intents: `market.screen` (conditions/expressions) and `market.sales_growth_screen`
  (monthly sales growth against an earlier month). The first broken prod example belongs to the second.
- `company.product_sales` joins four capabilities (`product_revenue_mix`, `product_sales_trend`,
  `product_sales_value`, `monthly_product_comparison`); which one runs is an execution choice (phase 2), not an
  intent choice.
- `company.statement` joins the statement table, the period analysis and the registered source; the user's words
  ("جدول", "تحلیل", "قلم") decide among them at execution.
- `symbol.compare` covers `symbol_comparison` and `symbol_pair_within_industry`; `valuation.industry_relative` covers
  the three industry-relative capabilities.
- `market.value` (trading value, volume, averages of named symbols) has no capability today: it is `Planned`. The
  second and third broken prod examples belong to it; the eval measures whether it is read correctly, and phase 2
  decides its execution (BUG-172).
- `report.discuss` (catalog v2, 2026-12-19) is the follow-up «… را تفسیر کن» shown under a quarterly income
  statement, balance sheet or monthly sales trend, and any question about the report just shown. Report Discussion
  sends that report to the model; it is not a registry capability, so v1 missed it. `company.statement` with
  `view=analysis` stays the statement's own period analysis. The coverage test checks conversation routes too
  (`UncoveredConversationRoutes`).
- `advice.personal` is `NotPlanned`: read so that it is answered with the existing refusal, never executed.
- Bare symbols («فولاد») read as `symbol.snapshot` (OQ-G); their latency is measured separately.

## Today's routing rules (`*IntentRules`), for the legacy comparison

These are the keyword gates the front door would replace in phase 2. Phase 0 reads them only to map the logged legacy
route of each corpus turn to an intent (task 4.4); it changes none of them.

| Rules class | File | Capability |
|---|---|---|
| `AssistantHelpIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/AssistantHelp/AssistantHelpIntentRules.cs` | assistant_help |
| `DisclosureListingIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/DisclosureListingIntentRules.cs` | disclosure_listing |
| `FinancialStatementAnalysisIntentRules (+ .V2)` | `src/backend/FinancialCopilot.Application/AI/Orchestration/FinancialStatementAnalysisIntentRules*.cs` | financial_statement_period_analysis |
| `FinancialStatementTableIntentRules (+ .V2)` | `src/backend/FinancialCopilot.Application/AI/Orchestration/FinancialStatementTableIntentRules*.cs` | financial_statement_table |
| `FundCategoryIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/FundCategories/FundCategoryIntentRules.cs` | fund_category_list |
| `FundHoldersIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/FundHolders/FundHoldersIntentRules.cs` | fund_holders |
| `FundPortfolioIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/FundPortfolio/FundPortfolioIntentRules.cs` | fund_portfolio |
| `GreenValuationRankingIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/GreenValueBuyers/GreenValuationRankingIntentRules.cs` | green_valuation_ranking |
| `GreenValueBuyersIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/GreenValueBuyers/GreenValueBuyersIntentRules.cs` | green_value_fund_buyers, green_value_major_holder_buyers |
| `ImeProductPriceIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/ImeProductPrice/ImeProductPriceIntentRules.cs` | ime_product_price_trend |
| `ImeSalesPreviewIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/ImeSalesPreview/ImeSalesPreviewIntentRules.cs` | ime_monthly_sales_preview |
| `MajorShareholdersIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/MajorShareholders/MajorShareholdersIntentRules.cs` | major_shareholders |
| `ShareholderHoldingsIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/MajorShareholders/ShareholderHoldingsIntentRules.cs` | shareholder_holdings |
| `MonthlyActivityTrendIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/MonthlyActivityTrendIntentRules.cs` | monthly_activity_trend |
| `ProductionSalesTrendIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/ProductionSales/ProductionSalesTrendIntentRules.cs` | production_sales_trend |
| `MonthlyProductComparisonIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/MonthlyProductComparisonIntentRules.cs` | monthly_product_comparison |
| `MonthlyProductTrendIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/MonthlyProductTrendIntentRules.cs` | product_sales_trend |
| `ProductRevenueMixIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/ProductRevenueMixIntentRules.cs` | product_revenue_mix |
| `ProductSemanticIntentRules, SalesReportIntentRules` | `…/AI/Orchestration/ProductSemanticIntentRules.cs`, `…/AI/Orchestration/SalesReportIntentRules.cs` | product_sales_value |
| `MonthlySalesQualityRankingIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/MonthlySalesQualityRankingIntentRules.cs` | monthly_sales_quality_ranking |
| `SalesGrowthSymbolScannerIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/SalesGrowthSymbolScannerIntentRules.cs` | stock_screening (sales growth) |
| `PeerComparisonIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/PeerComparisonIntentRules.cs` | symbol_pair_within_industry, industry-relative |
| `SymbolComparisonIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/SymbolComparison/SymbolComparisonIntentRules.cs` | symbol_comparison |
| `SymbolSnapshotIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/SymbolSnapshot/SymbolSnapshotIntentRules.cs` | symbol_snapshot |
| `ValuationGaugeIntentRules, CyclicalWavesV2GaugeIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/ValuationGauges/ValuationGaugeIntentRules.cs`, `src/backend/FinancialCopilot.Infrastructure/Financial/Ingestion/CyclicalWavesV2/CyclicalWavesV2GaugeQueryService.cs` | valuation_gauges |
| `PsGaugeIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/PsGaugeIntentRules.cs` | ps_gauge_visualization (disabled) |
| `TechnicalIndexIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/TechnicalOverview/TechnicalIndexIntentRules.cs` | technical_overview |
| `TechnicalRadarIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/TechnicalOverview/TechnicalRadarCapability.cs` | technical_radar |
| `TechnicalScreenIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/TechnicalOverview/TechnicalScreenIntentRules.cs` | technical_screen |
| `OptionComparisonIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/OptionComparison/OptionComparisonIntentRules.cs` | option_comparison |
| `OptionAnalyticsIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionAnalyticsIntentRules.cs` | option_contract_analysis, option_volatility, option_selection |
| `OptionHedgeIntentRules / OptionScenarioIntentRules / OptionScreenIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/Option{Hedge,Scenario,Screen}Chat.cs` | option_hedge, option_scenario, option_screen |
| `OptionUnderlyingsIntentRules` | `src/backend/FinancialCopilot.Application/AI/Orchestration/OptionAnalytics/OptionUnderlyingsIntentRules.cs` | option_underlyings |

Capabilities with no `*IntentRules` class (reached by the interpreter or by another gate): `comprehensive_analysis`,
`symbol_metric_lookup`, `financial_statement_value_search`, `registered_financial_source`,
`personalized_insight_explanation`, `unavailable_topic`, `options_domain`.
