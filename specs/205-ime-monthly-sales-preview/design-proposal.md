# Feature 205 — IME physical trades as an early preview of monthly sales

Status: Gate A: Approved by Kamran on 2026-12-14 (answers OQ-522..526 as recommended)
Date: 2026-12-14 · Requested by the owner (thread "Use IME physical trade data to preview monthly sales")

## Feature Folder   `205-ime-monthly-sales-preview`
## Layers / Area    backend · database · frontend · ops — FinancialData, AI, Notifications
## Priority         P1 (proposed)
## Complexity       L (three slices)
## Depends On       140-ime-daily-trades-ingestion (specified, not implemented); 057, 113, 175 (monthly activity read path and alerts)
## References       specs/140-ime-daily-trades-ingestion/*, docs/monthly-activity-alerts.md, MonthlyReports / MonthlyReportLineItems (Noavaran), Codal monthly activity answer (113)

## 1. Why

Codal monthly production/sales reports for month M arrive from the 1st of month M+1 (often days later). The Iran Mercantile Exchange (IME, بورس کالا) publishes every physical trade on the day it is made. For producers that sell mainly through IME (steel, copper, iron ore, petrochemicals, refineries, aluminium, cement), the month-to-date IME tonnage, value and average price tell an analyst roughly whether the coming monthly report is weak or strong, before it is published.

## 2. What already exists

- **Feature 140 (`specs/140-ime-daily-trades-ingestion/`)** — fully specified, marked READY_FOR_IMPLEMENTATION, **no code exists** (no IME type anywhere in `src/`). It covers: daily ingestion of `GetAmareMoamelatList` keeping all 34 source fields and raw evidence, source-only fingerprint/idempotency, producer code from the `Symbol` prefix (`SHPC-PBR1220WWP-00 → SHPC`), an `ImeProducers` registry with name-conflict review, manual mapping producer → one `Companies.Id`, an admin «نگاشت تولیدکنندگان بورس کالا» screen, re-resolution, schedule Sat–Wed 17:00 Tehran.
- F140 explicitly leaves out monthly aggregation, Codal comparison, alerts, AI tools and any user-facing view. Feature 205 is exactly that missing half.
- Monthly sales read path (057/113), monthly alerts (175, BUG-133 late reports) and `MonthlyReportLineItems` with `Title`/`Unit`/`SalesRate` per product already exist.

## 3. Source facts (verified 2026-12-14 from the owner's browser; the cloud proxy blocks ime.co.ir)

| Item | Finding |
|---|---|
| Endpoint | `POST https://www.ime.co.ir/subsystems/ime/services/home/imedata.asmx/GetAmareMoamelatList`, `Content-Type: application/json` |
| Body | `{Language:8,fari:false,GregorianFromDate:'1405/08/01',GregorianToDate:'1405/08/30',MainCat:0,Cat:0,SubCat:0,Producer:0}` — despite the name, dates are **Shamsi** `yyyy/MM/dd` |
| Response | `{"d":"<JSON string>"}` → second parse gives an array of rows with the 34 fields in F140 `source-fields.json` (confirmed, same casing) |
| Paging | None. One call returns the whole range: 1 day ≈ 400 rows / 360 KB / ~3 s; one month (Aban 1405) = 5,160 rows / 4.5 MB / ~4 s |
| History | Data from **1387/06/02**; nothing earlier. Talar names change over time (e.g. 1400 had «تالار کشاورزی», «تالار طلا»; Aban 1405 only industrial, petrochemical/oil, cement) |
| Freshness | Today's trades appear the same day (21 rows already at ~13:00 Tehran) |
| Auth / limits | No auth, no API key, no documented rate limit or terms for this service; robots.txt only disallows `/DownloadHandler.ashx`. We must keep load polite (see §6) |
| Other endpoints | `GetProducers` (`{Language:8}` → ~1,500 `{name, code}`), `GetMainGroups`, `GetCatGroups` (filters) |
| Units | `Quantity` in `Unit` (all «تن» in Aban), `Price` in rial per kg (= thousand rial per ton), `TotalPrice = Price × Quantity` in **thousand rial** |
| Offer-only rows | 604 of 5,160 Aban rows have `Quantity = 0` (offered, not sold). `arze` = offered, `taghaza` = demand |
| Contract types | نقدی، نقدی (مچینگ)، سلف، سلف (مچینگ)، نسیه، نسیه (مچینگ). 901 Aban rows are سلف (forward, delivery months later) |
| `arzehPk` | Not unique per row (fingerprint over source fields stays the right key, as F140 says) |

### Sanity check against Codal (Aban 1405, IME value ÷ Codal monthly sales)

| Company | IME code | IME value (bn toman) | Codal sales (bn toman) | Share |
|---|---|---|---|---|
| فولاد | MSC | 65,110 | 69,629 | 94% |
| فملی | NCI | 68,675 | 93,162 | 74% |
| فخوز | KSC | 15,484 | 23,733 | 65% |
| شاراک | SHPC | 8,711 | 14,725 | 59% |
| کگل | GOLG | 14,686 | 27,925 | 53% |

The signal is strong but the share differs a lot by company (exports, direct sales and delivery timing are not on IME). So the preview must be **per company, against that company's own history**, never "IME = sales".

## 4. Proposed design

### Slice A — Ingestion (implement Feature 140, with small revisions)

Keep F140 as specified, plus:

1. **Schedule**: two reads per trading day — 15:00 Tehran (first look) and next morning 08:00 for the previous day (late rows/corrections). Same importer, same fingerprint, so re-reads are idempotent.
2. **Backfill**: admin-triggered, one Shamsi month per request, newest first, 1405 → 1387/06, with durable per-month progress and resume (same pattern as 057 monthly backfill). ~220 months × 4 s ≈ 15 min of IME time spread with a pause between months.
3. **Mapping help**: F140 forbids automatic mapping and that stays. We add only *suggestions* on the admin screen (exact normalized name match against `Companies.Name`), which an admin confirms with one click. Only producers that are listed companies need mapping (~150 of ~380 active producers).
4. **Network check first** (T205-00): call the endpoint once from the prod server (Iran). IME may refuse non-Iranian IPs, so the worker must run on the Iran host, never via the Linode egress.

### Slice B — Monthly IME aggregate per company (new, domain logic)

A read model `ImeCompanyMonthlySales` (company, Shamsi month, product group) computed from trades with `Quantity > 0`:

- tonnage, value (converted to toman/IRT_BILLION as the rest of the app), weighted average price (Σvalue ÷ Σquantity), trading days, offered vs sold tonnage (demand/supply pressure);
- split by contract type: spot (نقدی/نسیه) vs forward (سلف) shown separately, because a سلف trade is not this month's delivery;
- **month-to-date vs same trading-day count of the previous month and same month last year**, so the comparison is fair mid-month.

Historical calibration (per company): for every past month with both an IME aggregate and a Codal report, keep `share = IME spot value ÷ Codal sales`. The **estimate range** for the coming report = MTD IME value (extrapolated by trading days, or full month once the month is closed) ÷ the company's recent share (median of last 6 months, with min–max as the range). If the company has fewer than 3 calibration months or its share is unstable (spread too wide), we show the IME numbers only, with no estimate.

Per-product price: `GoodsName` ↔ Codal `MonthlyReportLineItems.Title` matching is unreliable, so this phase compares **company-level** average price change only (IME avg price this month vs last month). Product-level matching is backlog.

### Slice C — What users see

1. **Chat answer** «فروش بورس کالای فولاد این ماه» / «پیش‌بینی گزارش ماهانه فولاد» → card: MTD tonnage, value, avg price, % vs last month and last year at the same point, estimate range for the coming monthly report, and the coverage line «سهم بورس کالا از فروش این شرکت در ۶ ماه گذشته: حدود ۶۵٪».
2. **Inside the existing monthly sales answer (113)**: while the next report is not out yet, a small «پیش‌نمایش از بورس کالا» row under the chart.
3. **Month-close note (optional, switch off by default)**: on the 1st of each month, a Telegram/in-app message to users who follow the symbol: «فروش آبان فولاد در بورس کالا ۹٪ بیشتر از مهر بود؛ گزارش کدال هنوز منتشر نشده». Then F175 shows the real report vs the estimate when it lands.
4. **MCP tool** `get_ime_monthly_sales` in Feature 204 for analysts.
5. Admin: mapping screen (F140) + coverage page (months backfilled, unmapped producers by IME value).

Every user-facing view says plainly: «فقط فروش داخلی از طریق بورس کالا؛ صادرات و فروش مستقیم در این عدد نیست. تخمین است، نه گزارش رسمی.»

## 5. Limits (to show users and keep in mind)

- IME is only part of sales: exports, direct contracts, by-products and service income are missing; the share varies 50–95% even among steel/copper/ore companies, and is near zero for many others (they get no preview).
- Timing: Codal reports invoice/delivery; IME is trade date. سلف and late deliveries shift value between months.
- Prices: IME rial price; export price and FX effects are not visible.
- Holding/group companies (e.g. فولاد selling for subsidiaries, IMIDRO rows) can blur who sold what; mapping is per producer code and manual.
- Talar and naming changes over 18 years; old data is useful for calibration only from around 1400 on (older Codal monthly data is limited anyway: Noavaran current API from 1404, archive earlier).
- No official API contract: the endpoint can change without notice. Failures must be visible (admin health, last successful day) and must never block other features.

## 6. Production behaviour (Release It!)

- 30 s timeout per call, max 3 retries with jitter on network/5xx only, then the day is marked failed and retried by the next scheduled read.
- One request at a time to IME; backfill pauses ≥ 5 s between months; no fan-out per producer.
- Validate response: `d` must be a JSON array string; rows with unparsable dates or negative quantities are rejected and counted, not stored.
- Raw response kept compressed per request (≈ 4.5 MB/month raw; ~1 GB for full history uncompressed, far less gzip'd). Retention for raw bodies can be capped (e.g. 90 days) once rows are stored; open question.
- Health: last successful trading day, rows per day, unmapped value share, visible on the admin coverage page; warning log if no rows for 2 trading days.

## 7. Alternatives considered

- **Scrape the HTML page** — no; the JSON service is what the page itself calls.
- **Per-producer calls (`Producer:code`)** — more requests for the same data; one daily range call is enough.
- **Third-party aggregators** (e.g. sites that republish IME) — licensing unclear, adds a dependency; rejected.
- **Show IME numbers only, no estimate** — simpler and safer; offered as option (a) in Q2 below.

## 8. Open questions for the owner (Gate A)

1. Is Feature 140 still the plan for ingestion and manual mapping (with name-match suggestions), or should it change? Recommended: keep 140, add §4 Slice A revisions.
2. Estimate: (a) IME numbers and % change only, (b) also an estimate range from each company's historical share (recommended, hidden when calibration is weak).
3. Backfill depth: (a) from 1387/06 (all), (b) from 1400 (recommended: enough for calibration, less data), (c) from 1403.
4. User surfaces for the first release: chat answer + row in the monthly answer (recommended), month-close message later behind a switch?
5. Credits: same as the monthly sales answer, or its own price?
6. Raw IME response retention: forever, or 90 days after successful parse (recommended)?
7. Order: Slice A first and released alone (admin only) so mapping can start, then B+C (recommended)?
