# Tasks: Late monthly production/sales reports (BUG-133)

Status: Gate A: Approved by Kamran on 2026-12-08 — Gate B: Approved by Kamran on 2026-12-08 (decision card) — implemented 2026-12-08, switch off

## Feature Folder

`175-monthly-production-sales-alerts/changes/late-monthly-reports`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Read `user-story.md`, `design-proposal.md`, `docs/monthly-activity-alerts.md`.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Codal source (Infrastructure, anticorruption layer)

- [x] 1.1 `ListMonthlyActivityLettersAsync(page)` on the Codal client (LetterType=58), reusing pacing, timeout, block detection; returns local `CodalMonthlyActivityLetter` (TracingNo, symbol, company, period, correction, publish key/UTC).
- [x] 1.2 `CodalMonthlyActivityTitle` parser (Persian digits, «(اصلاحیه)», «دوره ۱ ماهه» only).

### 2. Domain + Application

- [x] 2.1 Domain `MonthlyReportPublication` (status transitions Pending → Stored | Fetched | Waiting → … | GaveUp | Unresolved | NotEligible; backoff schedule; give-up rule) with unit tests.
- [x] 2.2 Application `MonthlyReportCatchUpRunner` (one bounded pass: list → store new → check satisfied → fetch → re-check → save) behind ports `IMonthlyActivityLetterSource`, `IMonthlyReportPublicationRepository`, `IMonthlyReportCompanyResolver`, `IStoredMonthlyReportProbe`, `IMonthlyReportFetcher` (adapter over `ISingleCompanyMonthlyIngestionService`).
- [x] 2.3 Options `MonthlyReportCatchUp` (Enabled, IntervalSeconds, LookbackDays, InitialLookbackDays, MaxPagesPerPass, MaxFetchesPerPass, GiveUpAfterHours) validated at startup.

### 3. Persistence

- [x] 3.1 `MonthlyReportPublications`, `MonthlyReportCatchUpState` rows/configurations; new evaluation columns; migration `Bug133LateMonthlyReports`.
- [x] 3.2 EF store + probe implementations (company resolution reuses the Feature 133 resolver + `NoavaranEligibleCompanies`).

### 4. Worker

- [x] 4.1 `MonthlyReportCatchUpWorker` (PeriodicTimer, scoped runner, swallow-and-log per pass, summary log), registered in Worker `Program.cs`; env vars in `docker-compose.yml` (default off).

### 5. Feature 175 lateness

- [x] 5.1 Report reader returns the matching letter (FR-9); evaluation stores publish time, tracing no, correction, late hours, delivery class.
- [x] 5.2 Policy `LateReportPolicy` (Domain) with `LateAfterHours`, `SuppressAfterDays` options.
- [x] 5.3 Fan-out: Suppressed → mark completed without messages; Late / correction lines in `MonthlyActivityAlertMessageComposer`.

### 6. Docs and release

- [x] 6.1 `docs/monthly-activity-alerts.md` (catch-up, switches, queries), `specs/bugs.md` BUG-133 row, `specs/backlog.md` two rows (Failed post diagnostics, repeated fingerprints), `specs/README.md` change entry.
- [~] 6.2 CHANGELOG Persian line under [Unreleased] (held until the switch is on in prod, like other switched features; text in the PR).

## Tests

- [x] Unit: title parser, publication transitions/backoff, LateReportPolicy, runner with fakes (AC-01..05, 10), composer lines (AC-06, 07).
- [x] Integration (Postgres): migration, store/probe queries, Feature 175 evaluation with a letter (AC-06..08).
- [x] Architecture tests green (Domain/Application without Infrastructure references).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green, no failure outside `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [x] Acceptance criteria AC-01..AC-10 checked; [~] AC-11 after release (owner switches on `MONTHLY_REPORT_CATCHUP_ENABLED`).
- [x] Reference docs updated; CHANGELOG line ready (held, in the PR).

## Notes

- Added option `MonthlyReportCatchUp:GraceMinutes` (default 20): a new letter is first checked 20 minutes after publication so the channel post (Feature 133) usually stores the report first and no duplicate provider call is made. Within the approved design (§3 A, "Feature 133 stays the fast path").
- The Codal list goes through `CodalFundDisclosureClient`, which now also implements `IMonthlyActivityLetterSource` (shared process-wide pacing with the fund fetch).
