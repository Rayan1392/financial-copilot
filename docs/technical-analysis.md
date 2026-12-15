# Technical analysis (Feature 199) — operations runbook

Specs: `specs/199-technical-analysis/` (design rev 3, phase 0 data, phase 1 overview + screener). Public method page:
`/technical-guide` (content `src/frontend/src/lib/technical-guide/content.ts`).

Everything users see is read from stored rows. No answer computes indicators on request; the nightly jobs do.

## Data path

1. **History** (phase 0): TSETMC daily bars since 1395 in `DailyInstrumentTrades` / `DailyIndexSnapshots`
   (backfill admin `technical-data/backfill`, runbook in `specs/199-technical-analysis/phase-0-data/`).
2. **Adjusted bars** (`AdjustedDailyBars`, generations): nightly after the EOD sync when `TechnicalBars__Enabled=true`.
   Admin: «پوشش داده تکنیکال» (`/admin/data/technical`). Price bands per market from `TechnicalBandPeriods`
   (IRO1/IRO3/IRTK/IRTE applied 2026-12-14; IRO7/IRT1/IRT3 held).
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

Order before turning them on: `TechnicalBars__Enabled=true` → `TechnicalSnapshots__Enabled=true` → one nightly run (or
«اجرای اسنپ‌شات» on the admin sub-tab) → «اجرا با ۶۰ روز گذشته» once → check a few cards against TradingView (A7) →
OQ-491 legal check → switches. CHANGELOG lines are added in the release after a switch goes on.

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
- Not yet: the typed scanner contract (`SignalCondition`, `ta.*` in expressions, F1–F6 with F204 phase 3 tasks 4–8),
  industry or fund-type scopes, Semantic Intent Layer mapping.

## Troubleshooting

- «فیلتر تکنیکال هنوز داده‌ای ندارد»: no snapshot rows; check the «اسنپ‌شات‌ها» runs and `TechnicalSnapshots__Enabled`.
- A symbol missing from every list: it is not eligible (sub-tab «دامنهٔ نمادها») or its snapshot is older than the newest
  market date (halted).
- MACD-cross lists empty right after launch: run «اجرا با ۶۰ روز گذشته» (the cross needs yesterday's snapshot).
- Cards a day behind (a session missing from DailyInstrumentTrades): press «تازه‌سازی کامل (داده، کندل، اسنپ‌شات)» on the «اسنپ‌شات‌ها» sub-tab (`POST snapshots/run?refresh=true`): re-reads the TSETMC daily trades, then rebuilds each analysed symbol's adjusted bars right before its snapshots. The nightly bar build also re-reads the daily trades first since 2026-12-15 (session 2026-12-14 was missed by the 17:00 end-of-day read).
