# Tasks: Major shareholders shown as of the latest session (BUG-102)

Status: Gate B: Approved by Kamran on 2026-12-04 (with the proposals of OQ-354, OQ-355 and OQ-356)

## Feature Folder

`181-tsetmc-major-shareholders/changes/latest-session-date`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (181 and 182 released in v1.51.0).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-354/355/356 settled at Gate B).
- [x] Work in a worktree from `origin/develop` (the main tree is shared with other sessions).

## Implementation Tasks

### 1. Domain: dates of a list

- [x] 1.1 `ShareholdingListDates` (Domain/Financial/Shareholders): the day a list started (requirement 4: backfilled →
      `ObservedOn` as a session; run `AfterSession` → session; else read day), the as-of day, and "changed on the latest
      session". `MajorShareholdersCardBuilder.Day` delegates to it.
- [x] 1.2 `ShareholdingConfirmation.Next(DateOnly? current, DateOnly? session)`: the later of the two, never backward;
      null session keeps `current`.
- [x] 1.3 `ShareholdingWindowBases.Choose(days, window, DateOnly? confirmedThrough)`: the anchor is the later of
      `days[0]` and `confirmedThrough`; a base equal to `days[0]` is returned (empty set) instead of skipped;
      `latest` unchanged (the caller decides an empty latest set).

### 2. Database

- [x] 2.1 `MajorShareholderSnapshotRow.ConfirmedThrough` (`DateOnly?`) and its EF configuration (`date`, nullable).
- [x] 2.2 Migration `Change181LatestSessionDate` in `FinancialIngestionDbContext`, with a down migration; check
      `dotnet ef migrations has-pending-model-changes`. Before generating it, check that no other session holds an
      ungenerated or uncommitted migration for the same context.

### 3. Feature 181 sync and backfill

- [x] 3.1 `ShareholdingWrite` carries the run's session (`DateOnly? Session`). `MajorShareholdersSyncUseCase` passes
      `run.Publication?.AfterSession` (null for a single-symbol run).
- [x] 3.2 `EfCoreShareholdingSnapshotStore.ApplyAsync`: Insert and ReplaceDay write `ConfirmedThrough` = session;
      RemoveDay moves the earlier snapshot's value forward, in the same transaction.
- [x] 3.3 New `IShareholdingSnapshotStore.ConfirmAsync(instrumentCode, observedOn, session)`, called for an Unchanged
      outcome with a session. It is one `ExecuteUpdateAsync` of that row that only moves the value forward (`WHERE
      ConfirmedThrough IS NULL OR ConfirmedThrough < @session`). A failure is logged and counted as Unchanged, because
      the list itself was read correctly.
- [x] 3.4 `ApplyHistoryAsync`: when it removes the repeating stored snapshot, carry its `ConfirmedThrough` (else its
      run's `AfterSession`) to the newest backfilled snapshot.

### 4. Admin page (181)

- [x] 4.1 `GetHistoryAsync` returns, for the two newest snapshots, `ProviderDate`, the run's `AfterSession`, and
      `ConfirmedThrough`. `InstrumentShareholdersView` adds `AsOf`, `ListSince` and `ChangedOnLatestSession`. When the
      list did not change on the latest session, `Changes` compares the newest list with itself.
- [x] 4.2 `AdminInstrumentShareholdersResponse` gains `asOf`, `asOfAfterSession`, `listSince` and
      `changedOnLatestSession`.
- [x] 4.3 `major-shareholders-page.tsx`: the header of requirement 5, the last-change line, and «—» in «تغییر».
      Update the frontend type.

### 5. Feature 182 card and text

- [x] 5.1 `MajorShareholdersSnapshot` and `MajorShareholdersInstrument` carry `ConfirmedThrough` (of the newest
      snapshot). `EfCoreMajorShareholdersReader` reads it.
- [x] 5.2 `GetMajorShareholdersCardUseCase`: bases via `Choose(..., confirmedThrough)`; price day = as-of day.
- [x] 5.3 `MajorShareholdersCardBuilder`: `asOf` = as-of day; `lastChange`; an empty `latest` set when the list did not
      change on the latest session; empty 7/30/90 sets. `MajorShareholdersCard.CurrentSchemaVersion` = 2 with the new
      `LastChange` field.
- [x] 5.4 `MajorShareholdersTextComposer`: the header, title and empty sentence of requirement 10.
- [x] 5.5 `lib/chat/major-shareholders.ts`: parse versions 1 and 2, `lastChange`, and labels by version
      (`windowLabel(card, window)`, `windowTitle(card, window)`).
- [x] 5.6 `major-shareholders-card.tsx` and `major-shareholders-poster.tsx`: header with «بدون تغییر از …», chips and
      titles by version, and the empty-latest sentence in place of the base line. Keep `whitespace-nowrap` on the new
      labels.

### 6. Docs and records

- [x] 6.1 `docs/tsetmc-webservice-datasource.md` (181 storage and the 182 answer), `docs/domain-glossary.md` (Confirmed
      session, As-of day), and requirements 10, 11 and 13 of `specs/182-major-shareholders-answers/user-story.md`
      marked as changed by this change.
- [x] 6.2 `specs/bugs.md` BUG-102 → Fixed; OQ-354/355/356 → Answered; `specs/README.md` 181 entry; CHANGELOG
      `[Unreleased]` Fixed line in Persian.

## Tests

- [x] Unit (`MajorShareholders181DomainTests`, `MajorShareholders181UseCaseTests`, `MajorShareholders182Tests`):
  - the confirmation rule;
  - the sync passing the session for each outcome;
  - list dates;
  - window bases with an anchor;
  - the builder for changed and unchanged latest sessions;
  - the price day;
  - the text composer.
- [x] PostgreSQL (`MajorShareholders181PostgreSqlTests`, `MajorShareholders181BackfillPostgreSqlTests`,
      `MajorShareholders182PostgreSqlTests`): `ConfirmAsync` only forward; the four write actions; the backfill
      carry-over; the reader returning `ConfirmedThrough`.
- [x] Endpoint and E2E (`MajorShareholders181EndpointTests`, `MajorShareholders182E2ETests`): the new response fields;
      a question about an unchanged share.
- [x] Architecture tests stay green (no new dependency in Application).
- [x] Frontend (Vitest): admin page (changed and unchanged); card v1 and v2; empty latest; pictures.
- [x] Browser script `scripts/major-shareholders.browser.mjs`: an «اخابر»-like fixture (unchanged latest session), with
      the one-line label check of BUG-098.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
      `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [x] In `src/frontend`: `npm run lint` (CRLF rule as usual), `npm run test` and `npm run build` green; `npm run
      typecheck` adds no type error beyond `specs/test-baseline.md`.
- [x] Acceptance criteria AC-01 to AC-10 checked; AC-11 handed to the owner.
- [x] Reference docs updated (task 6).
- [x] CHANGELOG line under `## [Unreleased]`.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.

## Owner Steps After Release

1. The migration runs when the API starts. It adds one nullable column; the deploy takes no backup.
2. Run one manual all-symbols run on the admin page («دریافت دستی» → «دریافت برای همه نمادها», about 22 minutes) so that
   `ConfirmedThrough` is filled (OQ-356).
3. Check «اخابر» on the admin page and in chat (AC-11).
