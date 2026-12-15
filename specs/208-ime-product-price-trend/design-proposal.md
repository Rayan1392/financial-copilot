# Feature 208 — IME product price trend («روند قیمت گندله کگهر در بورس کالا»)

Status: Gate A: Approved by Kamran on 2026-12-15 (OQ-543..547 as recommended)
Date: 2026-12-15 · Requested by the owner (thread "IME monthly sales preview": «امکان اینکه روند قیمتی یک محصول از یک شرکت را بصورت نمودار دید وجود دارد؟ بطور مثال قیمت فروش تناژی گندله کگهر»)

## Feature Folder   `208-ime-product-price-trend`
## Layers / Area    backend · frontend · ops — FinancialData, AI, Administration
## Priority         P1 (proposed)
## Complexity       M (two slices)
## Depends On       205-ime-monthly-sales-preview (Slice A trades + mapping, released v1.110.0); 129 (Codal product trend, `product_sales_trend`)
## References       docs/ime-physical-trades.md, `ImeTradeRow` (src/backend/FinancialCopilot.Infrastructure/Financial/Ingestion/Persistence/ImeRows.cs), `MonthlyProductTrendResult` (FinancialData/Ingestion/MonthlyProductTrendContracts.cs), specs/205-ime-monthly-sales-preview/*

## 1. Why

Feature 205 sums IME trade values per company and month to estimate the coming Codal sales figure. The owner points out that for a commodity producer the **price** of each product is at least as important: the rate per ton of «گندله» sold by کگهر, how far it cleared above the base price, and whether demand exceeded supply, move days or weeks before the monthly report and the quarterly statements. Today none of this is visible, although every number is already stored.

## 2. What already exists

- `ImeTrades` (Feature 205 Slice A/A2) stores every IME trade with `GoodsName`, `Symbol`, producer, `TradeDate`, `ArzeBasePrice` (offer base price), `MinPrice`/`Price`/`MaxPrice`, `Arze` (supply), `Taghaza` (demand), `Quantity`, `Unit`, `ValueThousandRial`, `Market` (Physical/Export), contract type (cash/credit/forward), and `ResolvedCompanyId` through the producer mapping. Index `(ResolvedCompanyId, TradeDate)` exists, so a per-company read needs no new table or migration.
- History reaches as far as the owner's backfill (338k rows on 2026-12-14).
- Codal per-product monthly trend (`product_sales_trend`, «روند فروش گندله کگهر در ۱۲ ماههٔ اخیر») already computes the **Codal monthly sale rate** per product (`CalculatedSaleRateToman`). It is monthly and arrives after the month ends.
- Feature 205 Slice C card shows only the month's average price change; no per-product view.

## 3. Proposal

### 3.1 The answer

Chat: «روند قیمت گندله کگهر در بورس کالا», «قیمت گندله کگهر در بورس کالا», «نرخ فروش کاتد فملی در بورس کالا», «محصولات کگهر در بورس کالا» (list only). Capability `ime_product_price_trend`, gate-routed on the V2 path like 205 Slice C, behind switch `ImeProductPrice__Enabled` (off).

Card (web) and text (Telegram/history):

- **Chart** of the last 12 months (default; «۶ ماه», «۲ سال» accepted): one point per **trading day** on which the product was sold, plus a monthly line:
  - sale price per unit (volume-weighted: Σ value ÷ Σ quantity), in toman per ton (or the source unit),
  - base price of the offering (dashed),
  - Codal monthly sale rate of the same product (dots) where a Codal product matches (§3.3), so the user sees IME and Codal side by side.
- **Below the chart**: last trade (date, price, competition %), this month vs last month and vs same month last year (average price %, tonnage), monthly table (avg price, min–max, tonnage, competition %, demand ÷ supply).
- **Competition** («رقابت») = (sale price − base price) ÷ base price, volume-weighted; **demand ÷ supply** = Σ تقاضا ÷ Σ عرضه. Unsold offers (quantity 0) count in supply/demand, not in price.
- Forward (سلف) and credit (نسیه) trades are shown apart / excluded from the cash price line by default (credit prices include financing). Export trades are a separate series in USD/ton (or rial for «ریال صادراتی»), never mixed with domestic rial prices.
- Disclaimer: «قیمت معاملات بورس کالا؛ فروش خارج از بورس و قراردادهای بلندمدت در آن نیست.»

### 3.2 Product resolution

The product is found among the **company's own** IME goods (distinct `GoodsName` of its mapped producers' trades in the window), not in a global catalogue:

1. Normalise (ی/ي، ک/ك، نیم‌فاصله، digits) and match the user's words against goods names (contains, then token overlap).
2. One goods name → answer. Several close names (e.g. «گندله» vs «گندله اکسیدی» or steel grades «شمش 5SP»/«شمش 3SP») → a product **group** = the common head word, with the grades listed and a choice chip per grade (free re-ask).
3. No product named («محصولات کگهر در بورس کالا») or not found → list of the company's IME products with last price and month tonnage, each a chip.

### 3.3 Matching Codal products (for the Codal rate overlay)

Best-effort: normalised title match between the IME goods group and the company's Codal product titles (`MonthlyReportLineItems`). When no match or the units differ (ton vs kg), the overlay is left out with a note, never guessed.

### 3.4 Other surfaces

- **MCP / Data Tools**: `get_ime_product_prices(symbol, product?, from?, to?, granularity=day|month)`.
- **Admin** `/admin/data/ime`, new tab «قیمت محصولات»: pick a company → product → same chart; used to check numbers before the switch goes on.
- Optional, later: Feature 205 Slice C card links «روند قیمت محصولات» chips per product.

## 4. Slices

- **A** — read model `ImeProductPriceQuery` (daily + monthly aggregates from `ImeTrades`, product resolution, competition/demand ratio), admin endpoint + tab, MCP tool. No user surface.
- **B** — chat capability, card (chart), Telegram text/picture, Codal-rate overlay, guide question; CHANGELOG line held until the switch is on.

No new table or migration is expected (reads only; indexes exist). If the daily read is slow on the full history, a monthly product aggregate table like `ImeCompanyMonthlySales` is added in Slice A (decided after measuring).

## 5. Risks and assumptions

- **Unit/price semantics**: the price is computed from Σ value ÷ Σ quantity in the row's `Unit`, not from the source `Price` field; at Slice A we check both on a few products (گندله کگهر، کاتد فملی، ورق فولاد) against ime.co.ir. Mixed units within one goods name are split.
- **Goods names change** over the years (spelling, grade). The group key and the list of names per group are shown so a split series is visible.
- **Base price** is set by IME from global prices × exchange rate; competition is meaningful only for cash trades.
- Companies selling mostly outside IME (long-term contracts) show thin or misleading series; the card shows tonnage so a thin month is visible.

## 6. Open questions (proposed numbers)

| # | Question | Recommendation |
|---|---|---|
| OQ-543 | Credits for the chat answer | 2 credits (same as monthly sales / 205 C); the product list is free |
| OQ-544 | Default window and point granularity | 12 months, daily points + monthly line |
| OQ-545 | Credit (نسیه) and forward (سلف) trades in the price line | Excluded from the main line, shown in the monthly table apart |
| OQ-546 | Codal monthly rate overlay in Slice B | Yes, only when title and unit match |
| OQ-547 | Price unit shown | toman per ton (source unit when not ton) |

## 7. Out of scope

Price alerts (e.g. «قیمت گندله ۱۰٪ بالا رفت»), global benchmark prices (LME, China), forecasting margins from prices, non-IME price sources.
