# User Story: Feature 215 C2.1 — Manual drawings

## Feature Folder

`215-technical-chart/phase-c2-1-drawings`

## Layers / Area

Layers: frontend
Area: FinancialData (Technical), shared web, mobile PWA and messenger WebViews

## Priority

P1

## Complexity

L

## Depends On

215 phase C1 chart and adapter. C3 availability is optional.

## References

- `specs/215-technical-chart/phase-c2-1-drawings/design-proposal.md` (Gate A approved)
- `specs/215-technical-chart/design-proposal.md`, `specs/open-questions.md` (OQ-611)
- `docs/technical-analysis.md`, `src/frontend/src/lib/chart/adapter.ts`, `src/frontend/src/components/chart/chart-canvas.tsx`

## Standards Source Of Truth

Follow `.claude/rules/*` and `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`.

## User Story

As a signed-in chart user I want to mark levels and measure retracements on candles so I can compare my own analysis with the price history, including when Sapio analysis is disabled.

## Business Context

Manual analysis uses bars the user can already view. It must remain free and independent of paid activation.

## Scope

Six tools, editing, local undo/redo and independent visibility for the active chart session.

## Out Of Scope

C2.2 persistence, templates and sync, additional tools, automated pattern detection, editing generated C3 geometry and changes to billing.

## Functional Requirements

- FR1. One click/tap sets a horizontal price or vertical date. Two set a finite trend line, forward ray or retracement. A third sets the parallel channel width. Reject coincident endpoints and zero-width channels. Fibonacci requires a nonzero price range.
- FR2. Complete once and return to the pointer. Reject invalid placement with a Persian hint. Cancel a draft without creating history. Navigation remains available in pointer mode.
- FR3. Move a drawing or its anchors, set color, width and dash, lock, unlock, delete, undo and redo. Lock prevents accidental edits and deletion. One completed gesture is one undo step.
- FR4. Retain committed drawings by instrument code, timeframe and basis while the page stays mounted. Cancel drafts on context changes. Do not copy drawings between contexts.
- FR5. Keep drawings on routine updates. Hide unavailable anchors until the relevant bars load. On confirmed historical adjustment invalidate affected drawings and undo records with a visible notice.

## Data / Schema

Versioned in-memory objects with stable ID, tool kind, ordered trading-date/price anchors, style and lock. Limit 200 per document. No persisted library objects, pixel anchors, storage keys or migrations.

## API (if any)

Reuse existing chart reads. No new endpoints, paid activation calls or wallet writes.

## AI Query Path (if any)

None. No changes to conversation routing.

## UI (if any)

A compact left rail with Persian labels and keyboard focus on desktop, an expandable bottom tray with explicit cancel and finish on touch devices. Keep the existing right panel available. Display «ترسیم‌ها فقط تا وقتی این صفحه باز است باقی می‌مانند» before the first drawing. Hide manual drawings independently.

## Non-Functional Requirements

Preserve lazy loading, C1 marker preferences and C3 visibility. Prevent duplicate listeners, stale adapter callbacks and undo history crossing contexts. Support both themes and narrow touch screens.

## Acceptance Criteria

- AC01. All six tools complete at the required point count on the price pane. Invalid anchors cannot commit. A ray extends only forward and a channel remains parallel.
- AC02. Fibonacci uses 0, 23.6, 38.2, 50, 61.8, 78.6 and 100 percent with Persian price labels. Reversing endpoints reverses levels. For endpoints 100 and 200 the midpoint is 150 in either direction.
- AC03. Move, restyle, lock, unlock and delete work. Undo restores one complete edit and a new edit clears redo. Escape cancels. Delete ignores text inputs and locked drawings.
- AC04. Pan, zoom, resize, a theme switch, backfill and a 60-second refresh preserve anchor dates and prices. A missing bar never snaps to a neighboring date.
- AC05. Changing symbol, D/W/M or adjusted/raw hides unrelated documents. Returning within the mounted session restores only the matching document. Historical corrections cannot resurrect stale geometry through undo.
- AC06. The 201st object is refused with a Persian message. Deletion frees capacity. A reload starts empty after the session warning has been shown.
- AC07. Hiding or editing manual objects preserves C3, limit markers, indicators and viewport. With C3 disabled or enabled there is no structure activation or credit debit from drawing.
- AC08. Desktop and mobile support completion and cancellation without trapping navigation. Verify in PWA, Telegram and Bale separately, including pinch zoom after drawing.

## Assumptions

A route remount ends the session. A revision string alone does not prove a corporate adjustment. Verify available evidence before enabling invalidation. If reliable detection needs a new data contract, report that gap for review.
