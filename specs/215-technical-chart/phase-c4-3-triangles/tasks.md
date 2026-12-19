# F215 C4.3 — Implementation plan
Gate A approved by Kamran on 2026-12-19.
Status: Gate B: Approved by Kamran on 2026-12-19

## Feature Folder
215-technical-chart/phase-c4-3-triangles

## Before Starting
- [ ] T01 Obtain Gate B. Refresh develop and record chart regressions, baseline diagnostics and available fixtures.

## Implementation Tasks
- [x] T02 AC05 Reuse DivergenceRequest.ClosedSeries and ChartBarsQuery.Version. Validate adjusted source, history quality and completed groups. Exclude incomplete weeks and months before gap checks.
- [ ] T03 AC02 Build a pure TriangleEngine over confirmed C3 swings. Apply design thresholds in bar coordinates. Test at least five alternating contacts, 10 and 120 bars, ATR warmup, containment, contraction, apex, flat and converging cases. Reject ambiguous fits. Bound search and benchmark long series.
- [x] T04 AC03 Freeze accepted anchors at availability. Use deterministic ranking and deduplication. Use stable IDs independent of later bars. Keep data revision separate. Verify prefix replay and early crossings.
- [x] T05 AC04 Implement closed-bar state transitions, near boundary, both breakout directions, frozen threshold, retest and terminal precedence. Define equality fixtures. Measure height at first contact. Use preceding volume only. Missing volume does not veto geometry.
- [x] T06 AC01 Add three independent default-off Compose switches and controller status. Reuse chart and structure audiences. Keep double-pattern activation independent.
- [ ] T07 AC01,05 Add separate triangle response and scan action in ChartsController and chart application. Reject mismatched revisions, unsupported inputs and insufficient data before billing. Return only enabled types.
- [ ] T08 AC06 Reuse ChartStructureBilling and Tehran-day identity. Test concurrent C3, C4.1, C4.2 and triangle scans with PostgreSQL, retries, successful empty scans and failed requests.
- [x] T09 AC07 Add typed server functions and shared Persian panel on web and mobile. Require explicit scan with visible cost. Filter locally and discard delayed responses after source, symbol or timeframe changes.
- [ ] T10 AC08 Extend focus state and KLineChart adapter with triangle-specific geometry. Handle historical paging, both themes, crowded labels and off-screen apex. Distinguish theoretical intersection from observed trading dates. Restore the viewport on exit.

## Tests
- [ ] T11 AC01–08 Run domain, API, access, billing and frontend tests, typecheck and production builds. Compare against baseline. Verify existing double patterns, divergences and drawings.
- [ ] T12 AC07–09 Exercise desktop, phone and authenticated mini apps last. Record fixture versus live results. Prepare per-class analyst holdout evaluation with hard negatives, precision, recall, lag and subsequent outcomes separately.

## Definition Of Done
- [x] T13 Map evidence and gaps to AC01–09, document flags, rollback and Persian Unreleased notes. Keep switches off until independent per-class evidence and owner review. No merge, tag or deployment under Gate B.

See [implementation evidence](implementation-report.md) for partial tasks and release blockers.
