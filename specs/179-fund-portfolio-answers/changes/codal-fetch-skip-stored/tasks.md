# Tasks: codal-fetch-skip-stored

Status: Gate B: Proposed — not approved

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch-skip-stored` — design in [design-proposal.md](design-proposal.md), scope
and acceptance criteria in [user-story.md](user-story.md).

## Implementation Tasks

- [ ] 1. Application — rule: `CodalLetterSkipPolicy` (pure): decides Skip(AlreadyStored) / Fetch / FetchCorrection for a
  letter from the funds under its Codal symbol, their active period ends and the settled `(TracingNo, FundId)` pairs.
  Unit tests for every branch (single fund, umbrella, correction handled / not handled, unknown fund).
- [ ] 2. Application — ports: `ICodalFundDisclosureSource.ListPortfolioLettersAsync(page)`; `ICodalFetchStore`
  `GetActivePeriodsAsync(fundIds, periodEnds)`, `GetSettledLetterFundsAsync(tracingNos)`, `GetStopPointAsync()`,
  `SetStopPointAsync(runId, …)`, `MarkPagesReadAsync`; outcome `AlreadyStored`.
- [ ] 3. Application — auto-registration: `FundImportConfirmRequest` gets an optional `CodalNewFund(Symbol, Name, CodalSymbol)`;
  `ResolveFundAsync` links the catalog fund unit when exactly one matches the symbol, else registers without an instrument;
  refuses a symbol already taken (then the run uses that fund). Tests.
- [ ] 4. Application — runner: all-funds path pages the list (window + stop point), applies the policy per letter before
  any request, imports or registers, keeps BUG-104 handling (failure rows, breaker, block, cap, budget), computes and
  saves the stop point; one-fund path keeps the per-symbol search with the same policy. Tests with fakes (AC-01–AC-06).
- [ ] 5. Infrastructure: list request in `CodalFundDisclosureClient` (JSON, same pace and throttle cool-down; Persian digits
  normalised); EF queries in `EfCoreCodalFetchStore`; migration `Change179CodalSkipStored` (`StopPointPublishedAt`,
  `PagesRead`); recorded, sanitised `LetterType=8` fixture and parser test.
- [ ] 6. API: run view exposes `pagesRead`; help text constant. No new endpoint.
- [ ] 7. Frontend: `codalStates` handles list runs (`AlreadyStored` → «از قبل دریافت شده»; fund with rows → done; no ordinal
  symbol order for all-funds runs); results table folds `AlreadyStored` rows into one line; status line with pages/
  letters/files/skipped; help text under «دریافت از کدال». Vitest.
- [ ] 8. Docs: `CHANGELOG.md` `[Unreleased]` (Persian), `docs/fund-portfolio-source-policy.md` (list source, request
  budget, auto-registration), memory of the decision.
- [ ] 9. Verify and PR: `dotnet build -c Release` (0 warnings), unit tests `Codal*`/`Fund*`, architecture tests, admin
  Vitest, `tsc` (baseline only); PR to `develop`.

## Definition of Done

- [ ] Build green, no new warnings.
- [ ] Unit + architecture tests green, no failure outside `specs/test-baseline.md`.
- [ ] Vitest green; `tsc` only baseline errors.
- [ ] AC-01 to AC-07 covered by tests; AC-08 by the owner in production.
- [ ] Deploy note: migration `Change179CodalSkipStored` runs on API start; first all-funds run registers many funds and
  takes several daily runs (cap 300 files).
