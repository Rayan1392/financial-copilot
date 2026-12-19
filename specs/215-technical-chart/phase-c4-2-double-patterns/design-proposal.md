# Feature 215 C4.2 — Double tops and bottoms

Gate A approved by Kamran on 2026-12-19 against 6521cd6d. C4.1 validation remains open. Gate B approved by Kamran on 2026-12-19 against 7892e4f9. Rollout pending.

## Outcome

From the Sapio chart analysis panel, select a double top or bottom to focus the two extremes, intervening neckline, confirmation candle and invalidation level. Show Jalali dates, prices and the first date the evidence was knowable. Preserve the user's indicators, drawings and viewport. The chart should explain the formation without predicting returns.

## Geometry

Use the confirmed C3 swings on adjusted closed daily, weekly and monthly bars. Follow [F199 revised](../../199-technical-analysis/design-proposal-rev1.md) section on double bottoms and [F215](../design-proposal.md).

- Require positive prices. The second extreme must be within 3% of the first and 10–120 bars later, inclusive.
- Bottom: choose the highest confirmed intervening swing high, at least 8% above the higher low. Confirm on a close strictly above that neckline. Invalidate on a close at least 3% below the lower low.
- Top: choose the lowest confirmed intervening swing low, at least 8% below the lower high. Confirm on a close strictly below that neckline. Invalidate on a close at least 3% above the higher high.
- Proposed tie rules: earliest equal neckline, most recent qualifying first anchor per second extreme. Reject an intervening breach of the outer extreme or unreliable adjustment history. Evaluate with full precision.
- Use only available evidence. Never publish before all pivots are confirmed. If price crossed early require a close beyond the neckline at or after availability. No retrospective confirmation. Preserve the original event timeline on replay.

## Interaction and decisions for Gate A

Confirmed patterns only by default. Allow an optional forming list. Proposed near-break threshold is 2% on the approach side. Expire unconfirmed patterns 60 closed bars after availability and confirmed events after 20 bars, with invalidation checked first. Display terminal events only through history. Do not count previews as confirmed.

Propose the same explicit daily C3/C4.1 charge identity with a one-credit ceiling per user and instrument across timeframes. Disclose successful empty-scan billing before activation. Filtering and focus are local. Exclude chat, screeners, alerts and target-price projections.

## Validation and release

Keep independent default-off switches. Require exact boundary, strict breakout, gap, tie, invalidation, prefix replay, concurrent charge and viewport tests. Score each pattern separately on independently labelled holdouts and report confirmation lag and subsequent returns separately from precision. Owner review precedes public activation. C4.1 evidence cannot substitute for C4.2 review.
