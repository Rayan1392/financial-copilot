# User Story: IME physical trades as an early preview of monthly sales

## Feature Folder

`205-ime-monthly-sales-preview`

## Layers / Area

Layers: backend | database | frontend | ops
Area: FinancialData | AI | Administration

## Priority

P1

## Complexity

L (three slices, each released separately)

## Depends On

140-ime-daily-trades-ingestion (specified, not implemented; implemented here as Slice A with the revisions approved at Gate A), 057, 113 (monthly sales read path and answer)

## References

- `specs/205-ime-monthly-sales-preview/design-proposal.md` (Gate A approved 2026-12-14, OQ-522..526)
- `specs/140-ime-daily-trades-ingestion/UserStory.md`, `Design.md`, `Tasks.md`, `source-fields.json` (ingestion and producer mapping requirements, kept as is except where this story says otherwise)
- `docs/monthly-sales-direct-lookup-path.md`, `docs/monthly-activity-alerts.md`
- Data model: `FinancialIngestionDbContext` (`Companies` = `NormalizedCompanyRow`, `MonthlyReports`, `MonthlyReportLineItems`)
- Code: `MonthlyActivityTrendQueryUseCase`, `MonthlyActivityTrendIntentRules`, `AiQueryBillingOperationSelector` (`MonthlySalesTrendOperationCode`), `SemanticCapabilityExecutors`, `DataTools/Codal/CodalReportTools.cs` (`GetMonthlyActivityTool`), `Worker/HistoricalBackfillWorker.cs` and `Financial/Technical/TsetmcHistoricalBackfillService.cs` (backfill run pattern), `src/frontend/src/components/app/monthly-activity-trend-chart.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an analyst or trader using Sapio,
I want to see, during the month, how much a producer has sold on the Iran Mercantile Exchange (بورس کالا) and at what average price, compared with last month and last year, plus a rough range for its coming monthly report,
so that I know before the Codal monthly production/sales report (published from the 1st of next month) whether it is likely to be weak or strong.

## Business Context

Codal monthly reports arrive late; IME physical trades are public the same day. For steel, copper, iron ore, petrochemical, refinery, aluminium and cement producers IME is a large share of sales (Aban 1405: فولاد 94%, فملی 74%, فخوز 65%, شاراک 59%, کگل 53% of Codal sales). No other Sapio feature offers this; it fits the chat answer, the monthly sales chart and the MCP pilot.

## Scope

**Slice A — ingestion (admin only, released alone).** Feature 140 as specified (34 raw fields, raw evidence, source-only fingerprint, producer code from `Symbol` prefix, `ImeProducers` registry with conflicts, manual mapping to one `Companies.Id`, admin mapping screen, re-resolution), with these revisions:
- daily reads at 15:00 Tehran (today) and 08:00 Tehran (yesterday) on Sat–Wed, replacing F140's single 17:00 read;
- admin backfill one Shamsi month per step, newest first, from the current month back to **1400/01** (OQ-524), resumable, ≥ 5 s pause between months;
- mapping *suggestions* (exact normalized name match against `Companies.Name`/`CompanySymbol`), confirmed by an admin click; never applied automatically;
- raw response bodies kept gzip-compressed, deleted 90 days after a successful parse (OQ-526);
- reachability check from the prod host before enabling (the cloud proxy blocks ime.co.ir; IME may refuse foreign IPs).

**Slice B — monthly IME aggregate and estimate (backend, no UI).**
- per mapped company and Shamsi month: sold tonnage, value, weighted average price, trading days, offered vs sold, split spot (نقدی، نسیه، incl. مچینگ) vs forward (سلف);
- month-to-date compared with the same number of trading days of the previous month and of the same month last year;
- calibration per company: `share = IME spot value ÷ Codal monthly sales` for past months; estimate range for the coming report (OQ-523).

**Slice C — what users see.**
- chat answer «فروش بورس کالای X» and close wordings (V2 path);
- «پیش‌نمایش از بورس کالا» row in the existing monthly sales answer while the next report is not out (OQ-525);
- MCP tool `get_ime_monthly_sales` (Feature 204 host);
- admin coverage tab (months backfilled, last successful day, unmapped producers by value).

## Out Of Scope

- Month-close Telegram/in-app message (later, behind a switch; `specs/backlog.md`).
- Product-level matching of IME `GoodsName` to Codal `MonthlyReportLineItems.Title` (backlog).
- IME export ring, futures, options, certificates (گواهی سپرده) and other IME data sets.
- Backfill before 1400/01 (possible later; source has data from 1387/06).
- Cross-provider canonical company identity (unchanged F140 non-goal).

## Functional Requirements

1. **FR-1 Source contract.** `POST https://www.ime.co.ir/subsystems/ime/services/home/imedata.asmx/GetAmareMoamelatList`, JSON body `{Language:8,fari:false,GregorianFromDate:'yyyy/MM/dd',GregorianToDate:'yyyy/MM/dd',MainCat:0,Cat:0,SubCat:0,Producer:0}` with **Shamsi** dates; response `{"d":"<JSON array string>"}`. Base URL, timeout and schedule are configuration. One request per day or per month, never per producer.
2. **FR-2 Units.** `TotalPrice` is thousand rial (`Price × Quantity`); `Price` is thousand rial per `Unit` (rial/kg for tons). Stored raw; the read model converts to IRT_BILLION (`TotalPrice ÷ 10,000,000`) as the rest of the app. Rows with `Quantity = 0` are offers without a trade: stored, excluded from sold figures, counted in offered figures (`arze`).
3. **FR-3 Ingestion** follows F140 FR/AC except the schedule (Scope, Slice A). A day with zero rows on a trading day is "empty", not failed; a day that fails after retries is retried by the next scheduled read.
4. **FR-4 Backfill** per month from the newest month to 1400/01, durable per-month status (Pending/Done/Failed with counts), resume skips Done months, cancel stops after the current month, one run at a time.
5. **FR-5 Mapping suggestions** list for each unmapped producer the `Companies` rows whose normalized name or symbol equals the producer's normalized name; the admin confirms one (creates a Manual mapping, F140 rules apply) or dismisses.
6. **FR-6 Monthly aggregate.** For each `(ResolvedCompanyId, ShamsiYearMonth)`: sold tonnage and value total and per contract group (Spot, Forward), weighted average price (Σvalue ÷ Σquantity, per unit, only for rows with the company's dominant unit), trading days with ≥ 1 sold row, offered tonnage, first/last trade date. Recomputed for the affected months after each import or re-resolution; idempotent.
7. **FR-7 Month-to-date comparison.** For the current month after `n` trading days: the same `n` first trading days of the previous month and of the same month last year (value, tonnage, average price, % change). When the earlier month has fewer than `n` trading days, its full month is used and the answer says so.
8. **FR-8 Calibration and estimate.** For each of the last 6 months with both a Codal report and IME spot value > 0: `share = IME spot value ÷ Codal sales amount`. With ≥ 3 such months and `max share ÷ min share ≤ 1.6` (config), the estimate for a month is `projected spot value ÷ median share`, range `projected ÷ max share … projected ÷ min share`. `projected` = month spot value when the month is closed; mid-month = MTD × (trading days of the previous month ÷ elapsed trading days), only after ≥ 5 elapsed trading days. Otherwise no estimate is shown, only IME figures, with the reason. The estimate is never stored as a Codal value and never feeds metrics, scanners or alerts.
9. **FR-9 Chat answer (Slice C).** «فروش بورس کالای فولاد»، «فروش فولاد در بورس کالا»، «فولاد این ماه در بورس کالا چقدر فروخته»، «پیش‌بینی گزارش ماهانه فولاد»، «گزارش ماهانه آذر فولاد چطور میشه» → IME preview card for the latest month (or the named month). Unmapped/non-IME company → «این شرکت در بورس کالا فروشی ثبت نکرده یا هنوز به نماد وصل نشده». Wordings without «بورس کالا»/«پیش‌بینی گزارش ماهانه» keep their current routes (no regression on 113 wordings).
10. **FR-10 Row in the monthly answer.** The monthly sales answer (113) for a mapped company, when the month after its latest Codal report has IME trades, shows one row: «پیش‌نمایش آذر از بورس کالا: … تن، … میلیارد تومان، میانگین قیمت …٪ نسبت به آبان» and, if FR-8 allows, «تخمین فروش گزارش آذر: … تا … میلیارد تومان».
11. **FR-11 Disclaimer** on every user surface: «فقط فروش داخلی از طریق بورس کالا؛ صادرات و فروش مستقیم در این عدد نیست. تخمین است، نه گزارش رسمی.» plus the company's coverage line «سهم بورس کالا از فروش این شرکت در ۶ ماه گذشته: حدود X٪».
12. **FR-12 Credits.** The chat answer is billed with the existing `MonthlySalesTrendOperationCode` (OQ-529, to confirm at Gate B). The row inside the monthly answer adds no charge.
13. **FR-13 MCP tool** `get_ime_monthly_sales(symbol, months 1–12)` returns the monthly aggregate, MTD comparison and estimate fields with the same rules, same auth/limits as other F204 tools.
14. **FR-14 Admin coverage tab** (in the F140 admin page, tabbed per the owner's UI rule): backfill months status, last successful trading day, rows per day (last 30), unmapped producers ordered by sold value with suggestion count.

## Data / Schema

`FinancialIngestionDbContext`, one migration per slice:
- Slice A (`Feature205ImeTrades`): `ImeImportRequests` (requested range, kind Scheduled/Backfill/Admin, status, attempts, HTTP status, row count, timings, gzip raw body, `RawBodyPurgedAtUtc`); `ImeTrades` (34 source columns, `TradeDate` as `DateOnly` Gregorian + raw Shamsi text, `SourceFingerprint` unique, `ImportRequestId`, `ImeProducerId`, `ResolvedCompanyId`, `MappingResolvedAtUtc`; indexes `(TradeDate)`, `(ResolvedCompanyId, TradeDate)`); `ImeProducers` and `ImeProducerCompanyMappings` as F140 Design §5–6 (filtered unique index on active mapping); `ImeBackfillMonths` (`ShamsiYearMonth` PK, status, counts, timestamps).
- Slice B (`Feature205ImeMonthlySales`): `ImeCompanyMonthlySales` (`ResolvedCompanyId`, `ShamsiYearMonth`, `ContractGroup`, tonnage, value thousand rial, avg price, unit, trading days, offered tonnage, first/last trade date, `ComputedAtUtc`; PK on the first three).

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/admin/ime/import` | `{ fromShamsi, toShamsi }` (≤ 31 days) | import request summary | DataAdmin; same importer as the schedule |
| POST/GET/DELETE | `/api/v1/admin/ime/backfill` | `{ fromShamsiMonth? }` | run + month statuses | DataAdmin; DELETE cancels |
| GET | `/api/v1/admin/ime/producers` | `status, search, page` | producers with mapping/suggestions | DataAdmin |
| GET | `/api/v1/admin/ime/producers/{id}` | — | name variants, recent products, suggestions | DataAdmin |
| GET | `/api/v1/admin/ime/company-candidates` | `q` | `Companies` rows (Name, CompanySymbol, ProviderName, ExternalCompanyId) | DataAdmin |
| PUT/DELETE | `/api/v1/admin/ime/producers/{id}/mapping` | `{ companyId }` | mapping | DataAdmin; triggers re-resolution |
| POST | `/api/v1/admin/ime/producers/{id}/conflict-review` | `{ decision, note }` | producer | DataAdmin |
| GET | `/api/v1/admin/ime/coverage` | — | FR-14 data | DataAdmin |

## AI Query Path (if any)

V2 path: new capability `ime_monthly_sales_preview` with intent rules `ImeSalesPreviewIntentRules`, executor in `SemanticCapabilityExecutors`, billing in `AiQueryBillingOperationSelector`. Missing data → FR-9 message; switch off → the question falls through to its current route.

## UI (if any)

- Admin «بورس کالا» page with tabs «تولیدکنندگان» (mapping, filters: unmapped / conflict / mapped, search), «پوشش داده» (FR-14).
- Chat card `ime-sales-preview-card.tsx` (RTL): month name, tonnage, value, avg price, three % chips (vs previous month same days, vs last year same days, avg price), estimate range bar when available, coverage line, disclaimer. Telegram: the same as text.
- One row under `monthly-activity-trend-chart.tsx` (FR-10).

## Non-Functional Requirements

- Outbound: 30 s timeout; ≤ 3 retries with jittered backoff on network errors/5xx/timeout only; one in-flight IME request per process (semaphore); backfill pause ≥ 5 s; `User-Agent` generic.
- Validation: `d` must parse to an array; reject rows with unparsable `date`, negative quantity/price, or `TotalPrice` differing from `Price × Quantity` by > 1% (counted, logged once per request, not stored).
- Switches (all default off): `ImeTrades__Enabled` (schedule), `ImeTrades__BackfillEnabled`, `ImeSalesPreview__Enabled` (chat answer, monthly row, MCP tool).
- Observability: structured logs per import (range, rows, inserted/skipped, mapped/unmapped value, duration, attempts); warning when 2 consecutive trading days are empty or failed.
- Isolation: IME failures never affect other workers or answers; the monthly answer renders without the row when IME data is missing or slow (read from DB only, never from IME at question time).
- Raw body purge job: daily, bounded batch.

## Acceptance Criteria

- [ ] AC-1 F140 AC-01..AC-15 pass, with the schedule from Scope.
- [ ] AC-2 A live call from the prod host returns rows for a past trading day (recorded in `docs/ime-physical-trades.md`).
- [ ] AC-3 Backfill 1400/01 → current month completes, resumes after a restart without re-importing Done months, and a second run imports 0 new rows.
- [ ] AC-4 Aban 1405 aggregate for MSC/فولاد equals the sum of its source rows with `Quantity > 0` (fixture test) and its value is 65,110 ± 1 billion toman against the live data.
- [ ] AC-5 MTD comparison uses the same number of trading days (unit tests incl. shorter previous month).
- [ ] AC-6 Estimate shown only with ≥ 3 calibration months and spread ≤ 1.6; otherwise the reason is shown (unit tests).
- [ ] AC-7 Chat wordings in FR-9 route to the new capability; the 113 golden wordings keep their routes (golden dataset).
- [ ] AC-8 Monthly answer shows the FR-10 row only when the next month has IME trades and no Codal report yet.
- [ ] AC-9 Every user surface shows the FR-11 disclaimer and coverage line.
- [ ] AC-10 With `ImeSalesPreview__Enabled=false` no user surface changes.
- [ ] AC-11 MCP tool returns the same numbers as the chat answer for فولاد.
- [ ] AC-12 Raw bodies older than 90 days after success are purged; trades stay.

## Assumptions

- The Iran prod host can reach www.ime.co.ir (checked in task A0 before anything is enabled).
- The service stays unauthenticated and keeps its field names; a change shows up as validation failures, not silent wrong data.
- Credits for the chat answer equal the monthly sales trend answer (OQ-529).
- Producer mapping is done by the owner/admin from the suggestions; until a producer is mapped, its company gets no preview.
