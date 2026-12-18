# User Story: Advanced manual chart tools

## Feature Folder

`215-technical-chart/phase-c2-3-advanced-drawings`. Gate A approved by Kamran on 2026-12-18 for proposal 7459340b. Gate B approved by Kamran on 2026-12-18.

## Layers / Area

Layers: frontend, backend, ops
Area: FinancialData, Conversations

## Priority

P1

## Complexity

L

## Depends On

215 C1 chart and C2.1 manual drawings. Cloud round trips depend on C2.2. Session use must work with cloud storage off.

## References

[Approved proposal](design-proposal.md), [C2.1](../phase-c2-1-drawings/user-story.md), [C2.2](../phase-c2-2-layouts/user-story.md), [chart runbook](../../../docs/technical-analysis.md), [OQ-611 and OQ-616](../../open-questions.md).

## Standards Source Of Truth

AGENTS.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/test-baseline.md.

## User Story

As a signed-in chart user I can mark price zones, annotate a chart, measure moves and compare hypothetical long and short setups. I can resume an eligible saved analysis without losing earlier drawings.

## Business Context

Manual chart use is free. Existing C2.2 plans govern persistence only. These tools do not represent trades, predictions or personalized signals.

## Scope

Seven drawing types plus an independent magnet preference. Desktop, phone, PWA and messenger chart routes. Support adjusted and raw daily, weekly and monthly series.

## Out Of Scope

Execution, fees, leverage, sizing, three-point projection, brush, Elliott waves, pattern detection, alerts, new providers, credit changes and automatic C3 activation.

## Functional Requirements

Use the approved tool contracts. Keep canonical trading dates and prices. Derive measurements from full-precision values on every edit and after restoration. Reject invalid commits without changing the prior object, history or saved revision. A single completed edit creates one undo step. Keep drafts out of autosave.

## Data / Schema

Use the existing ChartLayouts jsonb and owner/tenant scope. Keep v1 for templates and existing v1-only documents. Version 2 extends the drawing union with rectangle, note, priceRange, dateRange, longPosition, shortPosition and fibExtension. Only notes carry text and only rectangles carry fill opacity. Preserve v2 once upgraded. No new table expected. Only persisted handles carry adjustment evidence. Date-only measurements require date membership, not repricing. Never store generated labels, pixel coordinates or magnet state in a document.

## API (if any)

Reuse POST /api/v1/charts/layouts. Negotiate supported document version independently of the advanced creation switch and layouts availability. An absent client capability means v1. Reject incompatible read/replace/autosave before document loss, including a legacy writer that knows the current revision. Preserve normal conditional writes, retries, quotas and account isolation. Reject unsupported future versions and keep their original content untouched.

## AI Query Path (if any)

None. Manual actions never call the paid structure endpoint or billing settlement.

## UI (if any)

Group tools on the desktop rail and mobile tray. Keep pointer and magnet accessible. Use Persian point hints and a plain-text editor with explicit save and cancel. Risk bands are red, reward bands green, both with textual labels. Do not rely on color alone. Show short as hypothetical. Keep RTL text legible around LTR numeric ratios.

## Non-Functional Requirements

Preserve C2.1 gestures, keyboard accessibility, theme contrast, lazy chart loading and 50-step history. Respect the 200-object, 15-indicator and 65536-byte UTF-8 limits together. Never log private notes.

## Acceptance Criteria

- AC01 Rectangle normalizes either drag direction. Equal dates or equal prices do not commit. Fill opacity, outline and handles survive editing and restore.
- AC02 A single anchor accepts 1–200 trimmed Unicode code points and at most four lines. Preserve Persian half-spaces. Render markup literally. Empty, five-line or 201-character notes fail on both client and server. Editing keys never delete an underlying drawing.
- AC03 Price Range allows two points on one candle. 100 to 115 shows +15 and +15%, reversal shows −15 and −13.04%. Reject a nonpositive starting price.
- AC04 Two adjacent daily trading bars three calendar days apart show one trading interval and three days in either direction. Count weekly/monthly bars in their own timeframe. Missing history shows pending rather than an invented count.
- AC05 Long E=100, S=95, T=115 shows risk 5%, reward 15%, reward/risk 3:1. Short E=100, S=105, T=85 gives the same ratio. Require positive prices, strict directional ordering and at least one handle later than entry. A position counts once. Invalid drags revert.
- AC06 Extension A=100, B=200 yields 200, 227.2, 261.8, 300 and 361.8. Reversing endpoints yields 100, 72.8 and 38.2 with nonpositive levels hidden. Existing retracement remains unchanged.
- AC07 Magnet defaults off. Snap within 8 CSS pixels by mouse or 14 by touch, inclusive. Tie order is close, open, high, low. Test just outside each threshold and two device scales. Never resnap restored objects, whole-object moves or date-only measurements. Blocked storage retains a session preference.
- AC08 Desktop completion, explicit mobile finish, cancellation, undo/redo, lock, visibility and deletion work across tools. Pan and pinch recover after cancel. Candles, indicators, C3 layers and limit markers remain unchanged.
- AC09 Old v1 fixtures round-trip. New mixed v2 documents reopen on another linked client. A v1-only client cannot clobber v2 even at the current revision. Unknown versions and oversize documents preserve the prior server copy.
- AC10 Validate channel collinearity only for parallel channels. A valid three-handle position survives restore. If adjustment changes invalidate ordering or a date disappears, retain the original for review without autosaving a replacement.
- AC11 Free permits session use and one indicator template only. Paid quotas remain 10/20/50 and working slots stay outside quota. No extra credits, no drawings in templates.
- AC12 With advanced creation disabled, compatible readers retain saved work. With layouts disabled, session tools still work when enabled. Switching owners or contexts cannot transfer notes or drafts.

## Assumptions

Gate A approved the scope, not deployment. No production switch change or tag is part of this plan.
