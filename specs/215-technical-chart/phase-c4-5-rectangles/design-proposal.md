# Feature 215 C4.5 — Rectangles and trading ranges

Gate A approved by Kamran on 2026-12-19. Gate B approved by Kamran on 2026-12-19. Base develop 43dcbc887afd383e86759db77118e0b688b18cc2.
References [F215](../design-proposal.md), [triangles](../phase-c4-3-triangles/design-proposal.md), [flags](../phase-c4-4-flags/design-proposal.md).

## User outcome

An explicit «مستطیل و محدودهٔ رِنج» scan on web and mobile shows one neutral range until a confirmed breakout establishes direction. Default to current ranges and active breakouts. Filters separate inside, near ceiling, near floor, confirmed up/down and history. Show symbol, source, timeframe, Jalali availability, contacts per side, age, floor, ceiling, width and signed distance from the most recent evaluated close to each edge. Position within the box is 100 × (close − floor) / width. Do not clamp an outside close. Distinguish an outside close awaiting confirmation.

On focus draw a light translucent band from first contact to breakout or final observation, horizontal boundaries, optional dashed midpoint, contact dots and first detectable date. Before breakout show both trigger levels. After confirmation show direction, frozen trigger, breakout close, volume evidence, retest, invalidation and geometric target. Keep prices legible in both themes and on narrow screens. Restore viewport, drawings and indicators on exit. Never persist an automatic range as a manual C2.3 rectangle or consume a layout slot.

## Proposed detector

Thresholds are hypotheses for evaluation. Use completed adjusted daily, weekly and Shamsi monthly groups with selected Close or Last. Reject mixed or missing sources, provisional adjustments, defective OHLC, zero-trade bars and spans across halts. Require valid ATR(14) and confirmed C3 swings. Work in trading intervals.

- At each swing confirmation consider alternating sequences spanning 10–120 intervals with at least four contacts and two on either side. Use median swing highs and lows for ceiling and floor. Freeze A = ATR(14) at availability and tolerance m = 0.5 A. Require positive floor, width at least 3 A, each contact within m of its edge, and first-to-last displacement on each side at most m. Reject closes beyond the band by more than m through confirmation. Require an actual midpoint crossing by selected closes between successive opposite touches to reject wick-only oscillation.
- Publish only at final required confirmation. Rank simultaneous fits by most contacts, least summed absolute contact error normalized by A, then earliest origin. Freeze edges, trigger margin, anchors and identifier. Count later confirmed distinct touches without refitting. While a box lives, suppress overlapping candidates whose two edges each differ by at most m. Require fresh contacts after termination for a replacement at those levels. Preserve earlier snapshots on prefix replay. Within the same chart context, link identical ordered contacts to a previously detected flag or triangle when both scans exist, keeping both histories accessible without stacked overlays. C3 support zones remain independent.
- Inside the band, a distance at most m is near the respective edge. Outside by at most m is unconfirmed, including equality. From the next completed bar, close strictly above ceiling + m or below floor − m confirms. A wick alone cannot trigger. Expire an unbroken range after 120 subsequent bars. Evaluate the final eligible close first. Interrupt on unusable data.
- Freeze the broken edge E and direction d (+1 up, −1 down). Target E + d × width, omit if nonpositive. Invalidation requires d × (close − E) < −m. A subsequent candle intersecting [E − m, E + m] and closing on the breakout side records the first retest. Check subsequent closes for invalidation, target then expiry at 20 bars. Record failed breaks in history. Breakout volume divided by mean of 20 preceding bars is descriptive only. Missing or incomplete volume remains unknown.

## Access, alternatives and rollout

Reuse chart and structure audiences, revision checks and the shared C3/C4 cap of one credit per user, instrument and Tehran day. Disclose cost before scanning including successful empty scans. No charge for insufficient data, stale or failed requests, filters or focus. Discard delayed results on context changes. Proposed TECHNICAL_CHART_RECTANGLE_ENABLED defaults to false. Disable and recreate API to roll back. No migration, live candles, chat, screening, orders or alerts.

A rolling high/low box would drift after breakout. Frozen confirmed touches make the original decision auditable. Four contacts favor earlier detection. Compare against five on development data before freezing thresholds for holdout evaluation.

Verify exact boundaries, prefix replay, false breaks, gaps, limit days, wedges, flags, overlapping boxes, source switches, billing races, paging, themes, mobile and authenticated mini apps. Require independent analyst-labelled holdout precision, recall and lag plus a separate event study of subsequent outcomes and owner review before public enablement.
