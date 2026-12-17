# Feature 215 Phase C3 — Sapio chart structure analysis

Status: Gate A approved by Kamran on 2026-12-17. Gate B approved by Kamran on 2026-12-17.

## Scope and dependencies

Extend the C1 chart with Sapio-generated support and resistance zones, trend lines, and channels. Build on the Feature 199 phase 2 structure design and the adjusted daily bars already consumed by C1. Use one backend calculation and one stored result for chart, screener and answer consumers. The chart overlay and its controls can ship independently of C2. Copying an overlay into a user's editable drawings follows C2.

Work in two increments within C3. First deliver the engine, stored results, and chart overlays to data admins for validation. Then connect screener conditions, the chart answer and Telegram/Bale chart images to those results. Patterns and divergences belong to C4.

See the [chart feature proposal](../design-proposal.md) and [technical analysis proposal](../../199-technical-analysis/design-proposal.md).

## Structure detection

| Output | Proposed rule |
|---|---|
| Confirmed swing | Use closed, adjusted daily bars. Start validation with three bars on either side and reject swings less than 1.5 ATR from the preceding opposite swing. Record the pivot date and the later confirmation date separately. |
| Support and resistance | Cluster nearby confirmed swings into price ranges. Evaluate a starting candidate width of 0.5 ATR. Score zones using distinct touches, recency and rejections. Display the range, touch count, latest touch and strength. |
| Trend line | Use two confirmed swings of the same kind to form a candidate. A third distinct touch is the proposed threshold for showing it by default. Persist the anchor dates and prices. |
| Channel | Fit parallel boundaries using confirmed swings. Require distinct touches on both boundaries and validate the separation and slope before displaying a rising, falling or horizontal channel. |
| Break, retest and role change | Confirm breaks on a closed bar. Record a retest when price returns within tolerance and closes back on the break side. Record a zone's role change as a dated event after confirmation. |

Use the approved Feature 199 pivot and lifecycle semantics. Freeze thresholds and tie-break rules for each algorithm version after review against labelled examples. Replaying a historical cutoff must expose only objects and states that were confirmed by that cutoff.

## Data and rendering

- Run after successful end-of-day bar synchronization. Make repeated processing of the same instrument, data revision and algorithm version idempotent. Isolate per-symbol errors and retain the prior valid result until a complete replacement is available.
- Store geometry, market dates, confirmation date, current state, dated events and algorithm/data versions. Recompute affected instruments after a late adjustment. Read a consistent result version per chart request.
- Expose a signed-in chart query scoped to the same chart audience and the C3 rollout switch. Report no data separately from unavailable or still processing. Keep geometry in market dates and prices so it survives chart zoom and paging.
- Add independently hideable zones, trend lines and channels in the «تحلیل ساپیو» panel. Show overlays on the adjusted daily view initially. Hide unavailable layers on raw, weekly and monthly views and explain the supported view in the panel. Keep the existing chart usable when the structure query fails.

## Limit marker visibility

Add a «نمایش نشانگر حد نوسان» toggle to chart display settings on desktop and in the mobile sheet, including Telegram and Bale Mini Apps. Keep it available whenever the interactive chart is available, independent of the C3 analysis switch.

Preserve the current visible default for existing and new users. Remember the choice locally across refreshes and symbol changes. Apply it immediately to the chart renderer. Turning it off hides both colors of `LimitClose` triangles. Turning it back on restores them. Test both actions with visible candles and after reopening the chart.

The preference applies to rendering only. Stop markers, the live price line, candle data, indicators and the stored `LimitClose` flag retain their existing behavior. The preference is device-local and can ship before C2 saved layouts are available.

## Validation and release

- Replay historical cutoffs to check that future swing confirmations and lifecycle events never appear early. Verify repeat runs, data revisions, trend lines with only two anchors, and adjustments on a known affected instrument.
- Review a labelled sample with bullish, bearish and range periods. Record acceptance thresholds separately for zones, lines and channels during Gate B, including cases with no valid output.
- Verify overlay alignment while paging and zooming, raw/timeframe behavior, and marker toggle persistence on desktop, mobile, Telegram and Bale. Check that the existing stop and live price markers still render when limit markers are off.
- Validate the analysis panel with data admins before enabling it for the signed-in audience. Report acceptance separately for chart overlays and later distribution integrations.

## Gate A decisions

Kamran approved adjusted daily analysis first, third-touch default visibility, the two increments and the independent device-local limit marker toggle (visible initially). See [the implementation plan](tasks.md) for Gate B.
