# Feature 214 — IME company products list and the IME product roadmap («محصولات X در بورس کالا»)

Status: Gate A: Approved by Kamran on 2026-12-16 19:55 UTC («با گیت A موافقم»; OQ-586..591 as recommended)
Date: 2026-12-16 · Requested by the owner: «چطور میشه کل محصولات یک شرکت را در یک فهرست مشاهده کرد شبیه آن چیزی که در پنل ادمین پیاده سازی شده … بعنوان یک مدیرمحصول نرم افزار مالی و بورس کالا و متخصص UI/UX پلن بده که چطور بصورت مفید از این دیتای بورس کالا در ساپیو استفاده کنیم. علاوه بر مواردی که الان داره استفاده میشه.»

## Feature Folder   `214-ime-company-products`
## Layers / Area    backend · frontend · telegram-gateway — FinancialData, AI, Notifications
## Priority         P1 (slice A–B, proposed); roadmap items P1–P3
## Complexity       M for slices A–B; roadmap items sized below
## Depends On       205-ime-monthly-sales-preview (trades, mapping, `ImeCompanyMonthlySales`), 208-ime-product-price-trend (product groups, price calculator, list mode), 212-symbol-comparison-card, 156 symbol card, 175 monthly activity alerts
## References       docs/ime-physical-trades.md, `ImeTradeRow` / `ImeCompanyMonthlySalesRow` (Infrastructure/Financial/Ingestion/Persistence/ImeRows.cs), `GetImeProductPriceCardUseCase` + `ImeProductPriceCardBuilder.ProductList` (Application/FinancialData/Ime/ImeProductPriceCard.cs), `src/frontend/src/components/app/ime-product-price-card.tsx` (`ProductList`), `src/frontend/src/lib/chat/symbol-prompts.ts`, admin `ime-data-page.tsx` producer drawer

## خلاصه (فارسی)

- **پاسخ کوتاه به پرسش:** کاربر همین حالا می‌تواند بنویسد «محصولات شاراک در بورس کالا» (Feature 208، رایگان). ولی این پاسخ فقط فهرست تراشه‌ها با آخرین نرخ است: حداکثر ۱۲ کالا، ۶۲ روز، بدون ارزش فروش، سهم هر کالا، مقدار، رقابت، عرضهٔ بی‌خریدار و جدایی نقدی/نسیه/سلف/صادراتی؛ و در منوی نماد هم نیست، پس کسی آن را پیدا نمی‌کند.
- **پیشنهاد اصلی (برش A–B):** همان پرسش، کارت کامل «محصولات X در بورس کالا» بدهد، مثل کشوی تولیدکننده در پنل ادمین ولی برای سرمایه‌گذار: جمع ارزش فروش ۹۰ روز و تغییرش، درصد فروش‌رفته از عرضه، جدول همهٔ کالاها (ارزش، سهم، مقدار، آخرین نرخ تومان/تن، تغییر ماه، رقابت، تقاضا÷عرضه، آخرین معامله)، گریدها زیر هر کالا، فیلتر نقدی/نسیه/سلف/صادراتی، بازهٔ ۳۰/۹۰ روز/۱۲ ماه. زدن روی هر کالا همان نمودار روند قیمت (۲ اعتبار) را می‌دهد. ورودی‌ها: منوی نماد (فقط برای شرکت‌های نگاشت‌شده)، تراشه زیر پاسخ فروش ماهانه، ردیف «بورس کالا» در کارت خلاصهٔ نماد و کارت مقایسه. تلگرام/بله: متن یا تصویر کارت.
- **نقشهٔ راه بعدی (هر کدام Gate A جدا):** (۱) گزارش هفتگی و هشدار بورس کالا برای نمادهای دیده‌بان؛ (۲) بیشترین تغییر قیمت کالاها در بازار؛ (۳) فیلتر بازار با ستون‌های بورس کالا؛ (۴) پیش‌فروش (سلف)؛ (۵) صفحهٔ کالا (مثلاً «میلگرد در بورس کالا»)؛ (۶) فاصلهٔ قیمت زنجیرهٔ فولاد؛ (۷) صفحهٔ عمومی «بورس کالا» شبیه پنل ادمین.
- **اعتبار پیشنهادی:** کارت کامل ۱ اعتبار (پاسخ ساده‌ی فعلی رایگان بود، OQ-543)، روند قیمت همان ۲، ردیف کارت خلاصه و مقایسه بدون اعتبار اضافه.
- **چیزهایی که نداریم:** نام خریدار، نام گروه کالا (فقط شناسهٔ عددی `1-49-464` ذخیره شده)، و نگاشت همهٔ تولیدکنندگان. پاسخ‌ها باید این را صادقانه بگویند.

## 1. Why

The admin producer drawer shows, for one IME producer, every good it sold in the last 90 days with value and last trade. The owner wants investors to get the same overview per **listed company**, and a plan to turn the stored IME data into more user value than the three surfaces we have (205 monthly sales preview, 208 product price trend, PR 196 price chips under sales answers).

For an investor in a commodity producer, the IME tape answers, weeks before Codal: *what does it sell, at what price, is demand strong (competition, unsold supply), and is the mix shifting (export, forward)?*

## 2. What we actually store (checked in code, 2026-12-16)

| Data | Where | Usable for |
|---|---|---|
| Every physical and export trade/offer: goods name, symbol (`PRODUCER-PRODUCT-n`), producer, contract type (نقدی، نسیه، سلف، مچینگ), base price, min/avg/max price, supply (`Arze`), demand (`Taghaza`), sold quantity, unit, value (`ValueThousandRial`, export converted at `NerkhArz`), delivery and settlement dates, warehouse, hall (`Talar`), supplier broker, packing | `ImeTrades` (338k+ rows; 15:00 and 08:00 schedule; history to the owner's backfill) | everything below |
| Offers with quantity 0 (unsold) | `ImeTrades` | unsold-supply signal |
| Producer → company mapping (manual + bulk confirm) | `ImeProducers`, `ImeProducerCompanyMappings` | per-company views; coverage limited to mapped producers |
| Company × month × group (Spot/Forward/Export/Other) value, quantity, avg price, offered quantity | `ImeCompanyMonthlySales` | fast monthly figures (symbol card row, comparison row, screener) |
| Product grouping by head word + grades, cash/credit/forward/export price series, competition, demand ÷ supply | Feature 208 `ImeProductPriceCalculator`, `ImeProductGroupView` | product rows, movers |
| `Category` | only numeric ids `main-cat-sub` (e.g. `1-49-464`) | sector filters need a name lookup (IME group service; the cloud gets 403, the Iran host works) |
| Buyers | **not published** by IME | — (out of scope) |

Today's user surfaces: «فروش X در بورس کالا» (205 C, 2 credits), «روند قیمت گندله کگهر در بورس کالا» (208 B, 2 credits), «محصولات X در بورس کالا» (208 B list mode, free, ≤ 12 items, 62 days, chip + last price only), PR 196 chips. None is in the symbol menu.

## 3. Proposal — slices A and B: the company products card

### 3.1 Answer

Same wordings as today's list mode (no routing change): «محصولات شاراک در بورس کالا», «کالاهای فولاد در بورس کالا», «فملی در بورس کالا چه می‌فروشد» (added), with optional window «۳۰ روز / ۹۰ روز / ۱۲ ماه». Default 90 days (same as the admin drawer).

Card (mockups: `mockups/phone-company-products-*.png`, `mockups/desktop-company-products-*.png`):

- **Header:** «محصولات X در بورس کالا», window dates, producer code(s) (a company can have several producers; codes listed).
- **KPI strip:** total value (billion toman); change vs the previous window of equal length; «فروش رفته از عرضه» = Σ sold ÷ Σ offered quantity (same unit only); desktop adds export and forward share.
- **Segment filter:** همه · نقدی · نسیه · سلف · صادراتی (client-side filter over one payload; empty segments hidden).
- **Rows, all products** (no 12 cap; sorted by value; collapsed after 10 with «نمایش همه (n)»): product group, grades underneath (expand), value + share bar, quantity, last cash price (million toman per ton, source unit when not ton), change vs previous month, competition %, demand ÷ supply, last trade date. Products only offered (no sale) appear last as «فروش نرفت · n عرضهٔ بی‌خریدار».
- Tapping a product asks «روند قیمت P X در بورس کالا» (208, 2 credits) — same phrase a user can type.
- Footer: method note + «فروش خارج از بورس و قراردادهای بلندمدت در این فهرست نیست.»
- Chips: top product trend, «فروش X در بورس کالا این ماه», «روند فروش ماهانه X».
- Empty states: company has no mapped producer → «برای این شرکت تولیدکننده‌ای در بورس کالا ثبت نشده» (free); mapped but no trade in window → widen to 12 months once, else free sentence.
- Telegram/Bale: card picture with a caption (F191 renderer) and a text fallback (top 8 rows).

### 3.2 Entry points (`mockups/phone-entry-points-*.png`)

1. **Symbol menu** item «محصولات X در بورس کالا», shown only when the answer-scope endpoint (BUG-145) says the company has an active IME mapping (new list `imeCompanies` in `GET /api/ai/v1/symbols/answer-scope`) and the capability is on.
2. **Symbol summary card (156) and comparison card (212):** one row «بورس کالا»: this month's value to date vs the same days of last month, main product price and change; read from `ImeCompanyMonthlySales` + one product read; no extra credit; hidden for unmapped companies.
3. **Chips** under monthly sales / production answers (extends PR 196): «محصولات X در بورس کالا» first.
4. Guide question in the askable catalog.

### 3.3 Backend shape

- Extend `GetImeProductPriceCardUseCase` list mode into its own use case `GetImeCompanyProductsUseCase` (Application), reusing `ImeProductPriceCalculator`, group views and the `(ResolvedCompanyId, TradeDate)` index; one trades read per answer (90 days of a big company ≈ a few thousand rows). If 12 months is slow, read monthly rows from `ImeCompanyMonthlySales` for the KPI strip and trades only for the product table.
- Card payload versioned (`ime-company-products/v1`); the old list payload stays readable for history.
- MCP: `get_ime_company_products(symbol, days?)`.
- Switch `ImeCompanyProducts__Enabled` (off); while off, today's free list answer stays.
- No migration expected.

### 3.4 Slices

- **A** — use case, card payload, web card (phone + desktop), Telegram/Bale picture + text, MCP tool, tests. Switch off.
- **B** — symbol menu item (answer scope), symbol card + comparison row, chips, guide question, CHANGELOG line held until the switch is on.

## 4. Roadmap — further uses of IME data (each its own Gate A later)

| # | Idea | Value for the user | Data ready? | Size | Priority |
|---|---|---|---|---|---|
| R1 | **Watchlist IME alerts + weekly digest** (`mockups/telegram-digest-alert-*.png`): weekly Telegram/in-app summary for watched symbols (value vs last week, main product price change, unsold supply); event alerts: main product price ±8% vs last month's average, ≥ 40% of offered quantity unsold two sessions running, a large forward sale | Earliest signal, without asking; retention | Yes; reuse F175 monthly-activity alert pipeline and alert rules | M | P1 |
| R2 | **Market price movers** «بیشترین تغییر قیمت در بورس کالا این هفته» (`mockups/phone-market-movers-*.png`): product groups across producers, week vs week, filter by hall/group, linked listed symbols | Market-wide commodity view in one answer; lead for steel/petrochemical sectors | Yes (needs group-name lookup for nice filters; hall works now) | M | P2 |
| R3 | **Screener fields** in F204/F210 expressions: `ime_value_mom`, `ime_value_yoy`, `ime_competition`, `ime_unsold_ratio` («شرکت‌هایی که فروش بورس کالای این ماه‌شان ۲۰٪ رشد کرده») | Turns IME into stock ideas | Yes (`ImeCompanyMonthlySales`) | S–M | P2 |
| R4 | **Forward sales (سلف) book**: presold quantity and value by delivery month per company | Revenue already locked in for coming months | Yes (`ContractType`, `DeliveryDate`) | S | P2 |
| R5 | **Product page / answer** «میلگرد در بورس کالا»: price, tonnage and competition per producer, who sold most, linked symbols | Sector analysis | Needs group-name lookup + goods-name normalisation across producers | M–L | P3 |
| R6 | **Steel chain spread**: گندله → آهن اسفنجی → شمش → میلگرد price spread per ton over time | Margin signal for each chain step | Yes, but product matching rules per chain | M | P3 |
| R7 | **Public «بورس کالا» page** like the admin page: producers list (mapped ones by symbol) → sheet with the 3.1 table | Browsing without typing; SEO | Reuses slice A payload | M | P3 |

Not proposed: buyer analysis (not published), price forecasts, non-IME global prices (out of scope of 208 too).

## 5. Risks and assumptions

- **Mapping coverage and errors**: only mapped producers count (فجهان's +110% in 205 shows a suspect mapping). The card shows producer codes so a wrong mapping is visible; slice A adds an admin «پوشش» count of mapped vs unmapped value per month.
- **Units**: «فروش رفته از عرضه» and tonnage sums only across one unit; mixed units are split rows.
- **Matching rows** add to sold quantity on later days; the 208 calculator already handles them.
- **Export** rows in USD are converted at the settlement rate for value; prices stay per their own currency, never mixed into the cash line.
- Delivery mechanics: the 08:00 re-read updates the last three days, so today's numbers can move by the next morning; the card shows the read time.

## 6. Open questions (proposed numbers)

| # | Question | Recommendation |
|---|---|---|
| OQ-586 | Credits for the full products card (today's simple list is free, OQ-543) | 1 credit for a card with data; empty answers free; product trend stays 2 |
| OQ-587 | Default window | 90 days (as the admin drawer); 30 days and 12 months accepted |
| OQ-588 | Symbol card and comparison card «بورس کالا» row | Yes, month-to-date value vs same days last month + main product price; no extra credit; mapped companies only |
| OQ-589 | Symbol menu item | Yes, only for companies with an active IME mapping |
| OQ-590 | Which roadmap item comes after slices A–B | R1 (watchlist alerts + weekly digest), then R3 screener fields |
| OQ-591 | Public browse page (R7) now or later | Later; chat card + menu first, page reuses the same payload |

## 7. Out of scope

Buyers, forecasts, non-IME prices, changing 205/208 numbers or credits, mapping UI changes.
