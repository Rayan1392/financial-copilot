# Tasks: TSE trading hours from 1405/10/08

Status: Gate B approved 2026-12-14 by Kamran (decision card «تأیید طرح و برنامه (A+B)»)

- [x] 1. Domain `TehranMarketHours` (dated list) + tests (`TehranMarketHours207Tests`).
- [x] 2. Workers: `TsetmcPollingWorker` window, `FinalSessionRead` (`FinalReadMinutesAfterClose`), `TsetmcMarketWatchWorker`
      (`SessionEndMinutesAfterClose`); appsettings; tests.
- [x] 3. CyclicalWaves empty end = market close (options, appsettings, docker-compose, `.env.example`, admin page); market
      pulse; conditional trackers; microstructure; Data Tools as-of; shareholders; book replay; tests.
- [x] 4. Option practice (`PracticeCalendar.SessionCloseOn/OrderCutOffOn`), frontend `market-hours.ts`, lapse wording; tests.
- [x] 5. F199 quiet window default `08:30-14:00`; docs.
- [x] 6. Build, unit + architecture tests, frontend tests; CHANGELOG `[Unreleased]`.
- [x] 7. PR to develop (PR 176).

## Definition of done

- [x] Build green, no new warnings.
- [x] Tests green except `specs/test-baseline.md` and the known env-only `TelegramAssistantResponseRenderer089Tests` (fonts).
- [x] Acceptance criteria 1–8 met.
- [x] Docs updated.
