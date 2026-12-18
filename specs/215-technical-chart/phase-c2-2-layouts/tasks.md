# Tasks: Private saved charts

## Feature Folder

`215-technical-chart/phase-c2-2-layouts` — Gate B approved by Kamran on 2026-12-18. [Story and criteria](user-story.md) · [Approved design](design-proposal.md)

## Before Starting

- [x] Record Kamran's Gate A after quota revision 9c13bc38. Inspect C2.1, chart access, adjusted inputs and subscription resolution.
- [x] Obtain explicit Gate B before any implementation. Recheck branch, baseline and active migration work.

## Implementation Tasks

### 1. Contracts and access (AC01–03, AC07–08)

- [x] Define shared v1 fixtures, typed document variants, catalog bounds, size checks and compatibility errors. Reject unrecognized fields in templates.
- [x] Reuse ChartsController access and ICurrentActorContext. Resolve the linked user separately from the billing account. Use ISubscriptionPlanRepository.FindForCustomerAsync through an application port for external and native accounts. Map effective Free/Plus/Pro/Max to 1 template only/10/20/50. Deny paid writes on unknown plan. Treat lookup failures as retryable, never destructive. Recheck before each mutation.

### 2. Storage and endpoints (AC02–08)

- [ ] Add owner-scoped repository, ConversationDbContext configuration, migration, snapshot and cleanup. Index list queries, unique slots and creation keys. Serialize quota-changing writes per owner inside PostgreSQL transactions. Keep revisions conditional even for deletes.
- [x] Implement story endpoints, per-owner template selection on downgrade, server capabilities, typed errors, conditional revisions and idempotent retry handling. Protect every endpoint with the feature switch, chart audience and user identity.

### 3. Historical anchors (AC09)

- [x] Resolve per-date Factor and RawClose from adjusted daily inputs used by ChartBars before raw conversion. Verify adjusted/raw convention against price fixtures. Batch by instrument, use ToWeekly/ToMonthly boundaries and preserve bucket membership. Do not infer individual factors from the page ETag.
- [x] Reproject from original evidence only when the ratio is trustworthy. Defer absent pages, flag vanished dates, mixed factors and unrelated corrections. Never overwrite ambiguous originals or let DrawingSession correction handling silently save an empty slot. Reset incompatible undo history.

### 4. Synchronization (AC03–06, AC09)

- [x] Add chart-scoped client and hydration guard in use-chart-page. Separate local indicator defaults, templates, snapshots and working copies. Serialize per-slot saves, debounce committed edits, retry with original revision and ignore stale responses. Flush on navigation and best effort on hide. Revalidate on focus and clear caches on identity change.
- [x] Resolve conflicts by reload with confirmation, copy within quota or explicit replacement against reviewed revision. Stop queued saves on lost entitlement. Avoid hidden activation of paid layers.

### 5. User interface and rollout (AC01, AC05–07, AC10)

- [ ] Share Persian actions, quota and status across desktop and phone routes. Test entry from symbol, watchlist and chat where available. Confirm destructive actions and expose unsaved state to assistive technology.
- [ ] Wire default-off configuration, migration-first rollout, admin verification using existing access controls and disable-without-delete rollback. Update runbook, specs index and Persian Unreleased notes.

## Tests

- [x] Unit and contract fixtures for all tiers, expiry, schema bounds, ratio direction, mixed periods and raw prices.
- [ ] PostgreSQL/API tests for isolation, quota races, retries, stale deletes, downgrade selection, account cleanup, migration and disabled mode.
- [x] Vitest with fake timers for six slots, one-second debounce, navigation, interrupted saves, conflicts, failed reads, cross-account isolation and zero billing calls.
- [ ] Compare Release solution tests and frontend lint, test, typecheck, web and messenger builds against the same base. Verify lazy loading and no pending model changes.
- [ ] Last, run browser and real PWA, Telegram and Bale checks with linked accounts, both themes, gestures and forced closure. Distinguish emulation from device evidence.

## Definition Of Done

- [ ] Attach AC01–10 evidence and list unverified environments, baseline differences and rollback results. No public activation or release implied by Gate B.

## Implementation evidence — 2026-12-18

- AC01–03: ChartLayout215Tests exercises all four limits, Free document rejection and an actual race for the last Plus slot. PostgreSQL 17 applied the Conversations migration in a disposable database. Expiry was simulated by changing the effective plan to Free. No production data was used.
- AC04–06: layout-writer tests cover debouncing, sequencing, lost responses, conflict and expiry. Context tests separate all six combinations and adjacent 64-bit codes. ChartInstrument now also returns insCodeKey to avoid JS number rounding. Named operations use create with a fresh ID for copies. Only the last accepted mutation per record can be replayed as a success.
- AC07: PostgreSQL tests check a foreign user and deleted record replay. The API requires a user, re-resolves the plan and never calls structure activation. Layer visibility is persisted without analysis results. A real linked-account and wallet comparison remains open.
- AC08–09: strict schema and bounds tests plus factor ratio and incompatible fingerprint checks. Dates use the final trading day in each calendar bucket. Mixed factors, a missing anchor or a changed underlying bar prevent automatic restoration. No ambiguous original is rewritten by a failed read. Live corporate-action fixtures remain to be checked.
- AC10: Chrome at 1280 and 390 CSS pixels with the real panel and mocked layout transport verified Free list-only behavior, paid autosave and a second-device revision on focus. This does not certify real devices or the authenticated complete route.
- Release build of the integration test project succeeded. Eight filtered .NET tests passed with none skipped. EF reported no pending model changes. 92 chart and release-note tests passed in 10 suites with a 60-second test timeout for the repository-wide import scan. Changed TypeScript files passed ESLint. Both Telegram image builds passed.
- Rollout stays off. Remaining evidence includes full repository regressions, real authenticated clients, real messenger WebViews, rollback and account erasure. The runbook covers account cleanup manually because no permanent user deletion hook was identified.
