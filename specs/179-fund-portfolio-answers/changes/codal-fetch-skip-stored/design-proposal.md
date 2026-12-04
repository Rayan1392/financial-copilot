# Design proposal: skip fund reports already stored before asking Codal

Status: Proposed — not approved

## Feature Folder   `179-fund-portfolio-answers/changes/codal-fetch-skip-stored`
## Layers / Area    backend|frontend · FinancialData
## Priority         P1
## Complexity       M
## Depends On       179 `changes/codal-fetch`, `changes/codal-fetch-schedule`, `changes/codal-fetch-resilience` (BUG-104), `changes/funds-table-redesign` (all in v1.54.0)
## References       `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/CodalFetch/CodalFetchUseCases.cs` (`CodalFetchRunner`), `.../CodalFetchContracts.cs` (`ICodalFetchStore`, `CodalFetchOutcomes`), `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/EfCoreCodalFetchStore.cs`, `src/frontend/src/lib/fund-portfolio/funds-table.ts`, `docs/fund-portfolio-source-policy.md`

## The request (owner, 2026-12-04)

Every run of «دریافت از کدال» starts from the beginning, whatever is already stored. It should first look at what is
already received for the run's period, and not search or download those again, so that Codal's rate limit
(«تأیید کاربر» page, HTTP 429) is not hit.

## What a run does today (checked in code, v1.54.0)

For each distinct Codal symbol of the funds in scope (≈66):

1. **Letter search** — `FindPortfolioLettersAsync`: at least one request to `search.codal.ir`, always.
2. **Attachments page** — `GetAttachmentsAsync`: one request **per letter in range, always**, even when every workbook of
   that letter was settled by an earlier run.
3. **Download** — only for workbooks not settled yet (`GetSettledKeysAsync`). This is the only skip today, and it comes
   after steps 1–2.

So a run where everything is already stored still sends ≈66 search requests plus one attachments page per letter
(the owner's screenshot: «۱۴ اطلاعیه · ۰ فایل» — 14 attachments pages read, nothing new). These are the requests that
trip the throttle.

## Proposed change

The decision is made per **fund and month** from what is stored, before any request for it.

**Months the run covers.** A run of N months («ماه آخر» = 1) covers the report months `cur−N … cur−1` (Tehran calendar),
i.e. «ماه آخر» in آذر 1405 means the آبان 1405 report. The letter search keeps its current, slightly wider window
(published from `cur−N`), so nothing that is found today is lost.

1. **Skip the symbol (no search request).** Before searching a Codal symbol, the runner asks the store which of the
   symbol's in-scope funds already have an **active** report (`FundPortfolioReports`, provider MonthlyDisclosure) for
   every month the run covers. If all of them do, the symbol is skipped: no request to Codal, and one row
   `AlreadyStored` («از قبل دریافت شده») is recorded for it (not settled, not a failure; it does not count toward
   `PartialSuccess` nor the breaker). An umbrella symbol (رویین → سورنافود، امگا، رویین) is skipped only when **all** its
   registered funds have the months.
2. **Skip the letter (no attachments page).** When the symbol is searched, a letter is skipped before its attachments page
   when, for every registered in-scope fund under its symbol, either
   - the letter is not a correction and the fund already has that month, or
   - an earlier run already settled a workbook of **this** letter (TracingNo) for that fund.

   The second rule stops a correction («اصلاحیه») from being re-read on every daily run once it has been handled.
3. **Downloads** keep the existing settled-key skip (unchanged).
4. **Failed items keep being retried (BUG-104).** Failure rows are never "stored": a month with a failed download or
   attachments page has no active report, so the next run searches it again. Nothing new is needed for that.
5. **Corrections to a stored month** — see open question below. With option (a) a manual run can tick
   «بررسی اصلاحیه‌ها», which turns off rule 1 for that run (search every symbol) but keeps rule 2.

### Store and application

- `ICodalFetchStore.GetStoredMonthsAsync(fundIds, fromMonthKey, toMonthKey)` → set of `(FundId, MonthKey)` from active
  reports (one query per run, indexed by `(FundId, PeriodEndDate)`).
- `ICodalFetchStore.GetSettledFundLettersAsync(tracingNos)` → set of `(TracingNo, FundId)` from settled rows (same query
  as `GetSettledKeysAsync`, one more projection).
- The skip decision is a small pure rule (`CodalFetchSkipPolicy`) in Application, unit-tested without a database;
  `CodalFetchRunner` only asks it.
- New outcome `CodalFetchOutcome.AlreadyStored` (14 chars; `Outcome` column max 32): **no migration**.
- New run flag `RecheckCorrections` (only if option (a) is chosen) — a bool column on the run: **one small migration**.
- Run message on success: «N صندوق از قبل کامل بود و از کدال پرسیده نشد.» Each skip is also logged (debug level, run
  id, Codal symbol) so the saving is visible without log spam.

### Admin UI (`/admin/fund-portfolio`)

- Funds table: a fund whose symbol was skipped shows «از قبل دریافت شده» (muted) instead of «گزارش جدیدی نبود».
- Results table: `AlreadyStored` rows are folded into one summary line («۵۸ صندوق از قبل دریافت شده بود») instead of 58 rows.
- Status line: letters/files counts unchanged; a third count «N رد شد».
- Option (a) only: a checkbox «بررسی اصلاحیه‌ها» next to «دریافت از کدال».

## Expected effect

A run where every fund already has the covered month sends **0** requests to Codal (today ≈80+). A daily scheduled run
between the 5th and 25th asks Codal only about funds whose last report is still missing, so the run gets shorter every
day of the month.

## Open question for the owner

**Corrections («اصلاحیه») published after a month is already stored.** Skipping the search (rule 1) means a later
correction of a stored month is not seen.

- **(a) Skip the search; check corrections only on request** (recommended): a checkbox «بررسی اصلاحیه‌ها» on the
  manual run searches every symbol again (still skipping handled letters). Largest saving; corrections are rare.
- **(b) Always search, skip only letters and files**: ≈66 search requests per run stay (one per symbol), the
  attachments pages and downloads go. Corrections are always found; no new option.

## Alternatives considered

- Remember a "symbol done" flag per run instead of reading stored reports: rejected; the stored reports are the single
  owner of "what we have" (a report deleted by the admin is fetched again automatically).
- Cache Codal responses: does not reduce requests on the next day and goes stale.

## Risks

- A fund registered under the wrong Codal symbol is never complete, so it is always searched (same as today).
- A fund that has stopped publishing is always searched (bounded: one search request per such symbol).

## Plan (for Gate B, after Gate A)

1. Application: `CodalFetchSkipPolicy` (covered months, symbol skip, letter skip); `AlreadyStored` outcome; store port
   methods; runner uses them before `FindPortfolioLettersAsync` and `GetAttachmentsAsync`; summary message; (a) run flag
   through `StartAsync` and the API request.
2. Infrastructure: the two store queries in `EfCoreCodalFetchStore`; (a) migration for the run flag.
3. Frontend: «از قبل دریافت شده» in `codalStates` / funds table, folded summary row in the results table, (a) checkbox.
4. Tests (fakes, no codal.ir): all funds stored → zero source calls; umbrella with one missing fund → searched; stored
   non-correction letter → no attachments page; handled correction → no attachments page; unhandled correction → read;
   failed download last run → retried; (a) recheck flag → searched. Vitest for labels and the summary row.
5. Docs: `tasks.md`, `CHANGELOG.md` `[Unreleased]` (Persian), `docs/fund-portfolio-source-policy.md` (request budget).
6. Verify: `dotnet build -c Release`, unit + architecture tests, admin Vitest. PR to `develop`.

## Acceptance criteria

- AC-01: A run where every in-scope fund has an active report for every covered month makes no request to Codal and says
  how many funds were skipped.
- AC-02: A symbol with at least one fund missing a covered month is searched; letters whose funds are all done are not
  opened.
- AC-03: Items that failed in an earlier run (BUG-104) are retried on the next run.
- AC-04: A correction already handled is not read again; (a) a new correction is found when «بررسی اصلاحیه‌ها» is ticked /
  (b) on every run.
- AC-05: The funds table shows «از قبل دریافت شده» for skipped funds; the results table folds them into one line.
