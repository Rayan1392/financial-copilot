# User Story: Feature 215 C3 — Market structure on the Sapio chart

## Feature Folder

215-technical-chart/phase-c3-structure

## Layers / Area

Domain, Application, Infrastructure, Worker, API, frontend, messaging and billing.

## Priority

Proposed P1. Deliver marker visibility first.

## Complexity

Large, two increments with independent validation.

## Depends On

C1 chart, F199 technical inputs and snapshot pipeline, existing credit reservations. C2 is needed only for later editable copies.

## References

[Approved design](design-proposal.md), [F215 §9](../design-proposal.md), [F199 §§7–8](../../199-technical-analysis/design-proposal.md).

## Standards Source Of Truth

Repository AGENTS.md, CLAUDE.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/POLICY-V1-FREEZE.md.

## User Story

As a chart user I can hide the price-limit triangles, then independently request Sapio's analysis and inspect which dated touches support each level or line.

## Business Context

Frequent price-limit closes can obscure candles. Users also need consistent geometry and event dates across chart and screener results.

## Scope

Increment 1 covers free marker visibility and admin validation of adjusted daily structure. Increment 2 covers shared screener conditions, chart answers, free base chart images and staged public access.

## Out Of Scope

Editable copies, saved layouts, divergence, patterns, intraday analysis and structure on raw, weekly or monthly data.

## Functional Requirements

1. Keep the free marker preference independent of analysis access, symbol, timeframe and indicator settings.
2. Derive confirmed highs and lows, HH/HL/LH/LL, trend state, zones, lines, parallel channels and dated break, retest and role-change events from closed bars. Show uncertainty when trend evidence disagrees.
3. Use trading-session offsets for line slope and market dates for anchors. Count separate confirmed pivots as touches. Evaluate a break at the first close beyond the relevant outer boundary and a retest on a later bar only. Exclude live quotes from confirmation.
4. Return the nearest support and resistance, distance to the nearest edge (zero inside), touch evidence and confirmation dates. Hide unsupported geometry with a short explanation when basis or timeframe changes.

## Data / Schema

Version TechnicalStructureObjects by instrument, timeframe, basis, input revision, as-of session, algorithm version and deterministic object key. Store geometry and evidence in jsonb with indexed type, state and date columns. Append dated events and publish an entire revision atomically. Keep previous revisions for replay.

## API (if any)

Proposed GET /api/v1/charts/structure/status returns availability and cost. POST /api/v1/charts/structure explicitly requests analysis by instrument and chart revision. Validate audience and revision server-side. Report disabled, unavailable, processing, empty, stale and insufficient-credit outcomes separately. Return immutable result version, as-of date, geometry and events on success.

## AI Query Path (if any)

Use V2 semantic routing and existing symbol resolution for chart requests and market structure screens. Read the published result used by the chart. The basic chart image excludes paid layers. Follow F215 §9 for credits.

## UI (if any)

Place «نمایش نشانگر حد نوسان» in chart display settings on desktop and the mobile sheet. In «تحلیل ساپیو» show the price before activation, separate zone, line and channel switches, touch details and the as-of date. Keep the base chart interactive during loading and errors.

## Non-Functional Requirements

Replays use only inputs available at the cutoff. Bound worker concurrency and isolate instrument failures. Use the existing billing ledger with a unique user/instrument/Tehran-day entitlement across retries, simultaneous devices and channels.

## Acceptance Criteria

- AC-01. Both triangle colors start visible. Toggling hides and restores them immediately across zoom, older pages and live refresh. Stop markers, live line, candles and indicators retain their values and visibility.
- AC-02. The preference persists across reload and symbol changes on the same device. Blocked storage permits in-session toggling. The control works with structure disabled and consumes zero credits.
- AC-03. Every replay prefix matches an independent run on that prefix with the same input revision. No pivot, line or event appears before confirmation. Two anchors alone never produce a default visible line.
- AC-04. Fixtures cover upward, downward and sideways channels, missing data, tied highs, halts, insufficient history, a wick-only breach, confirmed break and later retest. Check parallelism and evidence on both boundaries.
- AC-05. Duplicate and concurrent runs publish once. A failed rerun preserves the last complete revision. A late adjustment creates a new revision. The client rejects mismatched geometry.
- AC-06. Independently hide each layer. Verify anchor positions through pan, zoom and pagination on desktop, PWA, Telegram and Bale. Confirm raw and higher timeframes hide analysis.
- AC-07. With the chart open to All and structure restricted to admins, ordinary users can still change markers. Direct analysis requests enforce the restriction. Test admin access on web and messenger access under an eligible test audience.
- AC-08. A successful paid request costs one credit per user, instrument and Tehran day. Reopening, concurrent requests, retries, failed or empty results, visibility toggles and basic chart images incur no additional charge. Verify day rollover and existing unlimited-plan handling.
- AC-09. On a frozen holdout, meet the per-family quality limits proposed in tasks.md and report false positives and missed structures separately.
- AC-10. For the same instrument and revision, the chart and screener agree on levels, distances and event dates. V2 handles paraphrases and the two messenger images render the requested base chart.

## Assumptions

Gate B reviews the proposed thresholds, validation sample and API contract. Public access follows measured acceptance of increment 1.
