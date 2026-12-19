# Technical analysis (Feature 199) — operations runbook

Specs: `specs/199-technical-analysis/` (design rev 3, phase 0 data, phase 1 overview + screener). Public method page:
`/technical-guide` (content `src/frontend/src/lib/technical-guide/content.ts`).

Everything users see is read from stored rows. No answer computes indicators on request; the nightly jobs do.

## Data path

1. **History** (phase 0): TSETMC daily bars since 1395 in `DailyInstrumentTrades` / `DailyIndexSnapshots`
   (backfill admin `technical-data/backfill`, runbook in `specs/199-technical-analysis/phase-0-data/`).
2. **Adjusted bars** (`AdjustedDailyBars`, generations): nightly after the EOD sync when `TechnicalBars__Enabled=true`.
   Admin: «پوشش داده تکنیکال» (`/admin/data/technical`). Price bands per market from `TechnicalBandPeriods`
   (IRO1/IRO3/IRTK/IRTE applied 2026-12-14; IRO7/IRT1/IRT3 held). IRT1/IRT3 funds use band groups by type
   (`IRT1:LEV`/`:EQ`/`:COM`, same for IRT3) when applied: admin «دامنهٔ نوسان» → «صندوق‌ها به تفکیک نوع» → «اعمال دوره‌ها».
3. **Snapshots** (`TechnicalDailySnapshots`, `TechnicalSignals`, `TechnicalSnapshotRuns`): after the bar refresh when
   `TechnicalSnapshots__Enabled=true`. One daily and one weekly row per eligible instrument (B11 universe), close basis,
   `AlgorithmVersion` 199.1.0. Sub-tab «اسنپ‌شات‌ها»: runs, one instrument's rows, «اجرا با ۶۰ روز گذشته» (builds the past
   60 market days once; MACD-cross screens and the radar's averages need it).

## Answers and switches

All switches are in the production `.env` (passed through `env_file`), then `docker compose up -d api`.

| `.env` name → config key | What it turns on | Credits |
|---|---|---|
| `TECHNICAL_OVERVIEW_ENABLED` → `TechnicalAnalysis__OverviewEnabled` | «تحلیل/وضعیت تکنیکال X», «پیوت X» → overview card (web) / picture (Telegram, Bale) | 1 |
| `TECHNICAL_SCREENER_ENABLED` → `TechnicalAnalysis__ScreenerEnabled` | fixed screen phrasings in chat («سهم‌های با RSI زیر ۳۰», «تقاطع طلایی امروز», «بالای میانگین ۲۰۰ روزه», «نزدیک میانگین ۵۰»، «کراس MACD»، «تکنیکال مثبت قوی», «واچ‌لیست من», «روزانه و هفتگی») and the 12 `TA_*` ready filters of `/scanner` | 2 (an empty list is free); ready filters use the 094 tariff |
| `TECHNICAL_RADAR_ENABLED` → `TechnicalAnalysis__RadarEnabled` | «رادار تکنیکال بازار»: counts per family, each tile asks its list | free |
| `GROUNDED_ANALYSIS_TECHNICAL_ENABLED` → `GroundedAnalysis__DataPack__TechnicalEnabled` | the paid company analysis (163 offer «X را تحلیل کن», 162 «تحلیل کن») also sends the closed-session technical view as a supporting `Technical` section; one «نمای تکنیکال» item; offer text names the session date; dropped first when the prompt is over budget | unchanged (8 / 12 / 16 / 25) |
| `TECHNICAL_INDEX_OVERVIEW_ENABLED` → `TechnicalAnalysis__IndexOverviewEnabled` (needs the overview switch) | «تحلیل تکنیکال شاخص کل / هم وزن / فرابورس / قیمت», «تکنیکال شاخص خودرو» → the overview card of the index; the radar gets a total-index line | 1 (unknown or ambiguous name is free) |

Order before turning them on: `TechnicalBars__Enabled=true` → `TechnicalSnapshots__Enabled=true` → one nightly run (or
«اجرای اسنپ‌شات» on the admin sub-tab) → «اجرا با ۶۰ روز گذشته» once → check a few cards against TradingView (A7) →
OQ-491 legal check → switches. CHANGELOG lines are added in the release after a switch goes on.

## Adjustment factors (BUG-158, change `changes/derived-adjustments`)

- Today's rule (switch off): factors only from the TSETMC AdjPrice feed (`PriceAdjustmentEvents`, Feature 169) plus a
  provisional factor from the base price on the last 10 trading days. The feed lacks most capital increases and every
  fund unit split, so the factor went back to 1 after 10 days (fake 85–99% falls, wrong RSI/crossings).
- `TechnicalBars__DerivedAdjustments=true` (`.env`, default false): `BaseGapAdjustment` reads the whole stored history,
  zero-trade days included. Base price (`PriceYesterday`) below the previous close by more than 0.5% → factor = base ÷
  previous close (fact `DerivedAdjustment` on the ex-date bar). A published event the gap confirms keeps its own factor; a
  published event the stored base price contradicts is not applied; one on a day without a stored base price is applied
  as published; a published event the base price confirms is kept even below 0.5% (small dividends). A base price
  counts only when the day's close and the next stored close are within 10× of it (TSETMC placeholders). A raised base
  price (exchange correction) is applied too (OQ-558). After a day the instrument has no stored row for (a sparse or
  partly back-filled symbol), only a drop to 0.8 or below is read from the base price; published events there apply
  as published. Gaps on the 2 newest days stay provisional (defect). Factors ≤ 0.8 (capital increase, unit split) also
  adjust volume (OQ-557). Index bars are never adjusted.
- Dry run, whatever the switch: coverage report sub-tab «تعدیل از قیمت دیروز» (instruments that would change, events
  by source, published events without support, days without a base price, the 100 largest changes) and
  `GET technical-data/adjusted-bars/{insCode}/adjustments` for one instrument.
- Turning it on: «ساخت گزارش» → review → set the switch, `docker compose up -d api worker` → «تازه‌سازی کامل» (or the
  nightly; DataVersion v3 makes a new generation for every changed instrument) → «اجرا با ۶۰ روز گذشته».

## Market indices (change `changes/index-gauges`)

- Bars: an index has no trade rows, so `EfCoreAdjustedBarInputs` builds its bars from `DailyIndexSnapshots` (one row
  per day, the direct TSETMC row first): close = last = the index value, high/low as stored, open = the previous
  value (TSETMC publishes no index open), volume 0, factor 1. The bar `DataVersion` carries `src:index-values`.
  Every index bar has the zero-trade fact flag (no volume); the first bar has `MissingOhlc`.
- Snapshots run with `hasVolume: false`: MFI, OBV, RVOL are not applicable and the card says so (note `index`).
  Eligibility is the universe's (enough bars).
- Names: «شاخص» is required. Nothing/«کل»/«بورس» = TEDPIX (`IRX6XTPI0006`); «هم وزن» = `IRX6XTPI0026`;
  «فرابورس» = `IRX6XOCI0006`/`IRXZXOCI0006`; «قیمت» (± «هم وزن») = `IRXYXTPI0006`/`…0026`; anything else = an
  industry index by name (symbol «34-خودرو6» → «خودرو»; exact name first, else every name containing the words, up
  to 6, asked back). Test codes («تست…») never match.
- Indices never enter a screen, a radar count, the `TA_*` scanner filters or crossing lists
  (`EfCoreTechnicalScreenReader` drops market `ID` / ISIN `IRX…` codes). No live price line on an index card.

## Screen rules (slice F, own engine)

- Conditions: rating per gauge (needle required, OQ-487), RSI14 level, MACD cross (vote change between two stored
  snapshots), MA crossings (stored signals, window 1–20 bars, failed never count), price above/below or within x% of a
  standard SMA/EMA (5, 10, 20, 30, 50, 100, 200). AND of at most 4; the same condition on daily and weekly = both.
- Ineligible rows (B11: thin trading, halts) never appear; their count is shown.
- Order: youngest event, then summary rating, then symbol (deterministic).
- Combined with fundamentals (FR-9, 2026-12-15): a screen question that also names a fundamental, valuation or Codal
  term («سهم‌های با P/E زیر ۸ و RSI زیر ۳۰») sends the whole question to the general scanner parser (007/008); terms it
  cannot resolve that are technical words are dropped, any other unknown term gets one free sentence. The scanner's
  matching symbols (up to 10 pages of 100) become the technical screen's symbol scope. The card shows «بنیادی:» and
  «تکنیکال:» condition chips; a combined list with symbols costs 3 credits (OQ-478), an empty one is free.
- BUG-167 (2026-12-16): «RSI اشباع فروش/خرید» and «اشباع فروش» alone (optionally «روزانه/هفتگی») are a market screen
  too. A message of indicator words only («rsi», «MACD») goes to the screen, never to symbol lookup. The rules never
  drop a condition: a screen phrasing that also holds a market condition they do not read («رشد», «اصلاح», «حجم»,
  «سقف», «درصد» …, see `TechnicalScreenIntentRules.UnreadMarketWord`) is left to the chat screener's expression parser
  while `ChatScreener:ExpressionsEnabled` is on; off, the screen replies `technical_screen_unread_condition` naming the
  unread word. An empty market-wide RSI-below list adds «پایین‌ترین RSI روزانه در این روز: X با Y» (free).
- Not yet: the typed scanner contract (`SignalCondition`, `ta.*` in expressions, F1–F6 with F204 phase 3 tasks 4–8),
  industry or fund-type scopes, Semantic Intent Layer mapping.

## Sapio chart (Feature 215 «نمودار ساپیو», phase C1)

- Switch: `TechnicalChart__Audience` (`.env` `TECHNICAL_CHART_AUDIENCE`): `Off` (default; every entry point hidden and
  `GET api/v1/charts/bars` answers 404), `Admins` (DataAdmin policy only), `All`. Restart `api` after a change.
- API: `GET api/v1/charts/status` → `{ enabled }`; `GET api/v1/charts/bars?symbol=|insCode=&tf=D|W|M&basis=adjusted|raw&before=yyyy-MM-dd&limit=`.
  Pages go backward from the newest bar (`hasMore`); weekly = Saturday weeks, monthly = Shamsi months, both grouped from
  the adjusted daily bars; `raw` swaps in the stored raw prices. Free (no credit). ETag + `Cache-Control: private, max-age=60`.
- Cache: in-memory per instrument and basis (`TechnicalChart__CacheInstruments`, default 300; `CacheMinutes` 5). The
  version in the ETag changes with the newest bar, the first factor and the confirmed InsCode joins.
- Symbols without adjusted bars (outside the universe, or before the nightly build) answer 404 `NoBars`; indices have
  no adjusted bars yet (OQ-493), so they show «برای این نماد هنوز دادهٔ نمودار نداریم».
- Frontend: `/chart/$symbol` (web), `/m/chart/$symbol` (phone, PWA, Telegram/Bale Mini Apps). KLineChart 10.1.1 is
  loaded lazily (`lib/chart/kline-adapter.ts`, own chunk); the indicators are Sapio's TypeScript port held to
  `tests/fixtures/technical-engine/golden.json` (Vitest + C#). Indicator choices: `localStorage`
  `sapio.chart.indicators.v1`. The page refreshes the newest bar every 60 s while visible.

## Troubleshooting

- «فیلتر تکنیکال هنوز داده‌ای ندارد»: no snapshot rows; check the «اسنپ‌شات‌ها» runs and `TechnicalSnapshots__Enabled`.
- A symbol missing from every list: it is not eligible (sub-tab «دامنهٔ نمادها») or its snapshot is older than the newest
  market date (halted).
- MACD-cross lists empty right after launch: run «اجرا با ۶۰ روز گذشته» (the cross needs yesterday's snapshot).
- Cards a day behind (a session missing from DailyInstrumentTrades): press «تازه‌سازی کامل (داده، کندل، اسنپ‌شات)» on the «اسنپ‌شات‌ها» sub-tab (`POST snapshots/run?refresh=true`): re-reads the TSETMC daily trades, then rebuilds each analysed symbol's adjusted bars right before its snapshots. The nightly bar build also re-reads the daily trades first since 2026-12-15 (session 2026-12-14 was missed by the 17:00 end-of-day read).

## Feature 215 C3 daily structure publication

Migration `20261217204328_Feature215TechnicalStructure` creates TechnicalStructureRevisions, TechnicalStructureObjects and TechnicalStructureEvents. Apply the ingestion migration before enabling publication. The command-line switch in Compose is `TECHNICAL_STRUCTURE_ENABLED` (default false). It maps to `TechnicalAnalysis__StructureEnabled` for the API and worker. Recreate both services after a change.

The existing adjusted-bar and technical snapshot jobs must be enabled for scheduled processing. Each eligible instrument in a snapshot run uses the same adjusted daily close input as its F199 snapshot. Manual runs use the same path. A history run publishes the newest structure revision only. The worker isolates failures per instrument and counts them in TechnicalSnapshotRuns. Re-run the snapshot job after resolving a failed instrument. Identical inputs skip structure calculation even when a run is retried.

Match a revision by InsCode, TradingDate, the F199 daily Close DataVersion and the structure algorithm version. Load objects and events by RevisionId. The current daily snapshot may precede the structure transaction on a failed or ongoing run. Treat a missing matching revision as unavailable. A published revision with zero objects is a valid empty result. Earlier revisions remain available for replay after late adjustments.

To pause publication set `TECHNICAL_STRUCTURE_ENABLED=false` and recreate api and worker. This retains the revision history. The migration's Down operation drops all three tables and their history.

### C3 chart access and billing

Keep TECHNICAL_STRUCTURE_ENABLED=false until the migration and nightly inputs are ready. When enabled the analysis audience defaults to Admins. TECHNICAL_STRUCTURE_AUDIENCE accepts Off, Admins or All and is intersected with TECHNICAL_CHART_AUDIENCE. Automatic messenger sign-in only has user privileges. Use an isolated test audience for messenger acceptance.

GET /api/v1/charts/structure/status returns enabled and creditsPerSymbolPerDay. POST /api/v1/charts/structure takes symbol and the adjusted daily chart version. The browser requests it only on an explicit tap. A stale input requires a reload. Unavailable, processing, empty and stale results bypass charging. The scanner billing operation settles ChartStructureOpened at one credit, with a deterministic reservation ID per tenant, user, instrument and Tehran day. The normal billing middleware handles insufficient balance. A failed request after settlement can be replayed with the same identity.

### Feature 215 C3 — chat and screen checks

- Base images use the V2 technical overview route and require its availability and chart audience All. Ask «نمودار فولاد را نشان بده» or «چارت هفتگی فولاد». Check the symbol, timeframe, latest adjusted close and date against the chart. The shared messenger renderer draws up to 90 OHLCV bars, without paid layers. Verify the informational settlement and repeat delivery in each messenger.
- Structure screening requires the V2 technical screener, chart audience All, StructureEnabled and structure audience All. Chat does not infer a dashboard administrator role. Keep public access off until the labelled quality review. Screening retains the existing screen tariff.
- Compare «کدام سهم‌ها نزدیک حمایت هستند» (2% default), «نمادهایی که امروز مقاومت را شکستند» and «سهم‌هایی که به مقاومت پولبک زدند» against the daily snapshot and its exact published structure revision. The default event window is five market sessions. A revised snapshot must never borrow the previous revision. Check unchanged RSI and sales-trend routes separately.
- To disable structure analysis set TECHNICAL_STRUCTURE_ENABLED=false and recreate the affected services. The free marker preference and basic chart remain independent. No extra migration for these consumers.

### Feature 215 C2.1 — manual drawings

Use the left rail on desktop or «ابزار ترسیم» in the mobile chart. Place one point for horizontal/vertical lines, two for trend lines, rays and Fibonacci retracement, three for a parallel channel. On touch, use «پایان» to accept the preview or «لغو» to discard it. Select a drawing to move, restyle, lock or delete it. Escape cancels placement. Delete removes an unlocked selection. Ctrl/Cmd+Z and Ctrl/Cmd+Shift+Z undo and redo.

The mounted chart page holds up to 200 objects per instrument, timeframe and price basis and 50 undo steps. Reloading or leaving clears the session. Older anchors appear only after their bars load. When a series version changes, a drawing session compares overlapping closed OHLC bars before clearing corrected history. An ordinary newest-bar refresh does not erase drawings. No paid structure request is needed. The visibility button affects only manual drawings.

For a Chrome check run `node scripts/drawing-smoke.cjs` from `src/frontend`. This uses synthetic bars and the real KLineChart adapter. Verify actual Telegram/Bale gestures separately.

### Feature 215 C2.2 — private saved charts

The C2.1 session-only behavior above remains the fallback. Apply the Conversations migration
`20261218155640_Feature215ChartLayouts` first. The default `TECHNICAL_CHART_LAYOUTS_ENABLED=false`
maps to `TechnicalChart__LayoutsEnabled` in the API. A true value also requires chart audience access
and a signed-in user. On staging, check with the chart audience set to Admins before widening access.
Do not change the existing production chart audience just to test layouts. To roll back, disable the
layout flag and recreate the API. Keep the table. The Down migration drops private documents.

Use «تحلیل‌ها و قالب‌ها» on either interactive chart route. Free has one reusable indicator-only template.
Plus, Pro and Max have 10, 20 and 50 combined templates and named charts. Their autosaved slots are
separate and free. Saving a named snapshot is explicit. Opening it replaces the working copy after confirmation.
Switch to the matching instrument/timeframe/basis from the list before opening another context.
Confirm «ذخیره شد» before closing the WebView. Unacknowledged edits live in memory only.
An expired subscription stops chart writes. Previous snapshots stay readable and deletable.

Private POST /api/v1/charts/layouts uses list, slot, open, create, autosave, choose, rename, replace and
delete actions. Copy uses a new create with its own ID. Test linked devices and two independent identities.
Verify stale revisions cannot overwrite a second device, no C3 activation occurs and no credits move.
Missing dates or ambiguous adjustments block restore. Retain the original for review.
On permanent user erasure include ChartLayouts by both TenantId and OwnerId, including deleted rows
which retain revision metadata for retry safety. Never log document contents.

## Advanced chart drawings (215 C2.3)

Deploy the API and web reader with TECHNICAL_CHART_ADVANCED_DRAWINGS_ENABLED=false first. Confirm chart status advertises advancedDrawings and v1 layouts reopen. Enable separately from cloud layouts after device verification. New clients declare clientVersion 2. Advanced items require document v2. A 426 response stops saving and calls for a compatible client. To roll back, disable creation and keep the version-aware API and reader running. Do not downgrade to a writer that ignores document versions. Notes are private plain text inside chart documents. Magnet is local to the device and defaults off. No billing or plan changes.

## Divergences (215 C4.1)

Leave TECHNICAL_CHART_DIVERGENCES_ENABLED and the RSI, MACD, HISTOGRAM and MFI suffixes under TECHNICAL_CHART_DIVERGENCES_ false until independent precision review. The feature also requires chart and structure access. Perform validation offline or in a restricted environment. Before any release check the effective audience. Enabling one family enables its regular and hidden directions for all supported timeframes, so approve every included class first. Disable the family or global switch to roll back and reload open pages.

POST /api/v1/charts/divergences is an explicit paid action. Reuse C3's daily identity even on successful empty scans. Never call it on load or use it for monitoring. GET /api/v1/charts/divergences/status is passive. Daily history excludes live quotes. Weekly and monthly data end before the newest observed group. Selecting an event focuses the main chart, loads older bars if needed and draws matching segments in the candle pane and a temporary evidence pane. If all pane slots are occupied, ask before temporarily replacing the last pane. The return control restores zoom and scroll. If historical prices or dates disagree, skip the overlay and allow inspection of the original evidence in details. Revision changes require an explicit new scan. See tests/ChartStructureValidation/README.md for holdout scoring.

## Double patterns (215 C4.2)

TECHNICAL_CHART_DOUBLE_TOP_ENABLED and TECHNICAL_CHART_DOUBLE_BOTTOM_ENABLED are independent and default off. Require chart and analysis audience membership. No dependency on enabling divergence detectors. GET /api/v1/charts/patterns/status is free. POST /api/v1/charts/patterns is an explicit scan sharing the Tehran daily C3 billing identity, including an eligible empty result. Never call it on load. The latest observed weekly or monthly group is excluded pending a later trading session.

Review labelled top and bottom precision separately for all timeframes before activation. Switch off the affected family and refresh open charts to roll back. An interrupted pattern records an evidence gap, not a price breach.
