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
- [ ] Check `git status` first. Several planned files carry uncommitted work of Features 175 and 177
  (`ServiceCollectionExtensions.cs`, both `appsettings.json`, `docker-compose.yml`, `.env.example`, `docs/domain-glossary.md`,
  `README.md`): edit only the lines of this change.

## Implementation Tasks

Paths are under `src/backend/` unless stated.

### 1. Rule (Application, test first)

- [ ] 1.1 New `FinancialCopilot.Application/FinancialData/Ingestion/ShareBasisContracts.cs`: `IssuedShareCount`,
  `IIssuedShareCountReader`, `MarketShareBasisConfiguration(Enabled, ShareNominalValueRials)`, `IMarketShareBasisObserver`.
- [ ] 1.2 `QuarterlyFinancialReportsContracts.cs`: optional market fields at the end of `QuarterlyComparableEvidence`; optional
  `ShareBasisNoteFa` at the end of `QuarterlyFinancialReportTableResult`.
- [ ] 1.3 `QuarterlyFinancialReportsNormalizer.cs`: optional last parameter with the market count and nominal value; choose the basis
  by requirement 2; set row 153, EPS, evidence, cell policy and note.
- [ ] 1.4 `QuarterlyFinancialReportsQueryUseCase`: optional constructor dependencies (reader, configuration, observer), so existing
  construction keeps compiling; read only when enabled and `EndingPeriod` is null; report an applied basis to the observer.

### 2. Adapter and composition (Infrastructure)

- [ ] 2.1 New `FinancialCopilot.Infrastructure/Financial/Ingestion/EfCoreIssuedShareCountReader.cs` (requirements 5 and 6).
- [ ] 2.2 New logging observer beside it (requirement 12); Application has no logging dependency.
- [ ] 2.3 `ServiceCollectionExtensions.cs`: bind and validate the settings on start; register the reader only when enabled.

### 3. Presentation

- [ ] 3.1 `NadpcoApi/FinancialStatementTableServices.cs`, `RenderQuarterly`: show the note; per-quarter basis lines name the market
  count when it is the basis. Output unchanged otherwise.
- [ ] 3.2 `src/frontend/src/lib/chat.functions.ts`: the new optional fields.
- [ ] 3.3 `src/frontend/src/components/app/quarterly-financial-table.tsx`: a `shareBasisNote` on the model, filled from the typed
  result and by the text parser (which keeps this line out of `provenanceNotes`); a visible line under the table.
- [ ] 3.4 `components/mobile/answers/quarterly-report-mobile.tsx`: the same visible line.
- [ ] 3.5 `components/app/quarterly-financial-table-image.ts`: draw the note, wrapped, above the footer; height unchanged without it.

### 4. Configuration and documents

- [ ] 4.1 API and Worker `appsettings.json`: the two settings under `QuarterlyFinancialReports`.
- [ ] 4.2 `docker-compose.yml`, `application-environment`: `QuarterlyFinancialReports__MarketShareBasis__Enabled`
  (`${QUARTERLY_MARKET_SHARE_BASIS_ENABLED:-false}`) and `QuarterlyFinancialReports__ShareNominalValueRials`
  (`${SHARE_NOMINAL_VALUE_RIALS:-1000}`); the same names in `.env.example`.
- [ ] 4.3 New `docs/sql-queries/144-market-share-basis-coverage.sql` (read only): companies with a matched share count, and those
  whose count is larger than the latest item 153. Run it against a local database to prove it is valid.
- [ ] 4.4 `docs/domain-glossary.md` («Registered capital»: calculated for the note from total shares and the configured nominal value,
  not stored; new term «Comparable EPS share basis»); `README.md` setting description.
- [ ] 4.5 `CHANGELOG.md` `[Unreleased]`: one Persian line.

## Tests

- [ ] New `tests/FinancialCopilot.UnitTests/QuarterlyShareBasis144Tests.cs`: AC-02, AC-03, AC-04, AC-06, a failed numerator in one
  column, banking template; use case: switch off and `EndingPeriod` make no read.
- [ ] New reader tests (same in-memory context style as `QuarterlyFinancialReports144ResolutionTests`): AC-05, including error and
  timeout.
- [ ] Text answer test for the note and basis lines; composition test for AC-08 and the switch-off registration.
- [ ] Vitest: note for general and banking typed results and for parsed text, absent without the field, visible on web and mobile,
  drawn on the picture.
- [ ] Existing Feature 144, Symbol Snapshot and architecture tests, unchanged.

## Order And Rollout

1. Groups 1 → 2 → 3 → 4. Group 1 is verifiable alone by unit tests.
2. Release with the switch off (needs the owner's separate go-ahead).
3. Owner: `TotalSharesEnabled` on, 177 AC-10, then the coverage query (AC-09).
4. Owner: `QUARTERLY_MARKET_SHARE_BASIS_ENABLED=true`, recreate `api` and `worker`, then AC-10.
5. Rollback: set it to `false` and recreate. No data to repair.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no unit or architecture failure outside
  `specs/test-baseline.md`; integration results compared with a clean `HEAD`.
- [ ] No migration: `has-pending-model-changes` is not affected by this change.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [ ] AC-01 to AC-08 checked; AC-09 and AC-10 stay with the owner.
- [ ] Documents of group 4 updated.
- [ ] New questions → `specs/open-questions.md`; defects → `specs/bugs.md`.
