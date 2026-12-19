# F215 C4.5 — Implementation plan

Gate A approved by Kamran on 2026-12-19. Gate B approved by Kamran on 2026-12-19. [Acceptance criteria](user-story.md) and [design](design-proposal.md).

## Feature Folder
215-technical-chart/phase-c4-5-rectangles

## Implementation Tasks
- [ ] T01 AC01,09 Record branch baseline, existing build diagnostics, fixtures and C3/C4 regression results.
- [x] T02 AC01 Reuse DivergenceRequest.ClosedSeries and ChartBarsQuery.Version. Validate adjusted source, completed periods, gap boundaries and ATR warmup.
- [x] T03 AC02 Implement a bounded RectangleEngine over StructureEngine.ConfirmedSwings. Fit median levels and verify alternation, width, flatness, containment and midpoint crossings.
- [x] T04 AC03 Freeze accepted boxes at availability. Rank ties deterministically, track later contacts separately, suppress duplicates and require fresh post-terminal anchors.
- [x] T05 AC04–05 Implement position, proximity, tentative exits, strict breakouts, failed breaks, retests, volume ratio, target, interruption and expiry using closed bars only.
- [x] T06 AC06 Add TECHNICAL_CHART_RECTANGLE_ENABLED=false and gated GET /api/v1/charts/rectangles/status and POST /api/v1/charts/rectangles. Return typed range evidence, source, timeframe and revision.
- [ ] T07 AC06 Reuse ChartStructureBilling and the existing Tehran-day operation key. Test concurrent scans across detectors, retries, successful empty scans and rejected requests against PostgreSQL.
- [x] T08 AC07 Add typed server calls and shared RTL results panel with cost disclosure, local filters, history links and stale response guards.
- [x] T09 AC08 Extend chart focus and KLineChart adapter with a transient range overlay. Handle paged history, label collisions, dark/light themes, viewport restoration and drawing isolation.

## Tests
- [ ] T10 AC01–05 Test exact thresholds, both directions, wick-only moves, midpoint failure, delayed confirmation, prefixes, lifecycle precedence, gaps, negative targets and dense histories.
- [ ] T11 AC06–08 Run access matrix, API and frontend tests, .NET build, TypeScript, production build and regressions for C3, divergences, double patterns, triangles, flags and manual rectangles.
- [ ] T12 AC07–08 Exercise desktop, phone and authenticated Telegram and Bale mini apps last. Verify both themes, changing context mid-request, historical focus and exit.
- [ ] T13 AC09 Compare four vs five contacts on development samples only. Freeze thresholds before independent holdout. Report precision, recall and lag with hard negatives and separate subsequent-outcome study. Any material rule change requires owner review.

## Definition of Done
- [x] T14 AC01–09 Map evidence and gaps to criteria, document rollback and Persian Unreleased entry. Keep disabled until owner review. No merge, tag or deployment under this plan.

Implementation and partial checks are documented in [implementation-report.md](implementation-report.md). Open tasks remain release gates.
