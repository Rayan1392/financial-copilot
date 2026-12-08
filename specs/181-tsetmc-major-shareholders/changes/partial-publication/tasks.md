# Tasks: Never store a partly published major-shareholders list (BUG-126)

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`181-tsetmc-major-shareholders/changes/partial-publication`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] `dated-daily-read`, `schedule-retry`, `latest-session-date` are done.
- [ ] Read `user-story.md`, the design proposal and `docs/tsetmc-webservice-datasource.md`.

## Implementation Tasks

### 1. Domain

- [ ] `ShareholderPublicationSettle` (Domain): given the first sighting of a published date, now and the settle time,
      says whether the session may be read. Unit tests (before/at/after, 0 = off).
- [ ] `ShareholderAttemptSchedule`: verify slots as a second list of moments (parsed like slots; no follow-ups);
      `DueAttempt` marks an attempt as verify. Unit tests.
- [ ] `ShareholderReadOutcome`: rule «no dated list + stored holders ⇒ Waiting» as a Domain function. Unit tests.

### 2. Application

- [ ] `ShareholderSyncStatus.Settling` and `ShareholderSyncTrigger.Verify` / `Repair`.
- [ ] `ShareholderWorkerCycle.RunDueSlotAsync`: first sighting = earliest scheduled record with the same `PublishedFor`;
      record `Settling` until settled; then run.
- [ ] `ShareholderWorkerCycle`: verify attempt — when the last completed run's `PublishedFor` equals the current one and no
      verify run exists for it, run all shares (not only waiting) with trigger Verify; when a newer session is out, a normal
      run (settle applies).
- [ ] `MajorShareholdersSyncUseCase.ReadAndStoreAsync`: Empty→Waiting rule for runs with a publication.
- [ ] `MajorShareholdersSyncUseCase.RepairSessionsAsync(sessions, dryRun)`: per session in order, read the dated list of
      the session's published date (the date after it in the dated answer), decide with `ShareholdingStorageRule`,
      apply unless dry-run; return counts per session and the check shares' before/after.
- [ ] Settings: `PublicationSettleMinutes` (default 60), `VerifySlots` (default Sunday–Thursday 08:00), validated at start.

### 3. Infrastructure / API

- [ ] Run store: query of the first sighting and of an existing verify run for a published date (EF Core, no migration
      expected: status/trigger are stored as text — check; add a migration only if they are not).
- [ ] `POST api/v1/admin/tsetmc/shareholders/repair-sessions` (Admin policy, audited like `sync`), 1–5 sessions, dates
      oldest first; one repair at a time (refused while an all-symbols run is active).
- [ ] Admin page: show `Settling`, `Verify` and `Repair` in «اجراهای اخیر» in Persian («در انتظار تکمیل انتشار»،
      «بازخوانی صبح»، «اصلاح جلسه‌ها»).

### 4. Percent display

- [ ] Frontend `major-shareholders.ts`: `changePercents(previous, current)` returns three decimals when both round equal
      at two decimals and differ; used by card and poster change lines. Vitest.
- [ ] Backend `MajorShareholdersTextComposer`: the same rule for the text answer. Unit test.

### 5. Docs and release notes

- [ ] `docs/tsetmc-webservice-datasource.md`: row-by-row publication, settle time, morning re-read, repair API.
- [ ] `specs/bugs.md` BUG-126 status; `CHANGELOG.md` [Unreleased] Persian Fixed line.

### 6. Production repair (after release, owner's go-ahead)

- [ ] Dry-run for sessions 2026-12-05, 2026-12-06, 2026-12-07 from the owner's admin session; report counts and شگل/خزامیا.
- [ ] After the owner approves the dry-run: real run; check AC 6 on the card.

## Tests

- [ ] Unit: settle rule, verify slots, Empty→Waiting, repair ordering (part list then full list of the same session),
      regression with شگل rows (2 rows → 3 rows), percent display.
- [ ] Integration: worker cycle with fake dated source — first sighting at 21:30 → Settling → run at 22:30; morning verify
      replaces a part list once; repair dry-run writes nothing.
- [ ] Frontend: Vitest for the change line.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green, no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes` clean for `FinancialIngestionDbContext`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; no new typecheck error.
- [ ] Acceptance criteria 1–5, 7, 8 checked before merge; 6 after release.
- [ ] CHANGELOG line, bugs.md, docs updated.
