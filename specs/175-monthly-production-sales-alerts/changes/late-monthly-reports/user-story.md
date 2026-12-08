# User Story: Late monthly production/sales reports (BUG-133)

## Feature Folder

`175-monthly-production-sales-alerts/changes/late-monthly-reports`

## Layers / Area

Layers: backend | database | ops
Area: FinancialData | Notifications

## Priority

P1

## Complexity

L

## Depends On

None (133 channel trigger, 057 single-company ingestion and 175 alerts are in production)

## References

- `specs/175-monthly-production-sales-alerts/changes/late-monthly-reports/design-proposal.md` (approved at Gate A, 2026-12-08)
- `docs/monthly-activity-alerts.md`
- `specs/133-telegram-channel-monthly-report-trigger/`, `specs/057-nadpco-monthly-activity-freshness-and-sales-lookup/`
- Codal list client: `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/CodalFundDisclosureClient.cs` (change «codal-fetch-skip-stored»)
- Single-company ingestion: `ISingleCompanyMonthlyIngestionService.ExecuteDirectAsync` (`SingleCompanyMonthlyIngestionContracts.cs`)
- Data model: `FinancialIngestionDbContext` (`MonthlyReports`, `MonthlyActivityEvaluations`, `NoavaranEligibleCompanies`, `Companies`)
- BUG-132 (NADPCO daily token allowance): extra vendor calls must reuse the shared token path.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a subscriber of monthly production/sales alerts,
I want every company's monthly report to reach Sapio on the day Codal publishes it, and a report that reaches us late to say so,
so that an alert is never an old report dressed up as news, and no report is silently missing.

## Business Context

On 1405/09/16 the owner got alerts for بپیوند and غالبر Aban reports that Codal had published on 1405/09/07. Monthly
reports enter only through Noavaran channel posts (Feature 133) or a manual admin fetch; a missing or failed post is never
retried, and no stored report knows its Codal publish time. See the design proposal §1.

## Scope

- A: Codal-driven catch-up of monthly activity letters (`LetterType=58`), fetching gaps through the existing single-company ingestion, with bounded retries.
- B: Codal publish time, TracingNo and correction flag stored per company/month letter.
- C: Feature 175 lateness rule and message lines; correction-based first message line.
- One-time catch-up of the current month after deploy (first run lookback).

## Out Of Scope

- Why Feature 133 posts fail and keeping company/period in Failed rows (→ `specs/backlog.md`).
- Repeated RevisionFingerprint across months of one company (→ `specs/backlog.md`, check separately).
- Turning on the spec 057 daily monthly refresh.
- Any user-facing setting for the late rule (thresholds are server settings).

## Functional Requirements

1. FR-1 `MonthlyReportCatchUpWorker` (Worker host) runs every `MonthlyReportCatchUp:IntervalSeconds` (default 1800) when `MonthlyReportCatchUp:Enabled` (default false). One pass at a time (no overlap).
2. FR-2 A pass reads Codal's `LetterType=58` list newest first, page by page, until it reaches a letter at or before the newest publish key already stored, or a letter older than `LookbackDays` (default 10), or `MaxPagesPerPass` (default 60). Requests use the Codal client's pacing, timeout and block handling; a block or unexpected response ends the pass with one warning and the stored stop point unchanged.
3. FR-3 Only titles «گزارش فعالیت ماهانه دوره ۱ ماهه منتهی به YYYY/MM/DD» with optional «(اصلاحیه)» are kept; other titles are skipped and counted.
4. FR-4 Each kept letter is stored once in `MonthlyReportPublications` (unique TracingNo) with symbol, company name, Jalali period, correction flag, Codal publish time (Tehran → UTC) and resolved `ExternalCompanyId` (by symbol, the same resolver Feature 133 uses, Noavaran-eligible only). Unresolved or not eligible → status `Unresolved` / `NotEligible`, never fetched.
5. FR-5 A `Pending` letter is satisfied when a `MonthlyReports` row exists for the company and period (NoavaranCurrentApi, ProductSales, OutputType 0, accepted) whose `LastSynchronizedAt` is at or after the letter's publish time; for an original letter any accepted row of that period also satisfies it. Satisfied → `Stored` with no vendor call.
6. FR-6 Otherwise the pass calls `ExecuteDirectAsync(company, year, month)` at most `MaxFetchesPerPass` (default 20) times, oldest letter first, never two letters of one company in one pass. After the call FR-5 is checked again: satisfied → `Fetched`; not → `Waiting` with next attempt at 30 min, 1 h, 2 h, 4 h, 8 h, then every 12 h, until `GiveUpAfterHours` (default 72) after publish → `GaveUp` (one warning per letter).
7. FR-7 Feature 133 is unchanged and stays the fast path; a report it stores satisfies the letter at the next pass.
8. FR-8 The first pass after deploy uses `InitialLookbackDays` (default 25) so the Aban 1405 letters we missed are fetched; later passes use `LookbackDays`.
9. FR-9 Feature 175 reads, for each report it evaluates, the newest stored letter of that company and month whose publish time is at or before the report row's `LastSynchronizedAt`. It stores `CodalPublishedAtUtc`, `CodalTracingNo` and `BasedOnCorrection` on the evaluation. No letter known → treated as on time (today's behaviour).
10. FR-10 Lateness = report `LastSynchronizedAt` − `CodalPublishedAtUtc`. ≤ `LateAfterHours` (default 24): normal message. ≤ `SuppressAfterDays` (default 7): message with the line «این گزارش {تاریخ شمسی انتشار} در کدال منتشر شده و با تأخیر به دست ما رسیده است.». Longer: evaluated and stored (median stays complete), fan-out completed with no message and no charge.
11. FR-11 When the evaluation is the first live one for the month and `BasedOnCorrection` is true, the message has the line «این پیام بر پایه‌ی اصلاحیه‌ی گزارش این ماه است.». An actual correction message («اصلاحیه: …») is unchanged.
12. FR-12 Observability: per pass one information log with letters seen, new, stored, fetched, waiting, given up, unresolved, oldest waiting age; warnings for block/unexpected response and give-up; no per-letter info spam.

## Data / Schema

- New table `MonthlyReportPublications` in `FinancialIngestionDbContext`: `Id` uuid PK; `CodalTracingNo` bigint unique; `Symbol` varchar(64); `CompanyName` varchar(512); `ExternalCompanyId` varchar(64) null; `JalaliYear` int; `JalaliMonth` int; `IsCorrection` bool; `PublishedAtUtc` timestamptz; `Status` varchar(32); `Attempts` int; `NextAttemptAtUtc` timestamptz null; `LastError` varchar(500) null; `CreatedAtUtc`, `UpdatedAtUtc` timestamptz. Indexes: (`ExternalCompanyId`, `JalaliYear`, `JalaliMonth`, `PublishedAtUtc`), (`Status`, `NextAttemptAtUtc`), (`PublishedAtUtc`).
- New table `MonthlyReportCatchUpState` (single row): `LastPublishKey` varchar(32), `LastPassAtUtc`, `InitialPassDone` bool.
- `MonthlyActivityEvaluations`: add nullable `CodalPublishedAtUtc` timestamptz, nullable `CodalTracingNo` bigint, `BasedOnCorrection` bool default false, nullable `LateHours` int, `Delivery` varchar(16) default 'Normal' (Normal | Late | Suppressed).
- One migration `Bug133LateMonthlyReports`; existing rows unchanged.

## Acceptance Criteria

- [ ] AC-01 A letter on Codal whose report we do not have is fetched within one pass, and the report row and an evaluation exist afterwards (integration test with fake Codal source and fake ingestion).
- [ ] AC-02 A letter already delivered by Feature 133 causes no vendor call.
- [ ] AC-03 Provider without data: the letter waits with the backoff schedule and becomes `GaveUp` after 72 h; never more than `MaxFetchesPerPass` calls per pass.
- [ ] AC-04 Codal block / malformed response: pass ends, warning logged, stop point not moved, next pass retries.
- [ ] AC-05 Unknown symbol or non-eligible company: `Unresolved`/`NotEligible`, no fetch.
- [ ] AC-06 A report stored 2 days after its Codal publish time alerts with the «با تأخیر» line; one stored 9 days after (بپیوند case) is evaluated, fan-out completed, no delivery, no charge.
- [ ] AC-07 غالبر case: first stored version comes from a correction letter → the message has the «بر پایه‌ی اصلاحیه» line and no «اصلاحیه:» line.
- [ ] AC-08 Report with no known letter behaves exactly as today (regression tests of Feature 175 pass unchanged).
- [ ] AC-09 Title parser accepts the verified titles (with/without «(اصلاحیه)», Persian digits) and rejects others.
- [ ] AC-10 With `Enabled=false` nothing runs and no table is read by the worker.
- [ ] AC-11 After deploy and switch-on in production, the first pass stores the Aban 1405 letters, and the owner sees no alert older than 7 days (checked read-only by query, owner runs the switch).

## Assumptions

- Codal `api/search/v2/q?...LetterType=58...` lists monthly activity letters of all publishers newest first, 20 a page, same DTO as `LetterType=8` (verified 2026-12-08 in a browser). It also lists holding companies (`ن-۳۱`); eligibility filtering drops them.
- Prod reaches search.codal.ir (the fund Codal fetch already runs there).
- A report row is never updated in place: a new revision is a new row with a new `LastSynchronizedAt`, so FR-5 can use it.
- A correction whose vendor payload does not change gives no new row; such a letter ends as `GaveUp` after 72 h with a warning. Acceptable (bounded calls).
- Vendor call volume: at most 20 single-company fetches × 5 output types per 30 min, only for gaps; the token path is the BUG-132 shared token.
