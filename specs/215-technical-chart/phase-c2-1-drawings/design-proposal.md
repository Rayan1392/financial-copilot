# Feature 215 C2.1 — Manual chart drawings

Proposed — not approved. Gate A review requested. Base develop 1a2737f2, 2026-12-18.

## User outcome

A signed-in chart user can mark a trend, draw a channel and measure a retracement directly on candles, without enabling or purchasing Sapio structure analysis. Existing chart access applies. No billing, database or API change.

## Scope proposed for this increment

| Tool | Placement | KLineChart 10.1.1 candidate |
| --- | --- | --- |
| Trend line | Two endpoints, finite by default | segment |
| Ray | Origin and direction | rayLine |
| Horizontal line | One price | horizontalStraightLine |
| Vertical line | One trading date | verticalStraightLine |
| Parallel channel | Two baseline points and a third for width | parallelStraightLine |
| Fibonacci retracement | Start and end, support either direction | fibonacciLine |

Use 0, 23.6, 38.2, 50, 61.8, 78.6 and 100 percent labels with price. Check direction against known endpoints. Reject degenerate anchors. Reserve extensions, patterns, custom levels and risk tools for later work.

## Interaction

- Desktop: compact vertical rail on the left with Persian tooltips and focus labels. Keep the existing indicator and Sapio panels on the right. A pointer tool restores normal navigation. Show active tool and the next point hint. Finish one object then return to pointer mode.
- Mobile/PWA and messenger WebViews: an expandable bottom tool tray, tap to place points, drag selected handles and provide explicit finish/cancel actions. Do not steal normal chart navigation when the pointer tool is active. Cancel incomplete work on context switch.
- Select an object to move or edit its handles, change color, thickness or dash, lock or delete. Provide undo/redo for completed edits, Escape to cancel, Delete for the selection outside text fields, and a visibility control for manual drawings only.
- Editing, hiding and deleting user objects must leave the C3 layers, paid results, price-limit marker preference and indicators untouched.

## State and limits

Keep an in-memory document per instrument, timeframe and price basis during the mounted chart session. Retain across zoom, older-history loading, resizing and theme changes. Never mix adjusted and raw prices. Use stable IDs and trading date/price anchors, never canvas pixels or array indices. Hide drawings when their anchor dates are unavailable. On a historical adjustment invalidate affected geometry and notify the user. Enforce a maximum of 200 drawings per document. Explain that reloading or leaving the page loses drawings. Persistent layouts, account sync, templates and adjustment remapping belong to C2.2.

## Technical evidence and risks

Both routes use ChartCanvas and the lazy ChartAdapter. Keep KLineChart imports confined to kline-adapter.ts. Add drawing operations there, expose only application-owned types and keep C3 rendering separate. Avoid a second canvas with duplicate coordinate transforms and touch handling.

A standalone Chrome smoke check against the installed 10.1.1 UMD build used synthetic daily bars and real pointer clicks. All six candidates and priceChannelLine completed with the expected point counts. Reading getOverlays after locking confirmed lock=true even when overrideOverlay returned false. Removal left zero matching IDs. Verify mutations by observed state. This exploratory check did not test drag editing, Persian formatting, actual WebViews or the integrated chart.

For acceptance demonstrate drawing both directions, editing and undo, cancellation, reload warning, context isolation, no drift after pan/zoom and backfill, and independent visibility of user drawings and C3. Cover keyboard, desktop, narrow touch, Telegram and Bale. Verify zero wallet operations and the existing lazy-bundle guard.

## Decision requested

Approve these six tools, basic editing and session-only state for C2.1. If approved, prepare the detailed story and plan for Gate B.
