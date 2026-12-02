# Tasks: market share count as the comparable EPS basis

Status: Gate B: Approved by Kamran on 2026-12-01

Approved with option B of OQ-285 (note always visible and on the shared picture).

## Feature Folder

`144-quarterly-financial-reports-table/changes/market-share-count-eps-basis`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 177 slice 1 is committed (`edce5ab9`).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question blocks this spec (OQ-283 limits coverage only).
- [x] Check `git status` first. Several planned files carry uncommitted work of Features 175 and 177
  (`ServiceCollectionExtensions.cs`, both `appsettings.json`, `docker-compose.yml`, `.env.example`, `docs/domain-glossary.md`,
  `README.md`): edit only the lines of this change.

## Implementation Tasks

Paths are under `src/backend/` unless stated.

### 1. Rule (Application, test first)

- [x] 1.1 New `FinancialCopilot.Application/FinancialData/Ingestion/ShareBasisContracts.cs`: `IssuedShareCount`,
  `IIssuedShareCountReader`, `MarketShareBasisConfiguration(Enabled, ShareNominalValueRials)`, `IMarketShareBasisObserver`.
- [x] 1.2 `QuarterlyFinancialReportsContracts.cs`: optional market fields at the end of `QuarterlyComparableEvidence`; optional
  `ShareBasisNoteFa` at the end of `QuarterlyFinancialReportTableResult`.
- [x] 1.3 `QuarterlyFinancialReportsNormalizer.cs`: optional last parameter with the market count and nominal value; choose the basis
  by requirement 2; set row 153, EPS, evidence, cell policy and note.
- [x] 1.4 `QuarterlyFinancialReportsQueryUseCase`: optional constructor dependencies (reader, configuration, observer), so existing
  construction keeps compiling; read only when enabled and `EndingPeriod` is null; report an applied basis to the observer.

### 2. Adapter and composition (Infrastructure)

- [x] 2.1 New `FinancialCopilot.Infrastructure/Financial/Ingestion/EfCoreIssuedShareCountReader.cs` (requirements 5 and 6).
- [x] 2.2 New logging observer beside it (requirement 12); Application has no logging dependency.
- [x] 2.3 `ServiceCollectionExtensions.cs`: bind and validate the settings on start; register the reader only when enabled.

### 3. Presentation

- [x] 3.1 `NadpcoApi/FinancialStatementTableServices.cs`, `RenderQuarterly`: show the note; per-quarter basis lines name the market
  count when it is the basis. Output unchanged otherwise.
- [x] 3.2 `src/frontend/src/lib/chat.functions.ts`: the new optional fields.
- [x] 3.3 `src/frontend/src/components/app/quarterly-financial-table.tsx`: a `shareBasisNote` on the model, filled from the typed
  result and by the text parser (which keeps this line out of `provenanceNotes`); a visible line under the table.
- [x] 3.4 `components/mobile/answers/quarterly-report-mobile.tsx`: the same visible line.
- [x] 3.5 `components/app/quarterly-financial-table-image.ts`: draw the note, wrapped, above the footer; height unchanged without it.

### 4. Configuration and documents

- [x] 4.1 API and Worker `appsettings.json`: the two settings under `QuarterlyFinancialReports`.
- [x] 4.2 `docker-compose.yml`, `application-environment`: `QuarterlyFinancialReports__MarketShareBasis__Enabled`
  (`${QUARTERLY_MARKET_SHARE_BASIS_ENABLED:-false}`) and `QuarterlyFinancialReports__ShareNominalValueRials`
  (`${SHARE_NOMINAL_VALUE_RIALS:-1000}`); the same names in `.env.example`.
- [x] 4.3 New `docs/sql-queries/144-market-share-basis-coverage.sql` (read only): companies with a matched share count, and those
  whose count is larger than the latest item 153. Run it against a local database to prove it is valid.
- [x] 4.4 `docs/domain-glossary.md` («Registered capital»: calculated for the note from total shares and the configured nominal value,
  not stored; new term «Comparable EPS share basis»); `README.md` setting description.
- [x] 4.5 `CHANGELOG.md` `[Unreleased]`: one Persian line.

## Tests

- [x] New `tests/FinancialCopilot.UnitTests/QuarterlyShareBasis144Tests.cs`: AC-02, AC-03, AC-04, AC-06, a failed numerator in one
  column, banking template; use case: switch off and `EndingPeriod` make no read.
- [x] New reader tests (same in-memory context style as `QuarterlyFinancialReports144ResolutionTests`): AC-05, including error and
  timeout.
- [x] Text answer test for the note and basis lines; composition test for AC-08 and the switch-off registration.
- [x] Vitest: note for general and banking typed results and for parsed text, absent without the field, visible on web and mobile,
  drawn on the picture.
- [x] Existing Feature 144, Symbol Snapshot and architecture tests, unchanged.

## Order And Rollout

1. Groups 1 → 2 → 3 → 4. Group 1 is verifiable alone by unit tests.
2. Release with the switch off (needs the owner's separate go-ahead).
3. Owner: `TotalSharesEnabled` on, 177 AC-10, then the coverage query (AC-09).
4. Owner: `QUARTERLY_MARKET_SHARE_BASIS_ENABLED=true`, recreate `api` and `worker`, then AC-10.
5. Rollback: set it to `false` and recreate. No data to repair.

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` on a clean worktree of `fa263131` (2026-12-01): build 0
  warnings; architecture 41 of 41; unit 5,559, 30 failed, two not seen in earlier runs of the day and green when run alone, and
  BUG-050 as before. Full integration 1,473: 1,142 passed, 172 failed, 159 skipped. Against the run of the v1.45.1 code (165 failed)
  no failing test is new to the day's runs; of the 131 that fail in both, every first error line is the same. Nine fail here and not there:
  eight of `AdminDataOperationsEndpointTests` (each green in its own run; in a joint re-run 5 of the 10 messages read were 429, the
  rate limit, the rest not confirmed) and the unstable
  test of BUG-074. Partial, because `specs/test-baseline.md` has no integration list. This change adds no integration test.
- [x] No migration: `has-pending-model-changes` is not affected by this change.
- [x] In `src/frontend`: build green; typecheck adds no error (37, as the baseline); lint of the touched files is not worse than before
  (these three from the implementing session); full `npm run test` on `fa263131` (2026-12-01): 1,030 passed, 6 files failed (3 browser files that cannot load, 3 tests), the same
  6 files as on the code before this change.
- [~] AC-01 to AC-08 checked except the second half of AC-04 (unreachable without `EndingPeriod`, guarded in code); AC-09 and AC-10 stay with the owner.
- [x] Documents of group 4 updated.
- [x] OQ-283 (open), OQ-284 and OQ-285 (answered) recorded; the failing prompt test above is BUG-050, already recorded.
