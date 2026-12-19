# Feature 215 C4.6 — Head and shoulders and inverse head and shoulders

Gates A and B approved together by Kamran on 2026-12-19. Base develop 503d4281e5abb312c9e7e884a0637bed9930717c.
References [F215](../design-proposal.md), [C4.2](../phase-c4-2-double-patterns/design-proposal.md), [C4.5](../phase-c4-5-rectangles/design-proposal.md).
F215 deferred this family to a later stage. C4.6 is the proposed scope requested by the owner. Thresholds below are hypotheses for review.

## Experience

Add an explicit Persian scan for regular and inverse formations in the shared chart panel. Default to active confirmed breaks, with forming, near-break and historical filters. Selecting a result draws five labelled pivots, a neckline extended to the evaluated bar or breakout, and the first knowable date. Distinguish the right shoulder date from confirmation. Before a break show the current trigger. Afterwards mark breakout close, volume evidence, geometric target, retest and invalidation. Use Jalali dates, Persian prices, theme-aware collision handling and compact mobile details. Restore viewport, indicators and manual drawings on exit. Allow inspection of overlapping double patterns without stacking drawings or deleting their history.

## Proposed geometry

Use C3 confirmed swings on completed adjusted daily, weekly and Shamsi monthly groups using the selected Close or Last. Reject invalid OHLC, incomplete adjustments, missing selected prices, zero-trade bars and halt crossings. Work in trading intervals with full precision.

- Require a prior advance for a regular top and a decline for an inverse bottom. Over the 20 completed intervals ending at the left shoulder, require signed net selected-price movement of at least two ATR(14) measured at that shoulder.
- Match five consecutive alternating confirmed pivots. A top is left high, low N1, higher head, low N2, right high. Mirror for a bottom. Span 10–120 intervals inclusive. The two shoulder-to-head durations may differ by at most a factor of two.
- Freeze A = ATR(14) at the latest pivot confirmation. Require shoulder price difference at most A and head prominence beyond both shoulders at least A. Draw N(i) through N1 and N2 using their bar indices. Allow a flat or sloping neckline with absolute N2 minus N1 at most A. Both shoulders must be at least A on the formation side of their own projected neckline. Reject nonpositive projected levels.
- Freeze anchors, margin m = 0.5 A and height H = absolute distance from head to N at the head bar. Key by kind and ordered anchor dates within the chart context. Never refit or backdate. Reject a formation already broken beyond the margin between N2 and availability, excluding the availability bar. At availability and later use only completed selected closes.

## Lifecycle

Let d be −1 for a regular top and +1 for an inverse bottom. Until confirmation evaluate d × (close − N(i)). Strictly greater than m confirms. From −m through +m inclusive is near, otherwise forming. A wick cannot confirm. Cancel on a close beyond the head against the breakout direction by more than m. Expire if projection becomes nonpositive or no break occurs by the 60th subsequent bar, checking the last eligible close first.

At breakout freeze B = N(breakout). Report measured target B + d × H only if positive. Compare volume with the 20 preceding bars, showing unknown for incomplete volume or zero mean. Volume does not veto geometry. On subsequent bars invalidate when d × (close − B) < −m. Record first retest intersecting [B − m, B + m] and closing on the breakout side. Check invalidation, target on close, then expiry at 20 bars. Interrupt on unusable data. Preserve dated history. This frozen reference avoids moving the target after confirmation.

## Release and validation

Propose independent default-off TECHNICAL_CHART_HEAD_SHOULDERS_ENABLED and TECHNICAL_CHART_INVERSE_HEAD_SHOULDERS_ENABLED. Reuse chart and structure audiences, revision checks and the shared C3/C4 cap of one credit per user, instrument and Tehran day. Disclose successful empty scan cost. No charge for errors, stale inputs, insufficient data, focus or filters. No orders, live bars, alerts, scanner, chat or migrations.

Test mirrored series, exact thresholds, slopes, failed breaks, early crossings, prefix replay, triple tops/bottoms, range and double-pattern negatives, billing races, history paging, context switches, desktop, mobile and authenticated mini apps. Require independent analyst-labelled holdout precision, recall and lag per direction, separate event study and owner review before public enablement.
