# Tasks: BUG-120 — Monthly activity report wording

Status: Gate A: Approved by Kamran on 2026-12-07 · Gate B: Approved by Kamran on 2026-12-07

## Implementation Tasks
- [x] A. `MonthlyActivityTrendIntentRules.SupportedTrendPhrases` + registry aliases «عملکرد ماهانه», «فعالیت ماهانه» for `monthly_activity_trend`.
- [x] B. `LooksLikeQuarterlyReportTableQuery`: a monthly cue («ماهانه», «monthly») without a quarter cue is not the quarterly table.
- [x] C. «عملکرد», «فعالیت» in `DeterministicCapabilityInterpreter.NonEntityWords`; «ماهانه» in `QuarterlyHintQuestionWords`.

## Tests
- [x] Unit `Bug120MonthlyPerformanceReportTests` (criteria 1, 2).
- [x] Golden case `trend-monthly-performance-report-fa` in `SemanticDialogueGovernance`.
- [x] Touched suites (661 passed), full unit and architecture suites.

## Definition Of Done
- [x] Release build and tests green outside known env-only failures.
- [x] `specs/bugs.md` BUG-120 row; Persian line under `## [Unreleased]` in `CHANGELOG.md`.

## Deviation from the design
Design C put «ماهانه» in the quarterly hint `StopWords`. That changed the frozen request objects of the Feature 161
routing baseline (`CashFlowReport161RoutingBaselineTests`: V1 hint «روند فروش ماهانه فولاد» → «روند فروش فولاد»), so
«ماهانه» went to `QuarterlyHintQuestionWords` instead: it is removed only from the interpreter's company entity span,
and request objects stay as they were. Same effect for this bug.
