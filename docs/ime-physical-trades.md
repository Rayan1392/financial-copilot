# IME physical and export trades (بورس کالا) — Feature 140 / 205 Slice A (+ export statistics)

Status: Slice A (ingestion + producer mapping, admin only) released in v1.106.0; export statistics («آمار معاملات
صادراتی», owner's choice 2026-12-14: export before Slice B) added on the same importer. Slices B (monthly aggregate,
estimate) and C (chat answer, row in the monthly sales answer, MCP tool) follow. Specs:
`specs/205-ime-monthly-sales-preview/`, `specs/140-ime-daily-trades-ingestion/`.

## Source contract

- `POST https://www.ime.co.ir/subsystems/ime/services/home/imedata.asmx/GetAmareMoamelatList`,
  `Content-Type: application/json`, no auth, no paging.
- Body: `{Language:8,fari:false,GregorianFromDate:'1405/09/22',GregorianToDate:'1405/09/22',MainCat:0,Cat:0,SubCat:0,Producer:0}`.
  The dates are **Shamsi** despite the parameter names.
- Response: `{"d":"<JSON string>"}`; the string is an array of rows with 34 fields (see the fixture
  `tests/FinancialCopilot.UnitTests/Fixtures/Ime/day-1405-09-22-sample.json`). A month is about 5,000 rows,
  4.5 MB, ~4 s. History starts 1387/06/02; a day's trades appear the same afternoon.
- `robots.txt` disallows only `/DownloadHandler.ashx`.
- Reachability: refused from outside Iran (cloud and the device VM got 403). Production must call it from the Iran
  host. First check after deploy = one admin import of a past day (AC-2).

### Export statistics («آمار معاملات صادراتی», `https://www.ime.co.ir/export-stat.html`)

- `GET https://www.ime.co.ir/subsystems/ime/fiziki/export.ashx?f=1405/08/01&t=1405/08/30&m=0&c=0&s=0&p=0&lang=8`
  (`f`/`t` Shamsi, `m`/`c`/`s` groups, `p` producer, all 0). No auth.
- Response: `{"total":n,"rows":[…]}` with 40 fields per row; all rows come at once (a month ≈ 1,100 rows, 1 MB,
  ~13 s). A response whose row count differs from `total` is refused as a paged answer.
- Same field names as the physical rows for the shared fields, plus `ID` (stored as `SourceId`), `NerkhArz`
  (stored as `ExchangeRate`, rial per currency unit, the day's settlement rate), `xNamad_xTolidKonandehPK`, group ids
  and `BasketDetail` (not stored). Producer code = symbol prefix, as for physical rows, so existing mappings apply.
- Units: `Currency` is `دلار` (then `Price` is $/tonne and `TotalPrice` is US dollars) or `ریال صادراتی` (then
  `Price` is rial/kg and `TotalPrice` is **rial**, i.e. `Price × Quantity × 1000`). Contract types:
  `نقدی ($)`, `نقدی ($ مچینگ)`, `نقدی (صادراتی - ریالی)`, `نسیه (صادراتی - ریالی)`, `نقدی (صادراتی ریالی مچینگ)`.
- Aban 1405: 1,078 offers, 595 traded, about $120M plus 26,000 billion toman of export rial, all on «تالار کالای
  صادراتی کیش»; mostly cement, clinker, bitumen and small refineries. Large steel/petrochemical producers export
  outside IME (ملی مس ≈ $3.6M).

## Units and row kinds

| Field | Meaning |
|---|---|
| `Price` | Weighted trade price, rial per unit; `null` when nothing traded |
| `Quantity` | Traded quantity in `Unit` (decimals occur, e.g. 5.6); `0` = offer with no trade (kept, counts as unsold) |
| `TotalPrice` | `Price × Quantity`, **thousand rial**. Billion toman = `TotalPrice / 1e7` |
| `ContractType` | `نقدی`, `نسیه` (spot), `سلف` (forward, delivered later); `… (مچینگ)` = matching-session row |
| `Symbol` | `<PRODUCER>-<PRODUCT>-<n>`; the prefix before the first hyphen is the producer code |
| `SettlementDate`, `bArzehRadifTarSarresid` | Gregorian `yyyy/MM/dd` strings |

- `ValueThousandRial` (derived at import, both markets): physical = `TotalPrice`; export rial = `TotalPrice / 1000`;
  export dollar = `TotalPrice × ExchangeRate / 1000` (null when the rate is missing). Every sum of the admin page and
  of Slice B uses this column. The migration sets it to `TotalPrice` for the physical rows stored before it.
- The price × quantity check scales export rial rows by 1000, so they are not flagged.

- Matching rows (`(مچینگ)`) often share `arzehPk` with the main row and can appear on later days; they add to the
  monthly value (OQ-530, answered 2026-12-14). They are stored as they come.
- Some rows (gold, saffron; 30 in a 1400 month) have `Price × Quantity ≠ TotalPrice`. **Deviation from the NFR:**
  they are stored with `PriceTotalMismatch = true` and counted on the request (column «ناهمخوان»), not rejected.
- Rejected rows (not stored, counted): missing symbol, bad date, date outside the requested range, negative value.

## What is stored

| Table | Purpose |
|---|---|
| `ImeImportRequests` | One row per call: market (`Physical`/`Export`), kind (afternoon, morning, admin, backfill), range, status, counters, gzip raw body (purged after 90 days) |
| `ImeTrades` | The 34 source fields + `Market`, `SourceId`, `ExchangeRate`, `ValueThousandRial`, `ProducerCode`, `ImeProducerId`, `ResolvedCompanyId` (FK `Companies`), `PriceTotalMismatch`; unique `SourceFingerprint` |
| `ImeProducers`, `ImeProducerNames` | Producer registry by code, every name variant seen |
| `ImeProducerCompanyMappings` | Manual mappings with history; at most one active per producer |
| `ImeProducerReviews` | Name-conflict decisions with actor and note |
| `ImeBackfillRuns`, `ImeBackfillMonths` | Backfill runs (one market each) and per-market, per-month state (a Done month is never read again) |

- Identity: SHA-256 over the 34 fields in source order plus the occurrence number of identical rows in one response.
  Export rows add a market prefix, `ID` and the settlement rate, so they never collide with physical rows; physical
  fingerprints are unchanged.
  Re-reading a day stores nothing new; mapping changes never change a row's identity.
- Linkage: a trade gets `ResolvedCompanyId` only through an **active manual mapping** of a producer that has no
  pending name conflict. Suggestions are hints only.
- Name conflict: when a code arrives with a new name, the producer becomes «نام متفاوت»; trades under the new name are
  stored unlinked until review. Trades under the accepted name stay linked. «همان تولیدکننده» accepts the name and links
  everything; «تولیدکنندهٔ دیگر» (note required) disables the mapping and unlinks every trade of the code.

## Schedule (Worker `ImeTradesWorker`, `IME_TRADES_ENABLED`)

- Sat–Wed (Thu/Fri are not trading days), Tehran time:
  - 15:00 reads today; 08:00 reads the last three days (late corrections and matching rows).
  - A failed slot retries every 15 minutes, at most 4 attempts per slot. A request left `Running` by a crash stops
    blocking after 30 minutes.
- Each slot runs for the physical and the export statistics; the markets keep separate slot state, so a failed
  export read never blocks the physical one. `ImeTrades__ExportEnabled=false` (`IME_TRADES_EXPORT_ENABLED`) leaves
  the export market out of the schedule.
- Two empty or failed physical afternoon reads in a row log a warning (`IME afternoon read ...`); the export floor
  has quiet days and is not watched.
- Daily purge of raw bodies older than 90 days.
- One import at a time in a process; an outbound call has a 30 s timeout per attempt, 3 retries with jittered backoff
  on timeout/network/5xx/408/429 only, and a 32 MB response cap.

## Backfill (Worker `ImeBackfillWorker`, `IME_TRADES_BACKFILL_ENABLED`)

- Started from `/admin/data/ime` → «پوشش داده» → «بک‌فیل ماهانه», choosing «داخلی» or «صادراتی» (or
  `POST /api/v1/admin/ime/backfill` `{fromYearMonth: 140508, market: "Export"}`; default last month, physical). The
  current month is left to the schedule. One run (of either market) is active at a time; month states are per market,
  so an export run reads months the physical run already finished.
- Newest month first down to 1400/01 (`ImeTrades__BackfillEarliestYearMonth`), one Shamsi month per call, 5 s pause
  between months, no calls 08:30–14:00 Tehran on trading days.
- A failed month is retried after 10 minutes, at most 3 attempts; then the run ends `Failed` listing how many months
  failed, and a new run retries only those months. Cancel stops before the next month.
- A run started while the switch is off waits; the API says so.

## Admin API (`api/v1/admin/ime`, DataAdmin)

| Method | Route | What |
|---|---|---|
| POST | `import` `{fromShamsi, toShamsi, market?}` | Import now (`market` `Physical` default or `Export`) (≤ 31 days, not after today); 502 when IME failed |
| GET | `import/{id}` | One request's counters |
| POST/GET | `backfill` | Start / list runs and months |
| DELETE | `backfill/{id}` | Ask a run to stop |
| GET | `producers?status=&search=&page=&pageSize=` | Producer list by 90-day sold value |
| GET | `producers/{id}` | Names, products, mappings, reviews, suggestions |
| GET | `company-candidates?q=` | Company rows to map to |
| GET | `bulk-suggestions?limit=` | Unmapped producers whose name matches exactly one company row |
| POST | `bulk-mapping` `{items: [{producerId, companyId}]}` | Confirm ticked suggestions (≤ 100); each is a normal manual mapping |
| PUT/DELETE | `producers/{id}/mapping` `{companyId}` | Map / disable; re-links the producer's trades |
| POST | `producers/{id}/conflict-review` `{decision: SameProducer|DifferentProducer, note}` | Settle a name conflict |
| GET | `coverage` | «پوشش داده» tab |
| GET | `preview?yearMonth=` | Slice B: every mapped company's month (spot, export, forward), estimate and Codal error; default current month |
| GET | `preview/{companyId}?yearMonth=` | One company: comparisons with the previous month and the same month last year, history |
| POST | `monthly-sales/rebuild` | Rebuild `ImeCompanyMonthlySales` from all stored trades → `{months}` |

## Runbook after deploy

1. Migration `Feature205ImeTrades` runs with the API (8 new tables, nothing else).
2. `/admin/data/ime` → «پوشش داده» → «خواندن دستی» for one past trading day (e.g. yesterday). Expect a few hundred
   rows and status «موفق». A failure here means the Iran host cannot reach ime.co.ir: stop and report.
3. Set `IME_TRADES_ENABLED=true` in `.env`, `docker compose up -d worker`.
4. Start the backfill, then `IME_TRADES_BACKFILL_ENABLED=true` + `docker compose up -d worker`. About 70 months; with
   the quiet window it takes a few hours.
5. «تأیید گروهی»: tick the single-suggestion rows that are right and confirm them in one step. Then
   «تولیدکنندگان»: map the largest remaining producers first (sorted by sold value; also listed under «تولیدکنندگان پرفروش بدون
   نگاشت»). Check the company row's symbol before mapping; a code can cover several listed companies' products.
6. No CHANGELOG line until a user-facing switch (Slice C) is on.

### After the export-statistics deploy

1. Migration `Feature205ImeExportTrades` runs with the API: market columns on requests, trades and backfill tables,
   `ValueThousandRial` filled for physical rows, backfill month key becomes (market, month).
2. «خواندن دستی» with «صادراتی» for one past month (e.g. ۱۴۰۵/۰۸/۰۱ to ۱۴۰۵/۰۸/۳۰). Expect about 1,000 rows, «موفق».
3. «خواندن دستی» «صادراتی» for the current month up to today (the schedule then keeps it current).
4. «بک‌فیل ماهانه» with «صادراتی» once the physical run has finished.
5. New producer codes appear (cement, bitumen…); map them in «تأیید گروهی» / «تولیدکنندگان».

## Monthly aggregate and sales estimate (Slice B)

`ImeCompanyMonthlySales` holds one row per company, Shamsi month and group: «Spot» (physical cash/credit), «Forward»
(سلف), «Export», «Other». It is rewritten for the imported months after every import that inserted rows and for the
touched companies after a mapping change; a failure there is logged on the import (`projectionError`) and does not fail
the import. Values are `ValueThousandRial`; matching rows («مچینگ») count and are also summed apart.

The estimate (`ImeSalesPreviewCalculator`, options section `ImeSalesPreview`):

- Share of a past month = (spot + export + forward) ÷ Codal sales of that month. سلف counts in the month it is traded
  (BUG-168, OQ-604, 2026-12-17): فولاد and 17 other mapped companies sell mostly or only by سلف, so leaving it out gave
  them «0» and no estimate. Each company's own share absorbs a later delivery. The chat card, the row under the monthly
  chart and `get_ime_monthly_sales` show the same total (`SalesValue`) with a split «نقدی و نسیه · سلف · صادراتی». The last 6 months with both, within 12 months
  before the target, are used; at least 3 are needed and the largest share ÷ smallest must be ≤ 1.6.
- During the month the value is projected: month-to-date × previous month's market trading days ÷ elapsed trading days,
  only after 5 trading days. A closed month uses its value as it is.
- Estimate = projected ÷ median share; range = projected ÷ largest … projected ÷ smallest share.
- No estimate, with the reason shown, when there is no IME sale, too few days, too few months, or the share is unstable.
- `ImeSalesPreview__Enabled` gates the user surfaces of Slice C and stays off; the admin tab works regardless.

### After the Slice B deploy

1. Migration `Feature205ImeMonthlySales` creates `ImeCompanyMonthlySales` (empty).
2. `/admin/data/ime` → «پیش‌نمایش فروش» → «بازسازی جمع ماهانه» once (fills it from stored trades).
3. Open a closed month (e.g. ۱۴۰۵/۰۸) and look at the «خطا» column for the large companies; then the current month.

## Chat answer, monthly row and MCP tool (Slice C)

Switch: `ImeSalesPreview__Enabled` (`.env` `IME_SALES_PREVIEW_ENABLED`, default false), read by the API's chat
availability. While it is off, nothing below reaches users and the catalog question is hidden.

- **Chat answer** (capability `ime_monthly_sales_preview`, route `ime_sales_preview`, V2 path, gate-routed). Wordings:
  «فروش فولاد در بورس کالا», «پیش‌بینی گزارش ماهانه فملی», «فروش آذر شستا در بورس کالا». Costs 2 credits
  (`AiQuery.MonthlySalesTrend`, OQ-529); «no IME sale» is a free one-sentence reply. Web shows the card
  (`ime-sales-preview-card.tsx`); Telegram and history get the Persian text.
- **Company lookup**: the symbol (ی/ي, ک/ك variants) on `Companies` that have an active producer mapping; with several,
  the one with the largest stored IME total.
- **Row under the monthly sales answer** (FR-10): when the month after the latest Codal report has IME sales and no Codal
  sales yet, `MonthlyActivityTrendResponse.ImePreview` carries one row. It is free and never fails the monthly answer.
- **MCP / Data Tools**: `get_ime_monthly_sales(symbol, month?, months?)` (group «CommodityExchange», public-market data,
  money in thousand rial). Not gated by the switch.
- Disclaimer on every surface: «فقط فروش داخلی و صادراتی از طریق بورس کالا؛ فروش مستقیم و خارج از بورس در این عدد
  نیست. تخمین است، نه گزارش رسمی.»

### Turning it on

1. Compare a closed month in «پیش‌نمایش فروش» with Codal for the big companies.
2. Set `IME_SALES_PREVIEW_ENABLED=true` in the server `.env`, then `docker compose up -d api`.
3. Ask «فروش فولاد در بورس کالا» in chat: card, 2 credits. Ask «روند فروش ماهانه فولاد»: row under the chart while
   the month is not yet in Codal.
4. Add the held CHANGELOG line and guide paragraph (in the Slice C PR body) with the next release.

## Product prices (Feature 208 Slice A)

Read-only over `ImeTrades` (index `ResolvedCompanyId, TradeDate`); no table, no migration, no switch (admin and MCP only).

- **Lines**: cash (نقدی, matching rows included), credit (نسیه), forward (سلف) and export (own currency) are separate
  series; a goods name with two units is split. Rows with quantity 0 are unsold offers: they count in supply/demand only.
- **Price** = Σ `ValueThousandRial` ÷ Σ quantity (export: Σ source total ÷ Σ quantity), shown in toman per ton for
  ton/kg lines (×100, ×100,000 for kg), else per source unit. Base, min and max come from the source price fields,
  scaled by the same factor. **Competition** = volume-weighted (price − base) ÷ base. **Demand ÷ supply** = Σ تقاضا ÷ Σ عرضه.
- **Products** are the company's own goods names grouped by head word («شمش فولادی 5SP» → «شمش»); a product text matches
  the head word first, then an exact name, then contains, then shared words.
- **Admin**: `GET /api/v1/admin/ime/product-prices?symbol=کگهر&product=گندله&fromShamsi=&toShamsi=` (or `companyId`);
  without `product` it lists the products. Tab «قیمت محصولات» in `/admin/data/ime`. Default window 12 months, at most 60.
- **MCP / Data Tools**: `get_ime_product_prices(symbol, product?, from?, to?, granularity=day|month)`.
- Measured: 12 months of one company over 340k stored rows on local PostgreSQL < 2 s (`Ime208ProductPricePostgreSqlTests`).

After deploy, compare three products with ime.co.ir (task A7): گندله کگهر، کاتد فملی، one steel product.

## Product price chat answer (Feature 208 Slice B)

Switch `ImeProductPrice__Enabled` (`IME_PRODUCT_PRICE_ENABLED`, default off). Off, the matcher never routes, so every
wording keeps its current route; the catalog question «روند قیمت گندله کگهر در بورس کالا» is hidden.

- **Wordings** (capability `ime_product_price_trend`, gate routed, no model call): «بورس کالا» plus a price word
  («قیمت», «نرخ») or a product-list word («محصولات»). «روند قیمت گندله کگهر در بورس کالا», «نرخ فروش کاتد فملی در بورس
  کالا», «… در ۶ ماه اخیر / ۲ سال گذشته» (window, default 12 months), «محصولات کگهر در بورس کالا». The share is the run of
  words at the end (then at the start) that resolves exactly to a company; the rest is the product. Without «بورس کالا»
  nothing changes: «قیمت فولاد» stays the share price, «روند فروش گندله کگهر» the Codal product trend.
- **Credits** (OQ-543): a trend card 2 (`AiQuery.MonthlySalesTrend`); the product list, a share without IME trades and a
  product not sold in the window are free. A grade or product chip asks a new trend question.
- **Card**: headline (last trade, month average and change, competition, demand ÷ supply, change over the window), daily
  chart of the cash price with the base price, the last 6 months, credit/forward/export lines apart, grade chips.
- **Codal overlay** (AC-7): the Codal monthly product trend of the same product text; shown only when it resolves to one
  product whose unit is the card's quantity unit (تن), else a one-line note.
- Text (Telegram, history): `ImeProductPriceTextComposer`.
- **Suggestions under sales answers** (owner, 2026-12-15): after the monthly sales chart, product revenue mix, production
  and sales chart and a Codal product trend, up to 4 «روند قیمت {محصول} {نماد} در بورس کالا» buttons, one per product the
  company sold on IME in the last 12 months (largest value first; a Codal product trend puts its own product first),
  after the answer's own suggestions, at most 8 in all. They come from IME trades, not from the Codal product list, and
  stay apart from the Codal «روند فروش {محصول}» buttons. Only while the switch is on (`ImeProductPriceFollowUps`).

### Turning it on

Set `IME_PRODUCT_PRICE_ENABLED=true` in the server `.env`, `docker compose up -d api`, and ask «روند قیمت گندله کگهر در
بورس کالا» and «محصولات کگهر در بورس کالا». Then add the CHANGELOG line held in the PR body.

## Company products card (Feature 214 Slice A)

Switch `ImeCompanyProducts__Enabled` (`IME_COMPANY_PRODUCTS_ENABLED`, default off). It works only with the Feature 208
switch on, because it reuses the same wording rules and capability (`ime_product_price_trend`). Off, the list wording
keeps today's free 208 list (≤12 items, 62 days, chip + last price).

- **Wordings**: «محصولات {نماد} در بورس کالا», «فهرست/لیست/همه محصولات …», with a window «۳۰ روز اخیر», «۳ ماه اخیر»,
  «۱۲ ماه اخیر» (default 90 days, OQ-587). A short window with no trade widens once to 12 months and the answer says so.
- **Figures** (`ImeCompanyProductsCalculator`, payload `ImeProductPriceCard` mode `CompanyProducts`): total value in
  billion toman over all markets (cash, credit, forward, export; export in rial via `ValueThousandRial`), change against
  the previous window of the same length, export and forward share, sold ÷ offered (ton and kilogram rows), and one row per
  product group (head word; «پلی اتیلن» and «پلی پروپیلن» stay apart) with value, share, sold quantity, last cash price,
  change, competition, demand ÷ supply, last trade, and its grades. Offered-but-unsold products come last. Each row also
  carries the four market segments so the web card filters without a new request.
- **Credits** (OQ-586): 1 (`ImeCompanyProductsAnswered` fitted on the reservation); a share without IME trades is free.
- **Card**: KPI tiles, window switch (30 days / 90 days / 12 months, a new question), segment chips, phone list and desktop
  table, grades open per row, «نمایش همه» after 10 rows; a product tap asks its 208 price trend. Telegram/Bale: text
  (top 8 rows) and picture `ime-products`.
- **MCP**: `get_ime_company_products` (symbol, days 1..1830).

### Turning it on

With `IME_PRODUCT_PRICE_ENABLED=true`, set `IME_COMPANY_PRODUCTS_ENABLED=true` in the server `.env`, `docker compose up
-d api`, and ask «محصولات شاراک در بورس کالا» and «محصولات شاراک در بورس کالا در ۳۰ روز اخیر»; compare the totals with the
admin producer drawer (/admin/data/ime). Then add the CHANGELOG line held in the PR body.
