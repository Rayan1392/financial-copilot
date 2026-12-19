# Feature 215 — Historical price source

Gate A approved by Kamran on 2026-12-19.
Status: Gate B: Approved by Kamran on 2026-12-19

## Feature Folder
215-technical-chart/phase-price-source

## Before Starting
- [x] Obtain Gate B, refresh develop and record baseline tests and unrelated failures.
- [ ] T01 (AC02,08) Trace EfCoreAdjustedBars and TechnicalBarBuilder. Read-only profile authorized data by instrument type, provider and date for missing, nonpositive, distinct and adjusted Last. Check joined symbols and indices. If unavailable document gap. Escalate ingestion or schema needs separately.

## Implementation Tasks
- [x] T02 (AC01–03) Thread PriceBasis through ChartBarsQuery.Series raw and adjusted paths. Keep Close defaults. Verify TechnicalSeries.Group preserves Basis. The original Close constant in FromArrays is a test helper. Mark MissingLast, distinguish final-session fallback from constituent gaps. Test aggregation boundaries and absent OHLC.
- [x] T03 (AC01,04) Extend ChartsController, bars and analysis DTOs, response metadata, version and ETag. Include source and Last corrections in derived cache keys. Keep source-neutral history reusable. Verify 304 and paging.
- [x] T04 (AC04,05,08) Keep EfCoreChartStructureReader for persisted Close only. Compute Last in memory. Propagate through DivergenceRequest, StructureEngine, DivergenceEngine and DoublePatternEngine. Replace Close-only guards only for supported chart paths. Preserve confirmation rules and adjusted-only restrictions. Withhold affected analyses on gaps in required inputs before billing. Keep non-chart callers unchanged.
- [x] T05 (AC06) Preserve ChartStructureBilling.OperationId per tenant, actor, instrument and Tehran day. Clear obsolete paid overlays on switch. Require explicit reopen, no automatic charge. Verify sharing across sources, retries and concurrent requests.
- [x] T06 (AC04,07) Extend client types, useChartPage and useChartSeries. Key pages by source, cancel or discard delayed responses, recompute indicators, restore viewport by date and preserve drawing sessions and stored layouts.
- [x] T07 (AC02,07,08) Add accessible Persian selector and chart-level and tooltip fallback notices. Store validated preference per account locally with safe Close default. Keep the existing quote separate. Verify mobile widths and theme contrast.

## Tests
- [x] T08 Run engine and ChartBars215 unit fixtures with distinct closes and last trades, mixed gaps and period boundaries. Run PostgreSQL ChartStructureAccess215 and API compatibility, isolation and billing tests. Compare Close against baseline.
- [ ] T09 Run frontend tests, typecheck and builds. Browser and mini-app smoke tests last, including rapid switches, history loading, drawings, account changes and all twelve combinations. Report fixture and authenticated evidence separately.

## Definition Of Done
- [x] Map AC01–08 to results, list remaining gaps, update Persian Unreleased notes and implementation report. No release or tag without separate authorization.

## Verification
See [implementation report](implementation-report.md). T01 data profiling and T09 authenticated messenger checks are open.
