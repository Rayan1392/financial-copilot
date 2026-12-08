# Tasks: Late monthly production/sales reports (BUG-133)

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`175-monthly-production-sales-alerts/changes/late-monthly-reports`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Read `user-story.md`, `design-proposal.md`, `docs/monthly-activity-alerts.md`.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Codal source (Infrastructure, anticorruption layer)

- [ ] 1.1 `ListMonthlyActivityLettersAsync(page)` on the Codal client (LetterType=58), reusing pacing, timeout, block detection; returns local `CodalMonthlyActivityLetter` (TracingNo, symbol, company, period, correction, publish key/UTC).
- [ ] 1.2 `CodalMonthlyActivityTitle` parser (Persian digits, «(اصلاحیه)», «دوره ۱ ماهه» only).

### 2. Domain + Application

- [ ] 2.1 Domain `MonthlyReportPublication` (status transitions Pending → Stored | Fetched | Waiting → … | GaveUp | Unresolved | NotEligible; backoff schedule; give-up rule) with unit tests.
- [ ] 2.2 Application `MonthlyReportCatchUpRunner` (one bounded pass: list → store new → check satisfied → fetch through `ISingleCompanyMonthlyIngestionService` → re-check → save) behind ports `IMonthlyActivityLetterSource`, `IMonthlyReportPublicationStore`, `IStoredMonthlyReportProbe`.
- [ ] 2.3 Options `MonthlyReportCatchUp` (Enabled, IntervalSeconds, LookbackDays, InitialLookbackDays, MaxPagesPerPass, MaxFetchesPerPass, GiveUpAfterHours) validated at startup.

### 3. Persistence

- [ ] 3.1 `MonthlyReportPublications`, `MonthlyReportCatchUpState` rows/configurations; new evaluation columns; migration `Bug133LateMonthlyReports`.
- [ ] 3.2 EF store + probe implementations (company resolution reuses the Feature 133 resolver + `NoavaranEligibleCompanies`).

### 4. Worker

- [ ] 4.1 `MonthlyReportCatchUpWorker` (PeriodicTimer, scoped runner, swallow-and-log per pass, summary log), registered in Worker `Program.cs`; env vars in `docker-compose.yml` (default off).

### 5. Feature 175 lateness

- [ ] 5.1 Report reader returns the matching letter (FR-9); evaluation stores publish time, tracing no, correction, late hours, delivery class.
- [ ] 5.2 Policy `LateReportPolicy` (Domain) with `LateAfterHours`, `SuppressAfterDays` options.
- [ ] 5.3 Fan-out: Suppressed → mark completed without messages; Late / correction lines in `MonthlyActivityAlertMessageComposer`.

### 6. Docs and release

- [ ] 6.1 `docs/monthly-activity-alerts.md` (catch-up, switches, queries), `specs/bugs.md` BUG-133 row, `specs/backlog.md` two rows (Failed post diagnostics, repeated fingerprints), `specs/README.md` change entry.
- [ ] 6.2 CHANGELOG Persian line under [Unreleased] (held until the switch is on in prod, like other switched features).

## Tests

- [ ] Unit: title parser, publication transitions/backoff, LateReportPolicy, runner with fakes (AC-01..05, 10), composer lines (AC-06, 07).
- [ ] Integration (Postgres): migration, store/probe queries, Feature 175 evaluation with a letter (AC-06..08).
- [ ] Architecture tests green (Domain/Application without Infrastructure references).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green, no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [ ] Acceptance criteria AC-01..AC-10 checked; AC-11 after release (owner switches on `MONTHLY_REPORT_CATCHUP_ENABLED`).
- [ ] Reference docs updated; CHANGELOG line ready.
