# User Story: C4.1 chart divergences

## Feature Folder
215-technical-chart/phase-c4-1-divergences

## Layers / Area
Domain, Application, Infrastructure, API, frontend, operations. Technical analysis and chart billing.

## Priority
P1

## Complexity
High

## Depends On
F199 adjusted history and indicators, 215 C1 chart, C3 confirmed pivots and billing. Independent of C2.2 cloud saves.

## References
[Approved design](design-proposal.md), [plan](tasks.md), [F199 revision](../../199-technical-analysis/design-proposal-rev1.md), OQ-611/612.

## Standards Source Of Truth
AGENTS.md, CLAUDE.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/test-baseline.md.

## User Story
As a signed-in chart user I can select a divergence and inspect both price and oscillator anchors, when the evidence became available and when the setup ceased to be active.

## Business Context
Charge once per instrument per Tehran day across chart analysis features. Explain uncertainty and distinguish an empty scan from missing data.

## Scope
Adjusted daily, weekly and monthly charts on desktop, mobile, PWA and messenger chart routes. Four oscillator series and four divergence classes as in the approved design.

## Out Of Scope
Screener, chat, alerts, patterns, order entry, changes to C2.2 quotas or C3 empty-result pricing.

## Functional Requirements
Use the approved inequalities, thresholds, lifecycle and evidence rules. Default off. Obtain explicit user activation with a Persian cost explanation before a billable scan. Request all eligible series once per scan. Apply filters locally. Keep provisional evidence separate from confirmed events.

## Data / Schema
Propose on-demand computation from versioned adjusted history without an EF migration. Key results by instrument, basis, timeframe, last closed bar, source revision and algorithm version. Keep returned evidence immutable for the session and archive revision-labelled validation fixtures offline. On corrections show stale status and require refresh. Do not mix revisions.

## API (if any)
Proposed POST /api/v1/charts/divergences with symbol, timeframe, basis and chart version. Resolve identity server-side. Return status, algorithm and source versions, as-of trading date, availability by detector and events with stable IDs, class, indicator parameters, two dated price/oscillator pairs, confirmation, invalidation threshold and terminal date/reason. Use existing access and insufficient-credit handling. A read-only capability check never invokes the scan.

## AI Query Path (if any)
None.

## UI (if any)
«تحلیل ساپیو» → «واگرایی‌ها». Show defaults, badge, focus, detail and temporary pane behavior from the design. Distinguish locked, processing, stale, unavailable, insufficient history, failed and successful empty states.

## Non-Functional Requirements
Deterministic prefix replay. Bound work to supported history, honor cancellation, measure latency and allocations. No chart engine imports outside the adapter. No user identity in shared result caches.

## Acceptance Criteria
- AC01 Passive chart opens, denied access, disabled switches and raw basis never charge or return protected evidence.
- AC02 Daily, weekly and monthly results align with actual chart trading dates. Exclude open periods and reject stale revisions.
- AC03 Test all four inequalities for every oscillator, equality, 4/5/60/61 intervals, RSI 40/60 boundaries, hidden trend context and missing volume. Suppress only affected detectors.
- AC04 No confirmed result before the second pivot confirmation. A breach before confirmation rejects it. A later strict close beyond the threshold invalidates it. Equality survives. Expire after 20 subsequent closed bars with breach precedence.
- AC05 Preview is opt-in, excluded from active counts and evaluation. Historical results retain dated terminal states.
- AC06 One explicit successful scan including a valid empty scan shares the daily C3 charge. Concurrent devices, retries, filter changes and timeframe changes never double debit. C3 empty behavior remains unchanged.
- AC07 No charge for errors, incomplete history without an evaluable detector, stale data or unavailable analysis. Insufficient balance never exposes results.
- AC08 Badge equals distinct filtered active IDs. Both panes focus identical dates. Detail shows Jalali dates, values, evidence, status and invalidation without a trading recommendation.
- AC09 Leaving focus restores pane configuration and viewport. No mutation of drawings, layouts, C3 overlays or indicator preferences. Clear transient data on owner or symbol change.
- AC10 Validate both themes, phone sheet, gestures and desktop keyboard on supported routes. Never silently displace a pane.
- AC11 Each public detector requires chronological evaluation and Kamran’s precision review on an independent labelled sample. Disable individually and globally.

## Assumptions
Gate A approved 2026-12-18. Gate B approved 2026-12-18. Analyst-labelled data availability is unverified.
