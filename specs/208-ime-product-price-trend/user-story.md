# User Story: IME product price trend

## Feature Folder   `208-ime-product-price-trend`
## Layers / Area    backend · frontend · ops — FinancialData, AI, Administration
## Priority         P1
## Complexity       M
## Depends On       205-ime-monthly-sales-preview (Slice A trades + producer mapping); 129 (Codal product trend)
## References       specs/208-ime-product-price-trend/design-proposal.md, docs/ime-physical-trades.md, `ImeTradeRow` (Infrastructure/Financial/Ingestion/Persistence/ImeRows.cs), `MonthlyProductTrendResult` (Application/FinancialData/Ingestion/MonthlyProductTrendContracts.cs)

## Story

As an investor in a commodity producer, I want to see how the IME sale price of one of its products (e.g. کگهر's گندله) moved, day by day and month by month, with the base price, competition and demand, so that I can judge the coming monthly report and margins before Codal publishes them.

## Scope

- Read model over stored `ImeTrades`: per company and product, daily and monthly volume-weighted price, base price, competition, demand ÷ supply, tonnage (cash trades; credit and forward apart; export apart in its currency).
- Product resolution among the company's own IME goods names (group by head word, grades as choices); product list per company.
- Slice A: admin tab «قیمت محصولات» in `/admin/data/ime` + admin API; MCP / Data Tools `get_ime_product_prices`.
- Slice B: chat capability `ime_product_price_trend` (2 credits, list free), web card with chart, Telegram text, Codal monthly sale-rate overlay when title and unit match, catalog/guide question; switch `ImeProductPrice__Enabled` off.

## Out Of Scope

Price alerts, global benchmarks, margin forecasts, non-IME price sources, new ingestion.

## Decisions (Gate A, 2026-12-15)

- OQ-543: 2 credits for the chat answer; the product list is free.
- OQ-544: 12 months by default, daily points plus a monthly line.
- OQ-545: credit (نسیه) and forward (سلف) trades excluded from the main price line, shown apart in the monthly table.
- OQ-546: Codal monthly sale-rate overlay only when title and unit match.
- OQ-547: price shown in toman per ton (source unit when not ton).

## Acceptance Criteria

- AC-1 For کگهر and «گندله», the admin tab and `get_ime_product_prices` return daily points whose price = Σ value ÷ Σ quantity of that day's cash trades of the matched goods, in toman per ton, equal to a hand calculation on a fixture.
- AC-2 Competition = volume-weighted (price − base price) ÷ base price; demand ÷ supply = Σ تقاضا ÷ Σ عرضه including unsold offers; unsold offers never enter the price.
- AC-3 Credit and forward trades are not in the main line and appear apart in the monthly table; export prices are a separate series in their own currency.
- AC-4 Several goods names under one head word give one group with the grades listed and a choice per grade; an unknown product returns the company's product list.
- AC-5 Units are never mixed in one series; a goods name with two units is split.
- AC-6 Chat «روند قیمت گندله کگهر در بورس کالا» with the switch on returns the card (2 credits); with the switch off it is not routed; «محصولات کگهر در بورس کالا» is free.
- AC-7 The Codal rate overlay appears only when a Codal product of the company matches by normalised title and unit; otherwise a note says it is not shown.
- AC-8 Existing wordings («روند فروش گندله کگهر در ۱۲ ماههٔ اخیر», «فروش فولاد در بورس کالا», monthly sales) keep their current answers.
- AC-9 A 12-month read for one company answers within 2 s on prod-size data (338k trades), measured on local PostgreSQL with a comparable fixture.

## Assumptions

- `ValueThousandRial` and `Quantity` are in the row's unit; the source `Price` field is used only as a cross-check at Slice A.
- `GoodsName` is stable enough within 12 months; changes are visible because the group lists its names.
