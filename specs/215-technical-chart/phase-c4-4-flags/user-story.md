# F215 C4.4 — Flags and pennants
## Feature Folder
215-technical-chart/phase-c4-4-flags
## User Story
As a chart user I can inspect a continuation structure, its pole and its history with evidence available at each close.
## Acceptance Criteria
- AC01 All four directional cases meet the [approved rules](design-proposal.md). Confirmed swings only, closed adjusted bars, no mixed prices or backdating.
- AC02 Preserve frozen geometry and dated lifecycle, volume unknowns and nonpositive target suppression.
- AC03 Matching triangle contacts have a single visible pennant with access to triangle history. Disabled classes remain independent.
- AC04 Enforce chart and structure audiences, shared billing and stale data checks before returning results.
- AC05 Persian desktop and mobile filters, pole and bounds, details and viewport restoration preserve existing chart state.
- AC06 Default off until regression tests, authenticated device checks, independent evaluation and owner review.
## Out of scope
Live bars, orders, alerts, scanner, chat and database migrations.
