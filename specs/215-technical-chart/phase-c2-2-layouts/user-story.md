# User Story: Private saved charts

## Feature Folder

`215-technical-chart/phase-c2-2-layouts` — Gate A approved by Kamran 2026-12-18. Gate B approved by Kamran on 2026-12-18.

## Layers / Area

Layers: backend, database, frontend, ops
Area: Conversations, FinancialData, Billing (read only)

## Priority

P1

## Complexity

L

## Depends On

215 C1 and C2.1, 199 adjusted bars, current account and subscription resolution.

## References

[Approved proposal](design-proposal.md), [C2.1](../phase-c2-1-drawings/user-story.md), [OQ-611 and OQ-616](../../open-questions.md), [chart operations](../../../docs/technical-analysis.md).

## Standards Source Of Truth

AGENTS.md, specs/FEATURE_DEVELOPMENT_WORKFLOW.md and specs/test-baseline.md.

## User Story

As a signed-in analyst I can reuse indicator settings and, on a paid plan, resume a saved analysis on another device linked to the same Sapio account.

## Business Context

C2.1 loses drawings on page exit. A template reuses indicators across instruments without moving price anchors or replacing drawings.

## Scope

Private templates, named snapshots, paid working slots, recovery and conflict handling across existing chart routes.

## Out Of Scope

Sharing, new drawing tools, offline disk cache, live collaboration, C3 results and alerts.

## Functional Requirements

Free allows one indicator template only. Plus, Pro and Max respectively allow 10, 20 and 50 combined templates and named charts across all symbols. Paid autosave is free and outside quota. Never debit credits. Use the effective server plan on every write.

Paid users have six independent working slots per InsCode (D/W/M by adjusted/raw). Store the last active context separately from named snapshots. Explicit route parameters take precedence. Only committed changes dirty a slot. Opening a snapshot protects pending work first. Updating a named chart needs confirmation.

## Data / Schema

ConversationDbContext owns ChartLayouts. Use owner-scoped IDs, kind, bounded name, instrument and context when applicable, timestamps, optimistic revision, idempotency key and versioned jsonb. Unique slot per owner/instrument/timeframe/basis. Track last active slot without rewriting its geometry. Templates exclude instrument data and drawings. Store canonical date/price, authoritative adjustment evidence, styles, locks and indicator settings. Exclude pixels, transient UI, history and paid results.

## API (if any)

Under /api/v1/charts/layouts expose capabilities and usage, paginated metadata, read by ID or slot, create, conditional replace, rename, duplicate and delete. Resolve owner from authenticated user only. Return 404 for foreign resources, 409 for conflicting revisions or quota, 403 for disallowed plan writes, 413 for oversize and 400 for malformed documents. Separate explicit create from update. Never recreate deleted data on retry.

## AI Query Path (if any)

None. Opening layouts cannot trigger structure activation or billing.

## UI (if any)

Persian desktop menu and mobile bottom sheet show quota, current context and sync status. Provide save as, explicit update, duplicate, rename, confirmed deletion and template preview. Explain session-only drawing on Free. Show offline pending, retry, saved and conflict states.

## Non-Functional Requirements

Private responses, no document logging, account deletion cleanup, runtime validation, lazy chart bundle and reversible rollout behind TechnicalChart__LayoutsEnabled (default off) intersected with existing chart access.

## Acceptance Criteria

- AC01 Free can save, replace and apply one indicator template. Reject a second or embedded drawings. No chart writes or autosave requests from Free UI. Refresh clears Free session drawings.
- AC02 Enforce each paid limit across kinds including concurrent creates and duplicates. At cap, edits and autosave work. Repeating an acknowledged creation does not consume quota twice.
- AC03 Expiry before queued writes blocks chart persistence. Preserve previous records. Free may view or delete old charts and choose one editable template. Above a paid cap, permit updates and deletion only until below cap.
- AC04 Save after one second of inactivity or flush on internal navigation. A drag commits once. Restore acknowledged edits on a second linked device without mixing the six slots or symbols. No empty save after failed load.
- AC05 Named originals survive working edits. Applying a template preserves drawings. Duplicate, rename and delete work independently.
- AC06 Concurrent writes preserve the server version and local draft until explicit resolution. Reject stale updates after deletion. Ignore late responses after logout or navigation. Warn on unconfirmed exit where supported.
- AC07 All operations isolate owners including linked messenger sessions. Foreign IDs disclose nothing. No credit operations or automatic C3 request.
- AC08 Reject invalid tools, parameters, nonfinite geometry, unknown schemas, more than 200 drawings, more than 15 indicators or over 65536 UTF-8 bytes without replacing saved data.
- AC09 Adjusted price 100 at factor 0.5 maps to 150 at 0.75 when validated. Repeated reads do not compound. Raw prices stay fixed. Preserve and flag ambiguous or missing anchors. Unloaded history waits for matching bars.
- AC10 Disabled mode preserves C2.1 and stored data. Verify desktop, mobile, PWA and both messengers separately.

## Assumptions

Only server acknowledgement guarantees recovery. Account linkage is a prerequisite. No retroactive recovery of expired C2.1 sessions.
