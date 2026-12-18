# Feature 215 C2.3 — Advanced manual chart tools

Gate A approved by Kamran on 2026-12-18 (7459340b). Gate B pending · 2026-12-18 · Owner Kamran · Base develop 5eeb86d9

## Outcome and boundaries

A user marks a zone, annotates it, measures a move and compares a manual entry, stop and target. Seven new drawings and one snapping mode join the six [C2.1 tools](../phase-c2-1-drawings/user-story.md). Reuse [C2.2 layouts](../phase-c2-2-layouts/user-story.md). No order execution, market signals, forecasts, new data provider, automatic C3 activation or changes to credits. Brush, three-point projection, patterns, waves and alerts stay outside this increment.

## Interaction

Keep the existing desktop rail and mobile tray. Group lines, shapes and notes, measurement, positions and Fibonacci. Pin the magnet and pointer. Show compact Persian labels with the next required point. A tap previews each anchor on the price pane. Mobile requires «پایان» and offers «لغو». Desktop completes with the final anchor except text, which needs explicit confirmation. Escape cancels. Avoid intercepting shortcuts in editors. Restore pan and pinch on completion or cancellation.

Select to move, edit, lock, hide or delete. A drag or text edit creates one undo step. Validate again on drag end and revert invalid edits. Keep the existing 50-step history. Drawings follow session dates and prices through zoom, paging, resizing, theme and device changes. Recompute labels from anchors on every edit. Never move a missing date to a neighboring candle.

## Proposed tool contracts

| Persian control | Input and output |
| --- | --- |
| مستطیل | Two opposite corners at different dates and prices. Normalize both drag directions. Editable outline and translucent fill. |
| یادداشت | One anchor and 1–200 trimmed Unicode characters, maximum four lines. Plain text, RTL-aware, no HTML, links or executable content. Preserve Persian half-spaces. Save only after confirmation. |
| دامنهٔ قیمت | Two prices A and B, including on the same candle. Show signed B−A in the chart price unit and 100 × (B−A)/A percent, rounded for display only. Require A > 0. |
| فاصلهٔ زمانی | Two distinct candle dates. Show absolute index difference and elapsed calendar days, excluding the starting date. Daily counts session intervals, weekly and monthly count chart intervals. Use actual loaded dates and show a pending state when history is incomplete. Price coordinates are visual handles only. |
| موقعیت خرید | Three anchors: entry E, stop S, target T. Require 0 < S < E < T. Draw labeled risk and reward bands from entry to the rightmost handle. At least one handle must be later than entry. |
| موقعیت فروش | Same controls with 0 < T < E < S. Clearly label as a hypothetical short scenario. No claim that short selling is available for this symbol. |
| فیبوناچی امتدادی | Two distinct dates and prices A, B. Draw A + r × (B−A) for r = 1, 1.272, 1.618, 2, 2.618 in either direction. Display Persian prices and percentages. Hide nonpositive levels. Keep existing retracement unchanged. |
| آهنربا | Persistent device preference, off by default. Snap an individual handle to the nearest visible OHLC of its selected candle within 8 CSS pixels for mouse or 14 for touch. Resolve ties close, open, high, low. Otherwise keep the original price. Show a preview. Do not snap whole-object translation, date-only measurements or restored drawings. |

For both positions use absolute risk |E−S| and reward |T−E|, percentages relative to E, and display reward divided by risk explicitly as «بازده به ریسک». E=100, S=95, T=115 gives 5% risk, 15% reward and 3:1. E=100, S=105, T=85 gives the same short-side result. No fees, leverage, quantity or portfolio sizing. Example extension from 100 to 200 at 161.8% is 261.8.

## Storage, access and compatibility

Manual use stays free for signed-in chart users. Free has one indicator-only template and session drawings. Paid combined named limits remain Plus 10, Pro 20 and Max 50. Autosave stays outside quota. Retain the six instrument/timeframe/basis slots, 200 drawings, 15 indicators and 64 KiB per document. A position counts as one drawing. Never truncate data to fit or send note content to telemetry.

Current ChartDocument accepts only v1 and rejects unknown properties. Introduce a versioned v2 contract for new tools, with explicit per-tool payloads and server validation. Read old v1 unchanged. Write v2 only when needed and retain the original revision for conditional updates. A template never includes a drawing. No new table expected. Prevent stale clients from overwriting v2 through autosave or named replacement. If an unknown version is encountered, suspend writes and display an update notice. Roll out compatible readers before enabling new writes.

Current LayoutAnchors applies the parallel-channel collinearity check to every three-point shape. Scope that check to channels. Validate position ordering separately, including after adjustment. Preserve the source when repricing invalidates a position or evidence is ambiguous. Use the same authoritative adjustment path as C2.2. Never persist derived ratios, chart pixels, library state or provisional handles.

## Verification and release

Use the existing chart adapter for overlays, with deterministic math outside the renderer. Verify pixel-to-price conversion at varying zoom and device scale. Cover typed round trips, malformed text, reversed anchors, gaps, nonpositive inputs, magnet ties, quota boundaries, concurrent edits, live correction and old-client safety. Compare existing drawings, C3 layers, markers and viewport before and after toggles. Verify signed-in desktop, installed PWA and Telegram/Bale separately, including touch editing, keyboard and safe areas.

Propose a separate default-off advanced tools switch. Allow session use when cloud layouts are off. When advanced creation is disabled, retain compatible viewing and protect existing documents. Enabling or disabling tools must not change the audience or activate paid analysis.

## Owner decision

Approved the seven drawings and magnet scope, two-point extension levels, reward-to-risk convention, date counting, and unchanged plan limits. Detailed specifications and implementation planning follow Gate A. No implementation before Gate B.
