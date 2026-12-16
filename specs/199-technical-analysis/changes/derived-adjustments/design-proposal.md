# BUG-158 — Adjusted bars miss capital increases and fund unit splits

**Status: Gate A approved 2026-12-16 04:19 UTC (owner card «تأیید طرح»), OQ-554..556 as proposed.**

## Feature Folder   `199-technical-analysis/changes/derived-adjustments`
## Layers / Area    backend|database · FinancialData|Scanner
## Priority         P0
## Complexity       M
## Depends On       199 phase 0 B3–B7 (adjusted bars), 169 (price adjustment events)
## References       `src/backend/FinancialCopilot.Domain/Financial/MarketPrices/Adjustments/BackwardAdjustment.cs`, `.../Adjustments/PriceAdjustmentEventRules.cs`, `.../Technical/TechnicalBarBuilder.cs`, `src/backend/FinancialCopilot.Infrastructure/Financial/Ingestion/Tsetmc/TsetmcAdjPriceSyncService.cs`, `docs/technical-analysis.md`

## 1. What is wrong (found 2026-12-15 by the browser test of the ready filters)

Adjusted daily bars keep factor 1 across capital increases and fund unit splits, so the adjusted series shows
a fake 80–90% fall on the event day. Every indicator that looks back across that day is wrong.

| Symbol | Event day (TSETMC) | Close before | Base price (`priceYesterday`) after | Real factor | Stored |
|---|---|---|---|---|---|
| تپسی | 2026-11-09 (19 Aban) | 32,840 | 4,920 | 0.1498 (capital increase) | factor 1, no event |
| طلا (fund) | 2026-11-02 (11 Aban) | 1,767,873 | 176,787 | 0.1000 (10:1 unit split) | factor 1, no event |
| سها (fund) | 2026-11-15 (24 Aban) | 1,576,644 | 15,766 | 0.0100 (100:1 unit split) | factor 1, no event |
| جوین | halted 2026-11-22 … 12-07 | 9,570 | 8,820 on 11-23, then 2,560 on 11-24 (zero-trade days) | 0.9216 × 0.2902 | only the 0.9216 dividend, placed on 12-08 |

Visible effects in prod chat: all 6 «RSI زیر ۳۰» hits were false (تپسی real RSI 99.8, shown 20.6); 4 of 8 golden
crosses false (شفارا، وامید، پارسان، حشکوه); SMA200 distances off (ختراک 72% vs 87%, مداران 181% vs 223%).
The same bars feed the scanner's adjusted basis and MCP `screen_market` with `priceBasis: adjusted`.

## 2. Root cause (verified on prod, read-only)

1. **Factors come only from the TSETMC AdjPrice web service** (`PriceAdjustmentEvents`, Feature 169). That feed is
   synced daily (last seen 2026-12-15 20:01 UTC) but does not contain these events: تپسی's newest event is
   2025-06-08 (a dividend), طلا and سها have none. Of the 500 newest events (source dates 2026-06-02 … 12-15)
   only **3 have a factor below 0.7**, although capital increases of that size happen every week. The feed is
   effectively a dividend feed now; capital increases and fund splits arrive late or never.
2. **The fallback only looks 10 trading days back.** `BackwardAdjustment` turns an unexplained base-price gap
   (`priceYesterday` < previous close − 0.5%) into a *provisional* factor only within the last
   `ProvisionalLookbackTradingDays = 10` days. The fallback was meant to bridge the few days until the feed
   publishes; when the feed never does, the factor silently returns to 1 on day 11. تپسی (≈23 trading days ago)
   was adjusted for two weeks and then reverted.
3. **Halted shares change base price on zero-trade days.** جوین's dividend and capital increase both happened
   while it was halted (TSETMC rows with 0 trades whose `priceYesterday` moved). The AdjPrice evaluator puts the
   ex-date on the first *trading* day after the source date and the capital increase is missing entirely.

## 3. Proposed fix

**Base-price chain as the primary source.** TSETMC sets each day's base price (`priceYesterday`) to the previous
close except on a corporate action, so the ratio `priceYesterday(t) ÷ close(t−1)` *is* the adjustment factor
the exchange applied. Over the whole stored history (not only 10 days), and including zero-trade rows:

- A gap below 1 − 0.5% (same threshold as today) is a **derived event** with factor = ratio.
- A derived event on the same day as an applied AdjPrice event within tolerance → one event (AdjPrice id kept,
  marked confirmed by the base price).
- An AdjPrice event that no base-price gap supports (wrong ex-date, as جوین) is not applied to bars; it is
  reported in the admin view. Where `priceYesterday` is missing for a period, AdjPrice events still apply there.
- Ratios above 1 (base price raised) are not applied, as today (OQ-204: a factor above 1 needs a verified event).
- The derived event is a **fact** (`BarFactFlags.DerivedAdjustment`), not the `ProvisionalAdjustment` defect,
  so indicators stay valid. The provisional defect remains only for gaps in the last 2 trading days (a day's
  `priceYesterday` can still be corrected by TSETMC).
- Volume: a derived factor below 0.9 on a day where the catalog share count changed adjusts volume too (as the
  existing `ShareCountChangedExDates`); otherwise volume is flagged `VolumeUnadjusted` for 20 days, as today.

**Where it lives.** One domain rule (`BaseGapAdjustmentRules` next to `BackwardAdjustment`) used by
`TechnicalBarBuilder`. Bars' `DataVersion` gets `adj:v2`, so the first nightly after deploy writes a new generation
for every instrument (no migration needed; generations already exist). Snapshots for the last 60 days are then
rebuilt with the existing admin «اجرا با ۶۰ روز گذشته».

**Checks before relying on it** (Gate B tasks):
- Stored `priceYesterday` coverage per year for the backfill (1395 …) and the direct feed (2026-06 … 11); if a
  period has none, AdjPrice is used there and the coverage report shows it.
- A dry-run admin report (GET): per instrument, derived events, AdjPrice events with no gap, and the number of
  bars whose factor changes. Owner reviews it before the switch is turned on.
- Golden cases: the four symbols above + فولاد (12 known factor changes must stay equal).

**Switch.** `TechnicalBars__DerivedAdjustments` (default true after Gate B; off returns today's behaviour) so a
wrong result can be rolled back without a deploy.

## 4. Alternatives

| Option | Why not (or when) |
|---|---|
| A. Keep AdjPrice, widen the provisional window to the whole history | Same arithmetic as the proposal but keeps the "defect" flag on every bar before the event → most indicators reported Unreliable for years. |
| B. Ask TSETMC / wait for the feed | Out of our control; the feed has missed these events for months. |
| C. Codal capital-increase notices | Exact share counts, but parsing and matching ex-dates is a project of its own; good later as a cross-check. |
| **D. Base-price chain primary, AdjPrice as cross-check (proposed)** | Uses the exchange's own number; works for funds (no AdjPrice at all) and halted shares. |

## 5. Scope and out of scope

In: technical bars (F199) and everything reading them (snapshots, radar, ready filters, scanner adjusted basis,
MCP `priceBasis: adjusted`). Out (OQ-555): Feature 169 `AdjustedPriceService` used by option historical
volatility and the admin adjusted-price view — same root cause, same rule could be reused in a follow-up.

## 6. Open questions (proposed answers)

- **OQ-554** Primary source of adjustment factors for technical bars → base-price chain primary, AdjPrice as
  cross-check (option D).
- **OQ-555** Also switch Feature 169 (`AdjustedPriceService`: option volatility, admin view) to the same rule →
  later, separate change.
- **OQ-556** While the fix is pending, hide technical screens in chat? → No new switch; the ready-filter answers
  already carry the data date; fix is small. (Owner may choose to turn `TECHNICAL_OVERVIEW_ENABLED` / technical
  screen switches off until the deploy.)

## 7. Also found in the same browser test (separate bugs, not in this change)

- «تقاطع طلایی امروز» and «P/S زیر ۲» (short phrasings) reach the guide answer instead of the screen.
- «رشد فروش ماهانه و بالای میانگین ۲۰۰» drops the SMA200 condition silently, uses a 12-month-average base and
  shows a Gregorian period label.
These belong to chat routing (F199 TechnicalScreenIntentRules / F204 phase 4 / F116) and get their own entries.
