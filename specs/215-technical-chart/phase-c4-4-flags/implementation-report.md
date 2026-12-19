# F215 C4.4 implementation and verification — 2026-12-19

Gates A and B approved. Local implementation, rollout pending.

## Behavior
- AC01–02. FlagEngine uses C3 confirmed swings, closed adjusted bars and the selected price source. The pole ends at the first contact. The pole volume window includes both endpoints. Consolidation volume excludes the pole end and breakout. Formation is first visible at confirmation. Continuation closes strictly beyond the frozen margin confirm, opposite breaks invalidate. Parallel guides end at breakout or last evaluated bar. The flag uses the shared overlay offset for clipping without rendering a theoretical apex.
- AC03. In one chart context, after both explicit scans, matching ordered symmetrical triangle contacts are folded into the pennant details. Standalone triangle scans retain their own timeline.
- AC04. GET /api/v1/charts/flags/status and POST /api/v1/charts/flags reuse audience checks, revision validation, closed series and the shared charge after a successful scan including empty results.
- AC05. Shared Persian desktop and mobile panel, direction and shape filters, pole, contacts, volume and lifecycle details. Existing focus and exit path reused.
- AC06. TECHNICAL_CHART_FLAG_ENABLED and TECHNICAL_CHART_PENNANT_ENABLED independently default to false. Keep disabled pending independent evidence and owner review. Roll back by disabling affected switches and recreating the API. No migration.

## Evidence and outstanding checks

Isolated Roslyn harness with local references, not a full solution build. Four mirrored directional fixtures and a fifth edge-case test passed through real swing extraction. Covered first availability, stable IDs, retest, target, invalidation, volume absence, depth rejection, short series, opposite break, boundary touch, disabled classes and expiry. All 11 existing triangle cases passed. Controller harness passed 18 audience combinations and the billing key identity test. Independent Node checks passed 8 assertions for overlap, coordinates and state grouping. Prettier parsed the changed panel and chart helpers.

T12 remains partial. Full build, Vitest and TypeScript remain unverified. Automated review rejected the frontend test command due to external telemetry. Test dense histories, numeric threshold equality, halt windows, Last and aggregate bars, stale requests and concurrent PostgreSQL billing before rollout. T13 remains open for desktop, phone, authenticated Telegram and Bale mini apps, theme contrast, paging and viewport restoration. No analyst-labelled holdout results or live performance claims.
