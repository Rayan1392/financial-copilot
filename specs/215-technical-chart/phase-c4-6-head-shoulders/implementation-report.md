# F215 C4.6 — Implementation evidence

Local base 503d4281e5abb312c9e7e884a0637bed9930717c. Both gates approved together. Public activation pending.

- AC01–03. ShoulderEngine uses C3 confirmed pivots and the shared closed adjusted series. Isolated Roslyn execution passed six mirrored regular/inverse fixtures with flat, rising and falling necklines. Verified availability after right shoulder, stable ID, breakout level, measured height, target, retest and volume. Two additional test methods cover early breaks, missing trend, triple tops, disabled type, short history, missing volume, invalidation, expiry and exact trigger/invalidation equality. Existing flag, triangle and rectangle fixtures also passed.
- AC04. GET /api/v1/charts/shoulders/status and POST /api/v1/charts/shoulders reuse chart and structure access and daily billing. Isolated controller tests passed 18 audience combinations and the existing shared operation key test. No concurrent PostgreSQL debit verification.
- AC05. Shared chart panel and one focus at a time. Existing drawing offset stores the number of bars to the frozen neckline endpoint. Five independent Node assertions passed for label order, slope and clipping, missing data, availability and anchor order. Prettier parsed changed files. No claim of visual verification.
- AC06. Keep TECHNICAL_CHART_HEAD_SHOULDERS_ENABLED and TECHNICAL_CHART_INVERSE_HEAD_SHOULDERS_ENABLED false. Disable affected switches and recreate API to roll back. No migrations.

T08 remains open for full .NET build, TypeScript, Vitest, integration with real price sources, billing races, viewport restoration, theme and label checks across desktop, mobile, Telegram and Bale. Earlier automated review rejected telemetry-producing verification commands. T09 needs independent analyst-labelled samples, direction-specific precision, recall and lag, an event study and owner review. Synthetic tests do not establish detector accuracy on market data.
