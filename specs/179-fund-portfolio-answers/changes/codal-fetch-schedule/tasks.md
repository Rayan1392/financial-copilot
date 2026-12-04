# Tasks: codal-fetch-schedule

Status: Gate B: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه» for stage 3).

- [x] 1. `CodalScheduleSettings` and `CodalFetchSchedule.IsDue` (Tehran date, Jalali day window, hour, once per day).
- [x] 2. `ICodalFetchStore.GetLastRunCreatedAtAsync`; `CodalFetchCycle.QueueScheduledIfDueAsync`; worker calls it each cycle.
- [x] 3. Options `CodalFundPortfolio:Schedule` with startup validation; `appsettings.json` (API, Worker); `.env.example`.
- [x] 4. `GET api/v1/admin/fund-portfolio-codal/schedule`; panel line and «خودکار» label.
- [x] 5. Tests: rule theory, once-per-day and disabled cases, cycle (active manual run, next day, switched off); Vitest for the panel.
- [x] 6. CHANGELOG `[Unreleased]`, `docs/fund-portfolio-source-policy.md`.
- [ ] 7. Deploy: `CodalFundPortfolio__Schedule__Enabled=true` in the server `.env`, restart `worker` (and `api` for the panel line); AC-05.

## Definition of Done

- [x] Build green; Codal unit tests and architecture tests green; admin Vitest green.
- [ ] AC-05 verified on the server.
