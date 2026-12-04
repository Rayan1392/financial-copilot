# Tasks: codal-fetch-skip-stored

Status: Gate B: Approved by Kamran on 2026-12-04 (decision card «تأیید Gate B»)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch-skip-stored` — design in [design-proposal.md](design-proposal.md), scope
and acceptance criteria in [user-story.md](user-story.md).

## Implementation Tasks

- [x] 1. Application — rule: `CodalLetterSkipPolicy` (pure): decides Skip(AlreadyStored) / Fetch / FetchCorrection for a
  letter from the funds under its Codal symbol, their active period ends and the settled `(TracingNo, FundId)` pairs.
  Unit tests for every branch (single fund, umbrella, correction handled / not handled, unknown fund).
- [x] 2. Application — ports: `ICodalFundDisclosureSource.ListPortfolioLettersAsync(page)`; `ICodalFetchStore`
  `GetActivePeriodsAsync(fundIds, periodEnds)`, `GetSettledLetterFundsAsync(tracingNos)`, `GetStopPointAsync()`,
  `SetStopPointAsync(runId, …)`, `MarkPagesReadAsync`; outcome `AlreadyStored`.
- [x] 3. Application — auto-registration: `FundImportConfirmRequest` gets an optional `CodalNewFund(Symbol, Name, CodalSymbol)`;
  `ResolveFundAsync` links the catalog fund unit when exactly one matches the symbol, else registers without an instrument;
  refuses a symbol already taken (then the run uses that fund). Tests.
- [x] 4. Application — runner: all-funds path pages the list (window + stop point), applies the policy per letter before
  any request, imports or registers, keeps BUG-104 handling (failure rows, breaker, block, cap, budget), computes and
  saves the stop point; one-fund path keeps the per-symbol search with the same policy. Tests with fakes (AC-01–AC-06).
- [x] 5. Infrastructure: list request in `CodalFundDisclosureClient` (JSON, same pace and throttle cool-down; Persian digits
  normalised); EF queries in `EfCoreCodalFetchStore`; migration `Change179CodalSkipStored` (`StopPointPublishedAt`,
  `PagesRead`); recorded, sanitised `LetterType=8` fixture and parser test.
- [x] 6. API: run view exposes `pagesRead`; help text constant. No new endpoint.
- [x] 7. Frontend: `codalStates` handles list runs (`AlreadyStored` → «از قبل دریافت شده»; fund with rows → done; no ordinal
  symbol order for all-funds runs); results table folds `AlreadyStored` rows into one line; status line with pages/
  letters/files/skipped; help text under «دریافت از کدال». Vitest.
- [x] 8. Docs: `CHANGELOG.md` `[Unreleased]` (Persian), `docs/fund-portfolio-source-policy.md` (list source, request
  budget, auto-registration), memory of the decision.
- [x] 9. Verify and PR: `dotnet build -c Release` (0 warnings), unit tests `Codal*`/`Fund*`, architecture tests, admin
  Vitest, `tsc` (baseline only); PR to `develop`.

## Verification (2026-12-04)

- `dotnet build src/backend/FinancialCopilot.sln -c Release`: 0 warnings, 0 errors; integration test project builds.
- Unit tests: 6,504 run, 4 failures, the same 4 that fail on clean `develop` in this container (2
  `Feature141DeveloperUatAuthorizationTests`, 2 `TelegramAssistantResponseRenderer089Tests`); all `Codal*`/`Fund*` green.
- Architecture tests: 45 green.
- Migration `Change179CodalSkipStored` applied to a local PostgreSQL 16; the stop point, progress and history queries were run
  against it (scratch check, not committed). History query also covered by a SQLite unit test.
- Vitest `components/admin` + `lib/fund-portfolio`: 135 green; `tsc` 37 errors before and after (baseline), none in touched
  files; eslint clean on touched files.
- Deviation from the plan: API needed no change (it returns the run record, so `pagesRead` is serialized as is);
  `MaxListPages` (default 500) is an option with a default, not added to `appsettings.json`.

## Definition of Done

- [x] Build green, no new warnings.
- [x] Unit + architecture tests green, no failure outside `specs/test-baseline.md`.
- [x] Vitest green; `tsc` only baseline errors.
- [x] AC-01 to AC-07 covered by tests.
- [ ] AC-08 by the owner in production.
- [ ] Deploy note: migration `Change179CodalSkipStored` runs on API start; first all-funds run registers many funds and
  takes several daily runs (cap 300 files).
