# Feature 215 C4.3 — Triangle patterns

Status: Gate A approved by Kamran on 2026-12-19. Base develop 3838d7e7.
References: [F215](../design-proposal.md), [C4.2](../phase-c4-2-double-patterns/design-proposal.md), [price source](../phase-price-source/user-story.md).

## User outcome

In the chart analysis panel, open Triangles explicitly. Default to active confirmed breakouts. Separate forming and near-break candidates from history. Filter ascending, descending and symmetrical independently. Selecting a result focuses the native chart on its confirmed touches, boundaries, theoretical apex, breakout candle, volume evidence, invalidation and measured target. Show Persian prices, Jalali dates and earliest availability. Restore the viewport on exit and retain drawings and indicators. No forecasts, orders, alerts, scanner or chat changes.

## Proposed detector rules for review

Use C3 confirmed swings and C4 closed adjusted daily, weekly and Shamsi monthly groups. Respect Close or Last. Never mix sources, use live quotes, or silently analyze a fallback-dependent series. Keep triangle geometry distinct from the C4.2 neckline model.

- Work in trading-bar coordinates. Match at least five alternating confirmed swing contacts with at least two on each side over 10–120 bars. Fit each boundary through its first and last contacts. Use a tolerance of 0.5 ATR(14) for intermediate contacts and containment, based on the ATR known at each bar. Reject gaps, insufficient warmup, ambiguous fits and crossings. Prior to availability reject closes outside the envelope beyond tolerance.
- Classify a side as flat when its total displacement over the pattern span is at most 0.5 ATR at availability. Ascending requires flat resistance and rising support, descending falling resistance and flat support, symmetrical falling resistance and rising support. Reject parallel ranges and same-direction wedges. Require positive width contracted by at least 25% from the initial width and an apex strictly after availability.
- Earliest availability is the final required swing confirmation. Freeze boundaries at publication. Keep the candidate with most touches, then lowest normalized error, then earliest start for competing fits at the same endpoint. Suppress duplicate events with the same anchors. Do not backdate an early crossing.

## Lifecycle

Forming, near boundary (inside within 0.5 ATR), confirmed on a completed selected-source bar strictly beyond either side by 0.5 ATR. Direction follows actual breakout. Expire unconfirmed setups at the apex or after 60 bars, whichever comes first. Compare breakout volume to the preceding 20 completed bars. Mark elevated at 1.5 times their mean or above. Missing or zero baseline is unknown. Volume is optional evidence, never a confirmation requirement.

After confirmation freeze the breakout boundary value and the initial triangle height. Show a geometric target one height from the boundary in the breakout direction, suppress nonpositive targets. A later touch within the frozen breakout tolerance followed by a close on the breakout side is a retest. A close back through the boundary by more than that tolerance invalidates. Check target on subsequent selected closes only. Prioritize invalidation, then target, then expiry after 20 bars. Record retest separately. Keep terminal events in history.

## Access, cost and evidence

Reuse C3/C4 audience checks and shared one-credit maximum per Tehran day, user and instrument. Disclose successful empty scan billing before activation. No charge for unavailable data, stale requests, filters or focus. Keep separate default-off switches by detector. No database migration anticipated.

All numeric thresholds are initial hypotheses. Test threshold equality, opposite breakouts, missing volume, incomplete groups, adjustment defects, delayed confirmations, prefix replay, deterministic selection, billing concurrency and viewport restoration. Independently label each class and hard negatives, reserve holdout data and report per-class precision, recall, lag and post-event outcomes separately. Owner review before public enablement. Gate B approved by Kamran on 2026-12-19.
