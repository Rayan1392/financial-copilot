# F215 C4.5 — Local implementation, 2026-12-19

Base develop 43dcbc887afd383e86759db77118e0b688b18cc2. Both gates approved. Rollout pending.

## Evidence by acceptance criterion
- AC01–03. RectangleEngine reads completed adjusted data via the shared structure query. Isolated Roslyn tests exercised real C3 swing extraction on synthetic series. Short history, wick-only rejection, earliest confirmation, frozen levels, unbroken expiry and last eligible breakout passed. A 2,000-bar repeated-touch fixture produced later touches without overlapping replacement anchors.
- AC04–05. All nine owner-plan boundary examples passed. Mirrored breakout, invalidation, retest, geometric target, preceding volume ratio and unavailable volume cases passed. The common event contract carries horizontal guides, the band length in the existing drawing offset field and optional range evidence.
- AC06. Independent controller harness passed the 18 audience combinations and existing shared billing identity test. Scans reuse ChartStructureBilling after a successful result. No PostgreSQL concurrency or debit verification yet.
- AC07–08. The shared web and mobile panel displays current and historical events and related histories when matching scans have been requested. Independent Node assertions passed positions of 110%, 80% and −10%, signed distances, touch counts, clipping at breakout, missing origin and ordered anchor matching. Prettier parsed changed frontend files. Real rendering, filter interaction and viewport restoration remain unverified.
- AC09. The isolated regression harness passed 11 triangle and five flag cases. No market accuracy inference is supported by synthetic fixtures.

## Outstanding verification
T01 baseline limited to branch and previous isolated harnesses. T07 PostgreSQL race tests pending. T10 still needs dedicated halt, timeframe, invalid source, negative target and exact geometric tolerance fixtures. T11 full project builds, TypeScript, Vitest and wider regressions remain unverified. Earlier automatic approval review rejected commands involving external telemetry. T12 desktop, mobile, Telegram and Bale checks pending. T13 requires labelled development and independent holdout samples, four versus five touch comparison, precision, recall, lag, event study and owner review.

## Rollback
Keep TECHNICAL_CHART_RECTANGLE_ENABLED=false until review. To disable after activation, restore false and recreate the API. Verify GET /api/v1/charts/rectangles/status reports disabled and POST /api/v1/charts/rectangles rejects scans without billing. No migration or manual drawing changes.
