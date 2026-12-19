# Feature 215 — Choose closing or last traded price

Gate A approved by Kamran on 2026-12-19.
Status: Gate B: Approved by Kamran on 2026-12-19

## Feature Folder
215-technical-chart/phase-price-source
## Layers / Area
Technical engine, chart API, web and mini apps.
## Priority
P1
## Complexity
High
## Depends On
F199 history, F215 chart, layouts, C3 and C4.1/4.2.
## References
[Design](design-proposal.md), [plan](tasks.md).
## Standards Source Of Truth
AGENTS.md, CLAUDE.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/test-baseline.md.
## User Story
As a chart user I can select the historical price used for candle closes and analysis while retaining my drawings and visible range.
## Business Context
The official close and final trade can differ. The user must know which series is displayed.
## Scope
Daily, weekly and Shamsi monthly history, raw and adjusted, all eligible plans.
## Out Of Scope
Live bars, polling, provider changes, backfill, new analysis entitlements, scanner and chat changes.
## Functional Requirements
Select source before aggregation. Keep actual OHLC inputs other than close, volume, dates and adjustment factors intact. Preserve existing defect handling. Never present a fallback as an observed trade.
## Data / Schema
Use stored Last and RawLast. No migration. Measure coverage separately for missing and invalid observations.
## API (if any)
Keep basis independent. Optional priceSource=Close|Last defaults to Close. Carry source and fallback flags through all chart results. Reject unsupported values with 400.
## AI Query Path (if any)
None.
## UI (if any)
Place «پایانی» and «آخرین معامله» alongside adjustment. Persist per account on device independently of paid templates. Clearly label the separate current quote.
## Non-Functional Requirements
Preserve access controls, shared billing identity, history paging and response ordering. No per-bar I/O.
## Acceptance Criteria
- AC01 Default and old clients reproduce Close. All twelve source, timeframe and adjustment combinations render correctly.
- AC02 Missing or invalid Last falls back to corresponding Close with visible warning and date details. Entirely unavailable series explicitly reported.
- AC03 Weekly and monthly close uses the final session. Earlier gaps remain distinguishable from a fallback on the final session.
- AC04 Source changes invalidate stale results, including cached pages, indicators and analysis overlays.
- AC05 C3 and C4 use the selected source within existing adjustment, timeframe and access limits. Unreliable fallback-dependent results are withheld with an explanation.
- AC06 Switching alone costs zero and never initiates a paid request. Explicit analysis retains the shared daily cap.
- AC07 Preserve drawings, zoom, date range and preferences after reload, without cross-account leakage.
- AC08 No live bar, fabricated last trade, new background polling or changes to non-chart calculations.
## Assumptions
Production coverage is unverified. Report unavailable evidence explicitly.
