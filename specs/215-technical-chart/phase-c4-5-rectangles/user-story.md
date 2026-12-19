# F215 C4.5 — Rectangles and trading ranges

## Feature Folder
215-technical-chart/phase-c4-5-rectangles

## User Story
As a chart user I want to locate the selected close within a stable range, see when the range first became knowable and distinguish a wick, a tentative exit and a confirmed breakout.

## Scope
[Approved design](design-proposal.md). Shared desktop, mobile and mini app chart. No live bars, manual drawing changes, saved layout slots, chat, screening, alerts, orders or database migration.

## Acceptance Criteria
- AC01 Scan only completed adjusted daily, weekly and Shamsi monthly groups using Close or Last. Reject stale or mixed inputs, silent fallback and invalid windows including halts, zero trades and unavailable ATR.
- AC02 Use confirmed alternating C3 extremes spanning 10–120 trading intervals. At least four contacts, two per edge, median levels, positive floor and width >= 3 ATR(14). At availability freeze margin m = 0.5 ATR. Contact deviations and displacement per side must each be <= m. Require close crossings of the midpoint between opposite contacts. Reject pre-confirmation exits beyond tolerance.
- AC03 Publish only on last required confirmation. Preserve ID, anchors, edges and availability under prefix replay. Rank by most contacts, least normalized error then earliest origin. Suppress boxes within m on both edges while live. Count later distinct confirmed touches without refitting. Require fresh contacts after termination.
- AC04 Display floor, ceiling, width, age, touch counts, signed distances and unclamped position. For [5000,6000] and m=100, 5800 is 80% inside, 5900 near the ceiling, 6100 unconfirmed at 110%, 6101 confirmed up and 4899 confirmed down on eligible subsequent closes. A wick cannot confirm.
- AC05 Check the 120th subsequent close before expiry. For broken edge E and direction d, project E + d × width only if positive. Freeze invalidation at E − d × m. Record first subsequent retest within the margin closing on breakout side. Strict re-entry beyond margin invalidates. Check invalidation, target then expiry on subsequent closes through bar 20. Interrupt on unusable data. Missing volume stays unknown. Compare breakout volume with the preceding 20 bars only.
- AC06 Default off. Enforce chart and structure audiences before computation. Explain the shared one-credit daily cap per user and instrument before explicit scan, including successful empty scans. Never debit unavailable, failed, stale or insufficient requests, filtering or focus.
- AC07 Persian results show symbol, timeframe, source and Jalali availability. Default to current boxes and active breakouts. Distinguish both directions, near edges, tentative exits and history. Ignore late responses on context changes. Link matching flag or triangle histories without stacking overlays.
- AC08 Native shaded band, edges, midpoint option, contacts, triggers and post-break evidence remain legible on both themes. Restore viewport, indicators and manual drawings after focus. Never persist an automatic box as a drawing.
- AC09 Require regression results, independent analyst holdout metrics, event study and owner review before public enablement.
