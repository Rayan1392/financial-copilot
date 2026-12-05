# Tasks: Retry the scheduled major-shareholders check every 30 minutes until midnight

Status: Gate B: Approved by Kamran on 2026-12-05 (Gate A and Gate B together, decision card in the project thread)

## Feature Folder

`181-tsetmc-major-shareholders/changes/schedule-retry`

## Before Starting

- [x] Gate A and Gate B approved by the owner (see `Status:`).
- [x] Feature 181 is done (released).
- [x] No open question blocks this change.

## Implementation Tasks

- [x] 1. Domain: `ShareholderAttemptSchedule.WithFollowUps`, `DueAttempt` (moment + its slot), `NextFollowUp`;
      follow-ups end at 24:00 Tehran of the slot's day; `DueSlot` keeps its meaning. Unit tests.
- [x] 2. Application: `IShareholderSyncRunStore.HasCompletedScheduledRunSinceAsync`; `ShareholderSyncSettings.PendingAttemptAsync`
      and `NextAttemptAsync` as the one owner of "what is due"; used by `ShareholderWorkerCycle`, the backfill's
      `DailyWorkWaitsAsync` and `ShareholdersQueries`. Use-case tests for the owner's Saturday case and a failed run.
- [x] 3. Infrastructure: EF Core query; `TsetmcShareholders:ScheduleRetryMinutes` (default 30, 0 or 5–180, validated on start);
      appsettings, `.env.example`.
- [x] 4. API + admin page: `scheduleRetryMinutes` in the status; the retry rule under «نوبت‌های دریافت». Frontend test.
- [x] 5. Docs: `docs/tsetmc-webservice-datasource.md`.
- [x] 6. CHANGELOG [Unreleased] in Persian.

## Definition Of Done

- [x] Backend Release build green with no new warnings.
- [x] Unit tests green except the 4 that fail identically on clean develop in this environment (Feature141 ×2,
      TelegramAssistantResponseRenderer089 ×2); architecture tests green; shareholder endpoint tests green.
- [x] Frontend: admin page tests green; `tsc --noEmit` has the same 37 baseline errors as develop, none new.
- [x] Acceptance criteria 1–6 covered by tests.
