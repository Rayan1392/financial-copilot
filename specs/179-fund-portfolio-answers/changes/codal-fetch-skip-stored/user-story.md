# User Story: fetch from Codal's portfolio-report list and skip what is already stored

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch-skip-stored`

## Layers / Area

Layers: backend | database | frontend
Area: FinancialData | Administration

## Priority

P1

## Complexity

L

## Depends On

179 `changes/codal-fetch`, `changes/codal-fetch-schedule`, `changes/codal-fetch-resilience` (BUG-104), `changes/funds-table-redesign` — all released in v1.54.0.

## References

- `specs/179-fund-portfolio-answers/changes/codal-fetch-skip-stored/design-proposal.md` (approved at Gate A, revision 2)
- `specs/179-fund-portfolio-answers/changes/codal-fetch/design-proposal.md` (verified Codal endpoints)
- `docs/fund-portfolio-source-policy.md`
- Code: `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/CodalFetch/`, `.../MonthlyImport/MonthlyPortfolioImportUseCases.cs`, `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/`, `src/frontend/src/lib/fund-portfolio/funds-table.ts`, `src/frontend/src/components/admin/codal-fetch-panel.tsx`
- Data model: `FundPortfolioReports` (active report per `FundId` + `PeriodEndDate`), `InvestmentFunds`, `FundPortfolioCodalFetchRuns`, `FundPortfolioCodalAttachments` (run items)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the Sapio admin,
I want the automatic «دریافت از کدال» to walk Codal's own portfolio-report list and skip every fund and period already stored,
so that new reports of every fund arrive without re-reading what we have and without tripping Codal's rate limit.

## Business Context

v1.54.0 searches Codal once per registered fund and re-opens every letter's attachments page on every run, so a run with
nothing new still sends 80+ requests and hits Codal's «تأیید کاربر» throttle (BUG-104). It also never sees funds that are
not registered in Sapio, while the owner wants the database to follow Codal.

## Scope

- All-funds runs (button with «همهٔ صندوق‌ها», daily schedule) read `search.codal.ir/api/search/v2/q?LetterType=8`, newest first.
- Skip rule before any request: fund + exact period end already active → skip; correction → fetched once; otherwise fetch and import.
- Stop point per run so the next run reads only newer pages; failed items keep being retried.
- Unknown funds are registered automatically (owner's answer (a), 2026-12-04).
- One-fund runs keep the per-symbol search with the same skip rule.
- Admin UI: «از قبل دریافت شده», folded skip summary, counts, help text.

## Out Of Scope

- Non-portfolio fund letters (NAV, assemblies).
- Editing the identity of auto-registered funds beyond what the fund page already allows.
- Backfilling more than the run's window (`MonthsBack`, max 12).

## Functional Requirements

1. An all-funds run pages `LetterType=8` newest first and stops at the first letter older than the window or than the
   previous stop point.
2. A non-correction letter whose fund(s) already have an active report for the title's period end is recorded as
   `AlreadyStored` and causes no request.
3. A correction letter already handled (a settled row with its `TracingNo` for each of its funds) is skipped; otherwise it is
   fetched and imported with `ReplaceExisting`.
4. An umbrella letter is opened unless all its registered funds are done; settled workbooks are not downloaded.
5. A letter (or workbook) whose fund is unknown registers the fund: symbol from the letter (or the workbook description for
   sub-funds), name from the workbook / Codal company name, linked to the catalog instrument when exactly one fund unit
   (ISIN «IRT…») has that symbol; otherwise registered without an instrument link. Its Codal symbol is the letter's symbol.
6. The run stores its stop point: the newest publish time walked with nothing left to retry, or just before the oldest
   failed letter.
7. Existing bounds stay: pace, throttle cool-down, breaker, 300 files per run, 10-minute budget, block stops the run.

## Data / Schema

- `FundPortfolioCodalFetchRuns`: new nullable `StopPointPublishedAt` (string, Jalali publish time as Codal gives it,
  normalised to Latin digits, max 19) and `PagesRead` (int, default 0). Migration `Change179CodalSkipStored`.
- Run item `Outcome` gains `AlreadyStored` (fits the existing max 32; not settled; not a source failure).
- No change to `FundPortfolioReports` or `InvestmentFunds` columns (auto-registered funds use the existing columns; Codal
  symbol in the existing `CodalSymbol`).

## Acceptance Criteria

- AC-01: An all-funds run reads `LetterType=8` newest first, not one search per fund.
- AC-02: A letter whose fund already has an active report for that period end is skipped with no request to Codal.
- AC-03: A correction is fetched and stored once (new revision); a later run does not fetch it again.
- AC-04: A letter not stored is downloaded and imported; items that failed in an earlier run are retried.
- AC-05: A run with nothing new reads only the list pages newer than the previous run's stop point.
- AC-06: A fund not in Sapio is registered automatically and its report imported.
- AC-07: The funds table shows «از قبل دریافت شده» for skipped funds; the results table folds skipped letters into one line.
- AC-08 (owner, production): a daily run after a full run sends only a few list requests.

## Assumptions

- `LetterType=8` keeps returning only portfolio letters with the same DTO (verified on page 1, 2026-12-04).
- Codal's publish time is monotonic enough for the stop point; letters published within the same minute are all re-checked
  (the skip rule makes re-checking free).
