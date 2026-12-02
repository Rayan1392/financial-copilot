# Tasks: Fund Portfolio Answers

Status: Gate B: Approved by Kamran on 2026-12-02

## Feature Folder

`179-fund-portfolio-answers`

This plan covers slices 1 (import) and 2 (card). Slice 3 (follow-up questions) gets its own plan and Gate B after slice 2 is reviewed.

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On`: none to be finished first (the reused tables of 100/102 exist in the database).
- [x] Read `user-story.md`, `design-proposal.md` and the specs and code it lists.
- [x] Open questions OQ-305 – OQ-312: answered, or accepted as the stated assumptions by the Gate B approval.
- [x] Check `git status` for another session's uncommitted `FinancialProviderDbContext` migration before task 1.1; if one exists, coordinate first.

## Implementation Tasks

### 0. Fixture and baseline

- [x] 0.1 Copy `docs/1405-08 پرتفوی آبان اهرم.xlsx` to `tests/FinancialCopilot.UnitTests/Fixtures/FundPortfolio/ahrom-1405-08.xlsx` (ASCII name) and leave the `docs/` copy untracked (OQ-311).
- [x] 0.2 Write the expected figures of the fixture as test data: the AC-01/AC-02 counts, the totals, and five sample rows (فملی, میدکو, صنعتی مینو, the silver call, پتروشیمی پردیس).
- [x] 0.3 Run the backend unit tests once and note any failure outside `specs/test-baseline.md` before changing code.

### 1. Database (FinancialProviderDbContext)

- [x] 1.1 Migration `FixFundPortfolioAnalyticsTables`. It creates `FundPortfolioAnalyticsSnapshots` and `FundPortfolioSignals`, which are already in the model (BUG-067), with a Designer file. Leave the eight attribute-less 2026-08-01 files untouched and note this in BUG-067.
- [x] 1.2 Add the `InvestmentFunds` columns: `TradingInstrumentId`, `OfficialName`, `AliasesJson`. Add the filtered unique index on `FundSymbol`.
- [x] 1.3 Add the `FundPortfolioReports` columns: `TotalAssetsAmount`, `TotalAssetsSource`, `IsActive`, `ImportedByActorId`. Add the filtered unique index (`FundId`, `PeriodEndDate`) where `IsActive`.
- [x] 1.4 Add the new tables `FundPortfolioWorkbookFiles` and `FundPortfolioImportPreviews`, with their configurations.
- [x] 1.5 Append `Option` and `FixedIncomeSecurity` to `FundEquitySecurityType`, with existing values unchanged.
- [x] 1.6 Generate migration `AddFundPortfolioAnswers`. Check the generated SQL. Run `has-pending-model-changes` (expect none) and apply it to the local database.

### 2. Domain (FinancialCopilot.Domain/Financial/FundPortfolio)

- [x] 2.1 `FundHoldingChange`: the classification rule from requirement 19 (`NewEntry`, `FullExit`, `Increase`, `Decrease`, `Unchanged`, `BonusShares`) and the row reconciliation (beginning + purchased − sold − ending). It is a pure function with no I/O.
- [x] 2.2 `FundSecurityName`: a value object with the normalization rule of requirement 10. It is the one owner of that rule; the parser, the mapping store and the matcher all use it.
- [x] 2.3 `FundInstrumentKind`: the rule of requirement 4, applied to a name and its section. (Named `FundInstrumentKindRule`; certificates in the equity sheet get `CommodityCertificate`, see Deviations.)
- [x] 2.4 `FundAlias`: a value object that normalizes an alias and validates it (1–40 characters, no digits only).

### 3. Parser profile v2 (Infrastructure/Financial/FundPortfolio/MonthlyDisclosure)

- [x] 3.1 Extract the safe cell reader of `XlsxFundPortfolioWorkbookParser` (zip limits, shared strings, cached values, error cells, formula text) into an internal `XlsxCellReader`. The v1 parser keeps its behavior (its existing tests stay green). (Named `XlsxWorkbookPackage`.)
- [x] 3.2 `MonthlyDisclosureWorkbookReader`: cover and period (requirement 2), sheet detection by header content (sheet names are only hints), and the equity block layout from the date row and the block titles (requirement 3).
- [x] 3.3 Section readers: equity (shares, rights, options), fund units, fixed income, deposits. Each returns lines with source addresses, plus the section total row.
- [x] 3.4 Total assets (requirement 5), Excel errors as missing (requirement 6), and the preview checks and warnings (requirements 7–8) as issues with codes.
- [x] 3.5 Application port `IFundMonthlyDisclosureReader` returning a plain `FundMonthlyDisclosure` contract. Infrastructure implements it.

### 4. Import use cases (Application/FinancialData/FundPortfolio/MonthlyImport)

- [x] 4.1 Ports:
  - `IFundSecurityCatalog`: search and match against `TradingInstruments`/`Companies` in `FinancialIngestionDbContext`, read only.
  - `IFundPortfolioImportStore`: previews, files, funds, reports, lines and mappings in `FinancialProviderDbContext`.
  - The clock.
- [x] 4.2 `PreviewFundPortfolioImportUseCase`:
  - store the file by hash;
  - parse it;
  - match the fund and the securities, using saved mappings first;
  - run the previous-month check;
  - return the preview;
  - delete expired previews and orphan files (requirement 13).
- [x] 4.3 `ConfirmFundPortfolioImportUseCase`:
  - re-parse the stored file;
  - apply the admin's fund choice and mappings;
  - outcomes `Imported`, `AlreadyImported`, `Replaced`, and conflict when the month exists and replace is not asked;
  - one transaction;
  - an audit row in `FundPortfolioReportStatusHistory`;
  - invalidate the fund alias cache.
- [x] 4.4 `ListFundsUseCase`, `GetFundAdminDetailUseCase`, `UpdateFundIdentityUseCase` (alias unique across funds), `SearchFundPortfolioInstrumentsUseCase` (kind `fund` = ISIN `IRT…`, kind `security` = others; at most 20).
- [x] 4.5 Infrastructure adapters for the ports, and their DI registration in `ServiceCollectionExtensions`. The v1 upload path and its worker are left as they are.

### 5. Admin API and pages

- [x] 5.1 `FundPortfolioImportController` and `FundAdminController` with the routes of the API table:
  - policy `DataAdmin`, with the existing admin rate limit;
  - multipart limit 10 MB;
  - 409 on a month conflict;
  - problem details with a stable code for every refusal.
- [x] 5.2 Frontend client functions and types in `src/frontend/src/integrations/financial-copilot/data-admin-client.ts` (or a new `fund-portfolio-admin-client.ts` beside it).
- [x] 5.3 Route `/admin/fund-portfolio`: the funds list and the import panel (file drop, three-step indicator, preview, unresolved-name table with instrument picker, confirm, replace confirmation).
- [x] 5.4 Route `/admin/fund-portfolio/$fundId`: fund identity edit (symbol picker, official name, aliases) and the reports table.
- [x] 5.5 Link to the new page from `/admin/data-management/fund-reports` and from the admin data-management overview. (One «پرتفوی صندوق‌ها» item in the data-management menu, which both pages show.)

**Checkpoint A (slice 1):** the owner imports the Ahrom workbook and a second fund's workbook on a local or staging build and checks AC-01 – AC-09. Then slice 2 starts.

### 6. Card read model and capability (slice 2)

- [x] 6.1 `GetFundPortfolioCardUseCase(fundId, periodEnd?)`: reads the active report, the previous active report and the months on file, and builds the payload of requirement 18 with the domain rule of 2.1. Amounts stay in rial in the contract; the presentation layer converts them.
- [x] 6.2 `IFundAliasCatalog`: funds with an active report and their aliases (symbol, official name, aliases), cached for 5 minutes and invalidated by confirm.
- [x] 6.3 `FundPortfolioIntentRules` (requirements 16–17), in `Application/AI/Orchestration/FundPortfolio/`, reusing `OptionComparisonIntentRules.Tokens` and `PersianRequestWords`. They include the option exclusions.
- [x] 6.4 `FundPortfolioCapabilityExecutor`, `FundPortfolioTextComposer` (requirements 21–22) and `FundPortfolioBillingPolicy` (one credit, `FundPortfolioAnswered`).
- [x] 6.5 Register the capability:
  - definition and route in `ConversationalCapabilityContracts.cs` (code `fund_portfolio`, source `fund_monthly_portfolio_reports`);
  - availability and reason in `ChatCapabilityAvailability.cs` (switch `FundPortfolioAnswers:Enabled`, default false in `appsettings.json`);
  - early interpretation in `ConversationTaskStateContracts.cs`, after the option rules and before the symbol snapshot;
  - executor DI in `CyclicalWavesV2ServiceCollectionExtensions.cs`, as the option executor is.
- [x] 6.6 Payload transport, following the `optionComparison` path:
  - `ConversationContracts.cs`, `AiFacadeContracts.cs`, `AiFacadeHttpMapper.cs`;
  - workflow messages, `MessagePersistenceFunction.cs`;
  - billing in `AiFacadeBillingHook.cs`;
  - text in `TelegramAssistantResponseRenderer.cs`. (No change needed: Telegram sends the composed text answer by the default path; AC-16 is the owner's check.)
- [x] 6.7 Endpoint `GET api/v1/funds/{fundId}/portfolio?periodEnd=` for the free month switch. It requires a signed-in user and charges nothing. (Route is `api/ai/v1/funds/{fundId}/portfolio` under the AI facade policy; 503 while the switch is off. See Deviations.)

### 7. Card frontend and docs (slice 2)

- [x] 7.1 `src/frontend/src/lib/chat/fund-portfolio.ts`: payload types, mapping, and amounts converted to «میلیارد تومان» with Persian digits.
- [x] 7.2 `FundPortfolioCard` in `src/frontend/src/components/app/fund-portfolio-card.tsx`:
  - the sections of the UI part of the story, with counters as filters, «نمایش همهٔ N نماد», and a month switch through 6.7;
  - image share through `AnswerPictureContext`;
  - no imports of server functions in the card (lesson of change 168).
- [x] 7.3 Wire the card into `assistant-block-mapper.ts`, `message-list.tsx` and `use-capability-availability.ts`.
- [x] 7.4 Docs:
  - `docs/domain-glossary.md`: monthly portfolio disclosure, fund alias, new entry, full exit, bonus shares;
  - `specs/README.md`: the index entry and the superseded parts (OQ-305);
  - BUG-067 marked fixed in `specs/bugs.md`;
  - a `CHANGELOG.md` line under `[Unreleased]`.

## Tests

- [x] T1 Domain: classification for each case, including bonus shares and the zero-to-zero row; reconciliation; name normalization (ي/ك, ZWNJ, trailing spaces, «.»); instrument kind; alias validation.
- [x] T2 Parser on the fixture: AC-01 and AC-02 figures; total assets by formula denominator; option and right rows; section totals; deposits; the fixed-income row.
- [x] T3 Parser on crafted workbooks: Excel errors not stored as zero; mixed weight denominators fall back to value ÷ weight; a missing equity header blocks the confirm; positive sale quantities give the same result as negative ones.
- [x] T4 Use cases with fakes: preview with saved mappings; confirm outcomes `Imported` / `AlreadyImported` / `Replaced` / conflict; mapping reuse (AC-06); previous-month check (AC-07); expired-preview cleanup.
- [x] T5 Integration (PostgreSQL), on the routes of the API table:
  - the migration applies;
  - confirm is one transaction, and a failure leaves nothing behind;
  - the unique index on the active month holds;
  - every admin route answers 403 for a non-admin.
- [x] T6 Capability:
  - the matching table of AC-10, including the option exclusions;
  - month selection;
  - no-data texts;
  - billing of one credit with rows and none without;
  - switch off gives no match;
  - the existing routing tests of option, snapshot and gauge stay green.
- [x] T7 Frontend (Vitest):
  - admin preview states (ok, warnings, unresolved, conflict);
  - card states (one month, several months, unresolved lines, filters, show all);
  - the 360 px layout test as in change 168.
- [x] T8 Architecture tests: Domain and Application have no reference to EF Core or ASP.NET for the new code.

## Definition Of Done

Slices 1 and 2:

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`, and the integration suite compared with a clean HEAD run. (The Feature 179 PostgreSQL tests ran against a local database.)
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports no pending changes.
- [x] In `src/frontend`, these are green: `npm run lint`, `npm run test`, `npm run build`. `npm run typecheck` adds no error. (Lint clean on the touched files; `npm run test` fails only in files that fail on develop too or time out under full-suite load and pass alone; typecheck 37 errors, as on develop.)
- [~] Acceptance criteria AC-01 – AC-16 checked. AC-09, AC-14 (device) and AC-16 (Telegram) are confirmed by the owner. (Automated checks done; Checkpoint A, AC-08 keyboard/360 px, AC-14 device and AC-16 Telegram wait for the owner.)
- [x] Reference docs updated (task 7.4).
- [x] Switches named for release: `FundPortfolioAnswers:Enabled`; the admin pages need no switch.
- [x] New questions → `specs/open-questions.md`; deferred work (slice 3, starter card, cross-fund views, income sheets) → `specs/backlog.md`; defects → `specs/bugs.md`.
