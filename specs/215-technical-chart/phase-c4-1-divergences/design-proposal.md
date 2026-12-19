# Feature 215 C4.1 — Divergences on the Sapio chart

Status: Gate A approved by Kamran on 2026-12-18 against 2776dc0d. Gate B approved 2026-12-18. Production activation pending.

## Outcome and boundaries

A signed-in chart user can inspect why two confirmed price swings disagree with an oscillator. Show the evidence on the same dates in both panes. This phase covers web, PWA and messenger chart views. Chat, screeners (including OQ-484), notifications, other patterns and order execution remain separate. References: [215](../design-proposal.md), [199 revised](../../199-technical-analysis/design-proposal-rev1.md), OQ-611 and OQ-612.

## Experience

Open «تحلیل ساپیو» → «واگرایی‌ها». Detection starts off. Explain the daily charge before explicit activation. Default filters select RSI and the MACD line, regular and hidden, confirmed active events only. Histogram and MFI are optional. Only validated detectors can appear. This updates the older F199 hidden default for the chart alone and distinguishes MACD line from histogram.

Show a badge such as «۳ واگرایی فعال» counting distinct filtered events. A compact list sorted by confirmation time shows indicator, direction, type and date. Selecting a row focuses both anchors with context and opens the corresponding pane temporarily. Preserve custom indicator settings, drawings, C3 layers, viewport and saved layouts. If at pane capacity offer a temporary swap with explicit consent. Restore on exit. On phones use a bottom sheet. Use identical dates on price and indicator lines, green/red for bullish/bearish, solid/dashed for regular/hidden, plus textual RD+/RD−/HD+/HD− labels. Clicking a line opens the same detail view.

Show both Jalali dates, prices, indicator values, parameters, confirmation date, invalidation threshold and status in Persian. Explain the direction in one sentence. Confirmation describes geometry and does not guarantee a reversal. Distinguish no matches, unavailable data, insufficient history, disabled detector, insufficient credit and temporary failure.

## Proposed detector contract

Use the server's closed, adjusted daily, weekly or monthly bars and existing confirmed swing engine. Hide the layer on raw charts with a basis explanation. Use only evidence available as of each bar. Freeze the swing rule and data revision with each result. Compare successive confirmed same-side pivots 5–60 bars apart, sampling the oscillator at the exact price pivots. Never bridge missing values. Use full precision for strict comparisons. Equal values do not qualify.

| Type | Pivots | Price | Oscillator |
| --- | --- | --- | --- |
| RD+ | lows | lower | higher |
| RD− | highs | higher | lower |
| HD+ | lows | higher | lower |
| HD− | highs | lower | higher |

Start with RSI(14), MACD(12,26,9) line and histogram separately, MFI(14) only with reliable volume. Regular RSI requires first low below 40 or first high above 60. Require an established rising structure for HD+ and falling structure for HD− using prior confirmed highs and lows. Skip ambiguous structures. Version parameters, including proposed expiry of 20 closed bars after confirmation.

«در حال شکل‌گیری» is optional preview only, visibly provisional and excluded from counts, evaluation and historical confirmed results. Confirm only when the second pivot becomes knowable after its right-hand bars. Reject if a close already breached the second pivot during confirmation. A later close strictly below the second low or above the second high invalidates. Check invalidation before expiry. Keep dated terminal states available through history filters. Never backdate a signal to the pivot. Preserve the prior evidence on data revisions.

## Access and validation

Reuse C3 ChartStructureBilling and its exact daily operation identity across C3 and C4.1 for the same tenant, user, instrument and Tehran day. One credit maximum across devices, indicators, timeframes and retries. A successful scan with zero matches counts. No charge for passive views, disabled or unavailable analysis, failures or local filtering. Validate concurrent requests in both orders and midnight rollover. Device filters do not alter C2.2 quotas or documents.

Start disabled. Run chronological prefix replay and event studies per detector, direction and timeframe. Separate geometric precision on an independently labelled holdout from subsequent returns. Report sample size, false positives, missed events, coverage, confirmation lag and uncertainty. Include sparse trading, queues, adjustments and missing volume. Require Kamran to review labelled examples and approve precision per detector before public display. No sample means no public enablement. Provide independent switches and a global off switch. Check both themes, mobile gestures, pane restoration, linked accounts and billing before rollout.

## Gate A decision

Approve the scope, chart defaults, adjusted-only basis, 20-bar expiry and daily billing including a successful empty scan. After approval prepare the story, acceptance tests and implementation plan for Gate B. No code before both gates.
