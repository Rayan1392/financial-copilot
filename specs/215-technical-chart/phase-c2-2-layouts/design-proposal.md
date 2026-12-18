# Feature 215 C2.2 — Private saved charts

Gate A approved by Kamran on 2026-12-18 after quota revision 9c13bc38. Gate B approved by Kamran on 2026-12-18 | 2026-12-18 | Owner: Kamran | Base: ebfb4062

## User outcome

On a paid plan, draw on a symbol on desktop, close the chart after the saved acknowledgement, then open the same symbol in a linked mobile session and recover the same analysis. Keep several alternative analyses without overwriting the original. Apply an indicator template to another instrument without transferring price anchors.

[Parent design](../design-proposal.md#5-saved-charts), [C2.1](../phase-c2-1-drawings/user-story.md), OQ-611 and OQ-616 govern access and limits. Today DrawingSession is page-scoped, indicator-memory.ts remembers device settings and ChartBar in types.ts has no adjustment factor. Existing sessions lost on reload cannot be recovered retroactively.

## Decisions for the owner

- For paid plans only, keep one last-chart workspace per user and InsCode. Give it independent slots for daily, weekly and monthly times adjusted/raw, each subject to the document limits below. Remember the last active slot. Only material edits create a slot. No expiry or automatic eviction. Monitor growth and rate-limit writes. A single slot would discard drawings when changing timeframe.
- Owner decision 2026-12-18, superseding the storage limits in OQ-611. Free allows one reusable indicator-only template. No named chart saves or autosave. Keep drawings session-only and show the session warning. Plus 10, Pro 20, Max 50 named charts and templates combined across symbols. Paid autosave is free and excluded from these caps. No credits for layout operations.
- Enforce limits on the server including duplicate, update and retried writes. Reject drawings in templates. Free users can replace their single template. Hide chart save controls and suppress background chart writes on Free.
- Proposed downgrade behavior: preserve existing records. On Free, saved charts are read-only apart from deletion. Allow selection of one editable template. On paid plans above quota allow updates and deletion but no additions. Recheck permissions before flushing queued changes.
- Named charts are explicit snapshots. Opening one loads a working copy after protecting unsaved work. Autosave affects only the working slot. Updating a named chart requires explicit confirmation. No background overwrite of named analyses.

## Interaction

Provide a compact layouts menu on desktop and a bottom sheet on mobile. Show current symbol, timeframe, basis, name, last saved time and sync status. Offer save as, update, open, duplicate, rename and confirmed delete. Templates replace only indicators after preview. Show quota used and remaining. Make deletion of a saved snapshot distinct from clearing current drawings.

Use the same chart route from symbol, watchlist and chat where available. Explicit route parameters win over last-active preferences. Resolve by stable instrument identity. Restore a slot only after matching account, instrument and bars. A missing slot starts with device indicator defaults and empty drawings. A failed read must never trigger an empty save. Clear in-memory data on logout/account change. No cross-account fallback on a shared device.

Debounce committed edits by 1 second. Commit a drag once at pointer release. Serialize writes per slot and coalesce later edits. Flush on internal navigation and attempt on page hide. Display saving, saved, pending offline, conflict and error states. Warn before leaving with unconfirmed changes when possible. Keep unsynced edits in memory with retry. Forced WebView closure before acknowledgement can lose edits. No offline disk cache in this phase.

Revalidate on focus and reopening across devices signed into the same Sapio account. No real-time collaboration. On stale revision, preserve both copies and offer reload with confirmation, save as a named copy within quota, or explicitly replace after reviewing the latest revision. No silent last-write-wins. A deleted record cannot be recreated by delayed updates.

## Data boundary

Use a user-owned ChartLayout aggregate in ConversationDbContext with a dedicated migration, independent of market ingestion. Store owner, ID, kind, InsCode and display symbol where applicable, timeframe, basis, name, schema version, revision, timestamps and a versioned jsonb document. Enforce unique autosave slots in PostgreSQL. Serialize quota checks and creation per owner. Use idempotent creation retries and conditional writes/deletes. Expose list metadata, single read, slot lookup and mutations under /api/v1/charts/layouts. Return a conflict for stale revisions.

Reuse ChartsController chart access and authenticated actor resolution. Require a resolved end-user identity, never an owner supplied by the client. Scope every query and mutation to that owner, including copies. Foreign IDs return 404. Resolve current plan server-side through existing entitlement rules. Do not log documents. Prevent shared caching and follow account deletion policy.

ChartLayoutDocument v1 includes indicator parameters and styles, committed C2.1 objects with stable IDs, dates, prices, lock/style and visibility settings. Templates contain indicators only. Exclude pixels, library state, undo history, drafts, selections, live quotes and paid C3 results. Remember layer preferences without calling paid activation. Validate allowed tools, geometry, bounded strings, indicator catalog and finite values server-side. Enforce 200 drawings, 15 indicators and 64 KiB UTF-8 per document, whichever binds first. Reject oversize or unknown versions without truncating or overwriting saved work.

## Historical changes

Resolve adjustment metadata from authoritative bar data per anchor on save. Define the factor as adjusted/raw. On changed history, map an adjusted anchor to saved price times new factor divided by saved factor only with compatible evidence. Use the same trading calendar and bucket boundaries as the chart. For mixed-factor periods, ambiguous corrections, zero/missing factors or vanished dates, preserve the original and flag for review instead of guessing. Raw anchors keep their price. Never snap to a nearby date. Distinguish unloaded history from a missing bar. Preserve original versions across repeated loads to avoid compounding. Prevent stale undo or automatic clearing by the C2.1 correction path.

## Rollout and evidence required before release

TechnicalChart__LayoutsEnabled defaults off and intersects chart access. Apply the migration first, verify with administrators, then expand. Switching off falls back to C2.1 and retains stored records. Excludes new drawing tools, sharing, alerts and C4.

Demonstrate cross-device restore after reload, six-slot isolation, separate owners, stale responses after navigation, concurrent edits/deletes, quota races and downgrade, invalid documents, old schemas, late adjustments, no paid requests and disabled-mode fallback. Verify React and PostgreSQL paths, release regression against baseline, then real PWA, Telegram and Bale including interrupted writes. Gate B must settle factor availability and plan mapping before implementation.
