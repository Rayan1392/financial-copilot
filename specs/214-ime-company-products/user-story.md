# User Story: IME company products («محصولات X در بورس کالا»)

## Feature Folder   `214-ime-company-products`
## Layers / Area    backend · frontend · telegram-gateway — FinancialData, AI
## Priority         P1
## Complexity       M
## Depends On       205-ime-monthly-sales-preview (trades, mapping, `ImeCompanyMonthlySales`); 208-ime-product-price-trend (groups, calculator, list mode); 156 symbol card; 212 symbol comparison card
## References       specs/214-ime-company-products/design-proposal.md, docs/ime-physical-trades.md, `ImeTradeRow` / `ImeCompanyMonthlySalesRow` (Infrastructure/Financial/Ingestion/Persistence/ImeRows.cs), `GetImeProductPriceCardUseCase` (Application/FinancialData/Ime/ImeProductPriceCard.cs), `ImeProductPriceIntentRules`, `SymbolAnswerScope` (Application/AI/Orchestration/SubjectKind), `symbol-prompts.ts`, `SymbolComparisonColumnReader`, `symbol-snapshot-card-view.tsx`, `src/frontend/src/telegram-image/`

## Story

As an investor in a commodity producer, I want to see in one table every product the company sold on the commodity exchange (value, share, quantity, price, competition, unsold supply), for the last 30 days, 90 days or 12 months, so that I know what drives its sales and how demand is moving before Codal publishes.

## Scope

- Slice A: use case `GetImeCompanyProductsUseCase`, card payload `ime-company-products/v1`, web card (phone + desktop, light/dark), Telegram/Bale picture + text, MCP `get_ime_company_products`, switch `ImeCompanyProducts__Enabled` (off; while off, today's 208 free list stays).
- Slice B: symbol menu item, «بورس کالا» row in the symbol card (156) and comparison card (212), chips under sales answers, catalog/guide question, CHANGELOG line held until the switch is on.

## Out Of Scope

Roadmap R1–R7 (alerts, movers, screener fields, forward book, product page, steel spread, public page); buyers; changes to 205/208 numbers or credits; mapping UI.

## Decisions (Gate A, 2026-12-16)

- OQ-586: 1 credit for a card with data; empty answers free; product trend stays 2.
- OQ-587: default 90 days; 30 days and 12 months by switch on the card or in the words (owner asked 19:55 UTC whether 30 days is possible: yes).
- OQ-588: «بورس کالا» row in the symbol card and comparison card, no extra credit, mapped companies only.
- OQ-589: symbol menu item only for companies with an active IME mapping.
- OQ-590: next roadmap item R1 (watchlist alerts + weekly digest), then R3 (screener fields) — separate Gate A each.
- OQ-591: public browse page later.

## Acceptance Criteria

- AC-1 «محصولات شاراک در بورس کالا» with the switch on returns the card for the last 90 days: total value = Σ `ValueThousandRial` of the company's mapped trades in the window (all markets and contract types), equal to a hand sum on a fixture; change vs the previous window of equal length.
- AC-2 Every product group sold or offered in the window is listed (no 12 cap), sorted by value; groups and grades follow 208 `ImeGoodsNameRules`; rows beyond 10 are behind «نمایش همه (n)».
- AC-3 Per row: value, share of total, quantity (per unit; mixed units split), last cash price in million toman per ton (source unit otherwise), change of the last month's price vs the month before, competition %, demand ÷ supply (unsold offers included), last trade date; offer-only products last with «فروش نرفت · n عرضهٔ بی‌خریدار».
- AC-4 «فروش رفته از عرضه» = Σ sold ÷ Σ offered quantity over rows of the dominant unit only.
- AC-5 Segment filter نقدی / نسیه / سلف / صادراتی filters rows and KPIs client-side from one payload; empty segments are hidden.
- AC-6 Window switch ۳۰ روز / ۹۰ روز / ۱۲ ماه asks the same question with the window word; «… ۳۰ روز اخیر», «… یک ماه اخیر», «… ۱۲ ماه» are understood in text; each switch is a new answer (1 credit).
- AC-7 Tapping a product asks «روند قیمت P X در بورس کالا» (208, 2 credits) and that text routes back to 208.
- AC-8 Credits: 1 for a card with data; free for no mapping, no trades in 12 months, or switch off (today's free list). Billing test covers each.
- AC-9 Telegram/Bale: card picture with caption, text fallback with the top 8 rows.
- AC-10 MCP `get_ime_company_products(symbol, days?)` returns the same numbers as the card.
- AC-11 Symbol menu shows «محصولات X در بورس کالا» only when the answer scope lists X in `imeCompanies` and the capability is available; funds never.
- AC-12 Symbol card and comparison card show the «بورس کالا» row (month-to-date value vs the same days of last month, main product price and month change) for mapped companies only; no row, no extra credit, no failure when the read fails or times out.
- AC-13 Chips «محصولات X در بورس کالا» appear first among the IME chips under monthly sales / production answers while the switch is on.
- AC-14 Read time ≤ 2 s on PostgreSQL for a 12-month window of the largest mapped company (measured; otherwise KPIs from `ImeCompanyMonthlySales`).
- AC-15 With the switch off nothing changes for users (208 list answer and free credit as today).

## Assumptions

- No migration: reads `ImeTrades` (index `ResolvedCompanyId, TradeDate`) and `ImeCompanyMonthlySales`.
- Several producers mapped to one company are summed; their codes are listed in the header.
- Prices of export rows stay in their currency; they are not in the cash price column, only in value.
