# Tasks: Fund Import Names Left Without A Symbol (BUG-095)

Status: Gate A: Approved by Kamran on 2026-12-03 (revised design: symbol in parentheses, base-name fallback, no ISIN condition). Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`179-fund-portfolio-answers/changes/unresolved-names`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (179, BUG-092, BUG-093 released; 180 on `develop`).
- [x] Read `user-story.md` and the code listed under References.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Domain

- [x] 1.1 `FundSecurityName.BaseName` and `FundSecurityName.ParenthesizedWords` (requirement 1); `CompactKey` unchanged.
- [x] 1.2 `FundSecurityName.IsCodeSymbol` (only digits) as the one owner of the numeric-symbol rule.

### 2. Matching (Application)

- [x] 2.1 `FundCatalogEntry` gains `CompanyId`. `FundSecurityMatchIndex`: company-linked rows stand for the company name without the ISIN condition; numeric symbols ignored; security key company → issuer → symbol; the parenthesized-symbol step; full name, then base name (requirements 2–4).
- [x] 2.2 `FundLineResolution.ResolveAsync`: saved mapping by full, then base name (through the store, task 3.2).
- [x] 2.3 `FundSecurityMapping` gains `NoListedSymbol`; `FundImportMappingChoice` gains `NoListedSymbol`; `ApplyMappingChoicesAsync` saves it (requirement 6).
- [x] 2.4 `FundImportUnresolvedLine` gains `NoListedSymbolByDefault` (true for `CommodityCertificate`, requirement 7).

### 3. Infrastructure

- [x] 3.1 `EfCoreFundSecurityCatalog`: load every row with `NormalizedCompanyId`; the picker searches the rows of requirement 5 and shows the company name when the instrument name is empty.
- [x] 3.2 `EfCoreFundPortfolioImportStore.GetMappingsAsync`: look up full and base names and return each asked name's mapping (full name wins); `MappingJson` gains `NoListedSymbol`; `ReadMapping` accepts it. The card, the admin «بی‌نماد» counts and the confirm read mappings only through this method.
- [x] 3.3 Feature 180: `EfCoreFundShareInstruments` adds the company's rows without an ISIN (no numeric symbols); `EfCoreFundHoldersQuery` reads mapped names through the same full/base lookup.
- [x] 3.4 API contract: `noListedSymbol` on the confirm choice and `noListedSymbolByDefault` on the preview line; mapper.

### 4. Frontend

- [x] 4.1 `fund-portfolio-admin-page.tsx`: third option «نماد بورسی ندارد» in the choice select; commodity lines start with it.
- [x] 4.2 `import-choices.ts` and `choice-draft.ts`: the new mode in the confirm request and in the kept draft (BUG-093).

### 5. Records

- [x] 5.1 BUG-095 in `specs/bugs.md`; requirement 10 of `specs/179-fund-portfolio-answers/user-story.md` points to this change; the BUG-092 story notes it is replaced.
- [x] 5.2 `specs/backlog.md`: re-resolve lines of stored reports on the server.
- [x] 5.3 `CHANGELOG.md` line under `[Unreleased]` → `### Fixed`.

## Tests

- [x] Unit (Domain): base name and parenthesized words, including an unclosed «(» and «(سهامی عام)».
- [x] Unit (matcher): AC-01, AC-03, AC-04; numeric symbol; rights company «ح. …»; the BUG-092 tests still pass.
- [x] Unit (confirm): «نماد بورسی ندارد» choice saved; commodity default on the preview line.
- [x] Integration (PostgreSQL): saved mapping found by base name (AC-02); no-symbol mapping not counted in «بی‌نماد» (AC-05); Feature 180 counts a line on a row without an ISIN (AC-08).
- [x] Frontend (Vitest): the third option, the commodity default, the confirm payload, the kept draft (AC-06); picker label (AC-07).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` and the failures recorded on clean `develop` in `specs/180-fund-holders-answers/tasks.md`.
- [x] In `src/frontend`: touched files lint and type-check clean; the admin page and card tests pass; `npm run build` green.
- [~] Acceptance criteria AC-01 – AC-08 checked; AC-09 by the owner after release.
- [x] Reference docs and `CHANGELOG.md` updated.
- [x] No schema change (`has-pending-model-changes` clean for both contexts).

## Verification Notes (2026-12-03)

- Full `dotnet test` (Release, PostgreSQL test database): architecture 41/41. Unit 6025/6031: `Feature141DeveloperUatAuthorization` ×2 (baseline), and `TelegramAssistantResponseRenderer089`, `TelegramFinancialStatementRecognizer143`, `TelegramChannelMonthlyReportHandler`, `TsetmcMarketWatch177Worker`, which failed only under the full parallel run and pass when run alone (59/59). Integration 1421 passed, 119 skipped, 4 failed — `SymbolSnapshot156PostgreSqlTests.EligibleTickers`, `QuarterlyFinancialReports144PostgreSqlTests` ×2, `MonthlyStructuredQueryPostgreSqlTests.CompiledMonthly`, all recorded on clean `develop` in `specs/180-fund-holders-answers/tasks.md`.
- New tests: `FundSecurityMatch095Tests` (unit), `FundPortfolioImportUseCases179Tests` and `FundPortfolioCard179Tests` (no listed symbol), `FundPortfolioImport179PostgreSqlTests.BUG095_…` (AC-02, AC-05), `FundHolders180PostgreSqlTests.BUG095_…` (AC-07, AC-08); Vitest admin page and draft (AC-06).
- Frontend: touched files lint clean, no type error in them (37 known errors elsewhere), 15/15 admin and draft tests, `npm run build` green.
- `has-pending-model-changes`: no change for `FinancialProviderDbContext` and `FinancialIngestionDbContext`.
- Grouping refined while testing (requirement 4 as written): a row with neither a company nor an «IRO» ISIN joins the one security that has its symbol, so two companies with one symbol stay two (AC-04).
