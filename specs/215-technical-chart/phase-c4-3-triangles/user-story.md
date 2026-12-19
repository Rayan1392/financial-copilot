# F215 C4.3 — Triangle patterns
Gate A approved by Kamran on 2026-12-19.

## Feature Folder
215-technical-chart/phase-c4-3-triangles
## Layers / Area
Technical domain, chart application and API, React web and mobile, deployment configuration.
## Priority
P1
## Complexity
High
## Depends On
C3 swings and billing, C4 closed series, historical price source.
## References
[Approved design](design-proposal.md), [plan](tasks.md).
## Standards Source Of Truth
AGENTS.md, CLAUDE.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/test-baseline.md.

## User Story
As a chart user I can inspect how a triangle formed, when it became detectable, and what happened after an actual breakout.
## Business Context
Separate observable geometry from forecasts and distinguish historical evidence from prospective signals.
## Scope
Ascending, descending and symmetrical triangles on completed adjusted daily, weekly and Shamsi monthly groups using Close or Last.
## Out Of Scope
Raw analysis, live candles, chat, screening, alerts, orders, detector tuning on holdout data.
## Functional Requirements
Apply the approved geometry, evidence, lifecycle and billing rules in design-proposal.md. Keep confirmed breakouts distinct from forming candidates and historical outcomes.
## Data / Schema
Use existing adjusted history. No new tables. Compute on demand. Retain the identity of the input revision and price source.
## API (if any)
Proposed GET /api/v1/charts/triangles/status and POST /api/v1/charts/triangles. Reuse the chart request shape. Return algorithm, revision, source, timeframe, as-of, anchors, boundary equations, apex, evidence and dated transitions. Preserve C4.2 wire format.
## AI Query Path (if any)
None.
## UI (if any)
Explicit scan, daily cost notice, local filters, Jalali dates and Persian prices. Focus and restore the native chart.
## Non-Functional Requirements
Bound candidate search to approved spans, support cancellation, avoid per-candidate I/O. Preserve audience isolation and reject stale results.
## Acceptance Criteria
- AC01 All switches off by default. Access checks precede computation and charges.
- AC02 Identify each class, reject ranges, wedges and unreliable history. Honor exact boundaries.
- AC03 Prefix replay yields no retrospective signals or changed confirmed anchors.
- AC04 Both directions supported. Volume unavailable remains unknown. Preserve dated retest, target, invalidation and expiry.
- AC05 Daily and closed aggregate bars, both price sources, no silent fallback.
- AC06 One shared successful daily credit including empty scans. No charge for errors, insufficient evidence, stale input, focus or filtering.
- AC07 Active, forming and historical views stay distinct. Old results disappear on context changes.
- AC08 Native overlays remain legible across themes and viewports. Restore indicators, drawings and view on exit.
- AC09 Report independent evidence for each detector before public activation.
## Assumptions
No labelled triangle dataset is assumed available. Missing evidence remains an explicit rollout blocker.
