# Feature 215 C4.4 — Flags and pennants

Gates A and B explicitly approved together by Kamran on 2026-12-19. Base develop 881bcb9c.
See [chart scope](../design-proposal.md) and [triangle lifecycle](../phase-c4-3-triangles/design-proposal.md).

## Chart experience

Add «پرچم و پرچم سه‌گوش» to analysis on desktop and mobile. Before an explicit scan disclose the shared daily credit ceiling and successful empty result cost. Default to active continuation breakouts. Separate forming and historical results. Filter locally by direction and shape. Direction describes the pole, never a promise of price movement.

Show symbol, interval, selected price source, first detectable Jalali date, pole move, retracement percentage, volume evidence and state. Selecting a result draws the pole, consolidation bounds, confirmed touches and breakout. Show the frozen invalidation level and geometric target only after confirmation. Use high-contrast Persian labels with collision avoidance, distinguish line styles and preserve drawings, indicators and viewport on exit. Discard stale responses on context change.

## Proposed rules for owner review

All thresholds are initial hypotheses in trading bars. Use closed adjusted daily, weekly and Shamsi monthly groups, selected Close or Last and confirmed C3 swings. Reject defective, provisional, mixed-source or fallback-dependent windows and halt crossings. No live candles.

- Pole from adjacent opposite confirmed extrema, 3–20 intervals apart. Require absolute height at least 3 ATR(14) measured at origin and net selected-price displacement at least 65% of summed absolute selected-price changes. Require matching direction and nonzero path.
- Consolidation starts at pole end. Require five alternating confirmed touches including that end, at least two per side, spanning 10–30 intervals. Maximum retracement from pole end using adverse extremes divided by pole height must be at most 50%. Fit upper and lower lines through first and last contacts on each side. Require positive width, intermediate touches and selected closes within 0.5 contemporaneous ATR tolerance through confirmation.
- Flag requires a channel sloping against the pole with absolute width change at most 15% of starting width. Pennant requires a falling upper and rising lower bound, at least 25% contraction and theoretical intersection after confirmation. Reject ambiguous fits. Freeze at last required confirmation, never backdate or refit. Reject earlier breakouts.
- Resolve overlap by identical ordered contact dates and source context. When both detectors are enabled and available, give a matching pennant one canonical entry with a triangle cross-reference. Preserve the original triangle timeline and standalone results if pennants are disabled. Never suppress an earlier signal using future evidence. No second charge or duplicate overlay.
- Starting on the following closed bar, require a close strictly beyond the continuation boundary by 0.5 ATR(14) frozen at availability. An opposite break beyond the same margin fails the setup. Expire unbroken setups at the apex or after 30 intervals from pole end, whichever comes first. Exclude candidates already expired at availability.
- Freeze breakout boundary and project one pole height in the continuation direction. Omit nonpositive targets. On later closes invalidate on re-entry beyond the frozen margin, otherwise check target then expire after 20 bars. Record a retest on boundary contact within the margin and a close on the breakout side. Report consolidation mean volume relative to pole mean and breakout volume relative to preceding consolidation mean. Incomplete volume or zero denominator yields unknown, never a veto.

## Access, risk and rollout

Reuse chart and structure audiences and one shared C3/C4 credit per user, instrument and Tehran day across intervals. No charge for insufficient data, stale requests, errors, focus or filtering. Independent default-off Flag and Pennant switches. Disable either without altering triangle access. No schema change expected. Exclude chat, scanner, alerts and trading actions.

Before activation verify boundary equality, mirrored cases, prefix replay, false poles, wedges, rectangles, ambiguous overlaps, disabled classes, missing volume, concurrent billing and viewport restoration on web, mobile and authenticated mini apps. Evaluate independent analyst holdouts per shape and direction with hard negatives, precision, recall and confirmation lag. Report subsequent outcomes separately. Owner review required before rollout.
