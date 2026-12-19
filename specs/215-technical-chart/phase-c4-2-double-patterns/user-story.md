# User Story: C4.2 double tops and bottoms

## Feature Folder
215-technical-chart/phase-c4-2-double-patterns

## Layers / Area
Technical analysis domain, application, chart API, web and mobile chart clients, operations.

## Priority
P1

## Complexity
High

## Depends On
F199 adjusted history, C3 confirmed swings and daily charge identity, C4.1 closed series and native focus. C4.1 detector activation is independent.

## References
[Approved proposal](design-proposal.md), [plan](tasks.md), [F199](../../199-technical-analysis/design-proposal-rev1.md), [F215](../design-proposal.md).

## Standards Source Of Truth
AGENTS.md, CLAUDE.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/test-baseline.md.

## User Story
As a signed-in chart user I can select a double top or bottom, inspect its two extremes and neckline on the original candles, and see when the evidence became available, confirmed or invalid.

## Business Context
Explain price geometry and timing without a prediction. Use one shared chart-analysis credit per instrument and Tehran day.

## Scope
Adjusted closed daily, weekly and monthly bars. Desktop, mobile, PWA and messenger chart routes. Explicit scanning and local filtering.

## Out Of Scope
Chat, screeners, alerts, price targets, new quotas, activation of C4.1 and production rollout.

## Functional Requirements
Apply the approved geometry. Compare unrounded positive prices. Freeze anchors when all three swings are confirmed. Process closes chronologically. Separate availability, confirmation and termination. Count active confirmed patterns only.

## Data / Schema
Propose on-demand computation without a migration. Return immutable versioned evidence, stable IDs scoped to instrument, timeframe, source and rule revision, three anchor dates and prices, neckline, invalidation price, availability, confirmation, terminal date and state. Preserve the breakout close and as-of date. Do not mix revised history with old evidence.

## API (if any)
Proposed GET /api/v1/charts/patterns/status for free capability discovery and POST /api/v1/charts/patterns for an explicit scan. Accept symbol, timeframe, adjusted basis and chart revision. Server resolves user, instrument and enabled detectors. Return both permitted families together. Distinguish stale, unavailable, insufficient history, insufficient credit, eligible empty and ready outcomes.

## AI Query Path (if any)
None.

## UI (if any)
Persian pattern list, active count, optional forming and history filters. Focus the selected pattern on the price pane. Label the neckline, invalidation and breakout candle. Show Jalali dates and prices in details. Provide return to previous view.

## Non-Functional Requirements
Bound candidate search to 120 bars. Support cancellation. Keep chart library imports behind the adapter. No automatic charge on mount, navigation or refresh.

## Acceptance Criteria
- AC01 Denied, disabled, raw, stale or unevaluable requests yield no paid analysis. Independent top and bottom switches default off.
- AC02 Gaps of 10 and 120 bars qualify, 9 and 121 fail. Absolute deviation divided by first price accepts exactly 3%. Depth accepts exactly 8% relative to the higher low or lower high.
- AC03 Bottom example: lows 100 and 102 require neckline at least 110.16. A close equal to the neckline stays unconfirmed. A higher close confirms. A close at or below 97 invalidates. Top example: highs 100 and 98 require neckline at most 90.16. A lower close confirms. A close at or above 103 invalidates.
- AC04 Earliest tied neckline and latest qualifying first pivot win. Reject intervening breaches, unusable spans and incomplete groups. Never publish before the latest pivot confirmation or backdate an early breakout.
- AC05 Near-break distance is at most 2% of neckline on the approach side. A wick cannot confirm. Invalidation takes priority. Proposed boundary convention: on the 60th subsequent bar allow a valid close to confirm before expiring a pending pattern. Expire confirmed patterns after 20 subsequent bars. Terminal records never revive.
- AC06 Prefix replay reproduces every observable transition without future data, including corrections evaluated as new revisions.
- AC07 One successful scan including an eligible empty result shares the C3/C4.1 daily charge. Simultaneous requests, retries, filtering and timeframe changes never double debit.
- AC08 Selecting a row loads missing history, verifies dates and prices, and fits the anchors and breakout in the main chart. Missing evidence produces an explicit refresh message.
- AC09 Switching focus or leaving restores viewport and preserves manual drawings, saved layouts, indicators and C3 layers. Clear transient data on owner or context changes.
- AC10 Validate each pattern and timeframe on an independent labelled holdout. Public exposure requires owner precision review.

## Assumptions
Gate A approved on 2026-12-19. Gate B approved 2026-12-19. Analyst-labelled data availability unverified.
