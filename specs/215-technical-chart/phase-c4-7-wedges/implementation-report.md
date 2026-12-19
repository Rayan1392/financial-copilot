# F215 C4.7 — Local implementation evidence

Base develop 7cd52a9b1739a92a58d65c7cb34f8ea1d64654f9. Both gates approved together by Kamran on 2026-12-19.

## Evidence
- AC01–02. WedgeEngine shares the C3 swing extraction, candidate fitting and lifecycle code with triangles. Both sides must move strictly beyond the flat tolerance in the same direction. At least 25% contraction excludes parallel and flag geometry for the same anchors. Contraction displayed is measured at the last contact. The offset advances until breakout while the coefficients and margin stay fixed. No calendar date is assigned to the projected intersection.
- Four mirrored synthetic slope and breakout combinations and two additional test methods passed in an isolated Roslyn harness. Coverage includes 25% equality, insufficient contraction, flat and parallel sides, triangles, early crossing, availability, prefix replay, strict breakout thresholds, invalidation, retest, expiry, target, missing volume and disabled class. Existing triangle, flag, rectangle and shoulder cases passed in that harness.
- AC03. GET /api/v1/charts/wedges/status and POST /api/v1/charts/wedges reuse audience checks, revision validation, selected prices and shared chart billing. The isolated controller suite passed 18 audience combinations and the shared billing identity test. No concurrent PostgreSQL debit verification.
- AC04. Shared panel and native overlay with independent slope and breakout direction filters. Independent Node assertions passed moving-edge trigger calculations, hiding triggers after breakout, clipping at apex and missing-origin handling. Prettier parsed touched frontend components. No visual verification.
- AC05. Keep TECHNICAL_CHART_RISING_WEDGE_ENABLED and TECHNICAL_CHART_FALLING_WEDGE_ENABLED false until review. Roll back by disabling affected switches and recreating the API. No migration.

## Outstanding
T13 full .NET build, TypeScript, Vitest, integrated series and concurrent PostgreSQL billing checks are unverified. Earlier automatic review blocked telemetry-producing commands. T14 desktop, phone, Telegram and Bale checks including contrast, paging and focus restoration are outstanding. T15 requires independent analyst-labelled samples, per-class precision, recall and lag, separate event study and owner review. Synthetic tests do not establish market accuracy.
