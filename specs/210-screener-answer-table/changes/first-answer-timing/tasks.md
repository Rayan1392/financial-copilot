# Tasks: first-answer timing in the admin log

Status: Gate B approved 2026-12-16 09:51 UTC (owner card «تأیید هر دو Gate»)

- [x] T1 `TurnStageTimer` + `TurnStages` (Application/AI/Orchestration/Timing), scoped registration.
- [x] T2 Workflow stages (PrepareStartMessage: billing_reserve, report_discussion, gate; steps 1–6) and a log line.
- [x] T3 Valuation read and technical screen reads timed (TechnicalScreenCapabilityExecutor, TechnicalScreenQuery).
- [x] T4 `UsageAccountingResult.StageTimings` stored by MessagePersistenceFunction.
- [x] T5 Admin detail usage `stageTimings`, list `answerMilliseconds` (SQL, no braces: EF formats raw SQL).
- [x] T6 Admin UI: «زمان» in the drawer, «زمان پاسخ» column.
- [x] T7 Tests: TurnStageTimerTests, TechnicalScreen199 timing test, AdminConversationLog164PostgreSql asserts,
      ai-conversation-log-format.test.ts.

## Definition of done
- [x] Build green; unit tests: only the 4 known failures (2 Feature141 baseline, 2 TelegramRenderer089 failing on
      develop too); architecture 64/64; PostgreSQL admin-log tests: only the failure that also fails on develop.
- [ ] After release: read the stage timings of a slow «P/E زیر X» answer and propose the cache (Part 2).
