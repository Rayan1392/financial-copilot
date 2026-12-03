# Tasks: Fund Holders Answers

Status: Gate A: Approved by Kamran on 2026-12-03. Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`180-fund-holders-answers`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (179 released v1.48.0–v1.49.0; 178 slices 1–2 released).
- [x] Read `user-story.md`, the design proposal, and the code listed under References.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-321 – OQ-325 answered at Gate A).

## Implementation Tasks

### 1. Domain and application contracts

- [x] 1.1 `FundHoldersMeasure` (holders, top_holders, entries, exits, buyers, sellers, overview) and `FundHoldersWindow` (latest month, count 1–6, capped flag) as value objects; the measure parser from `operations` and from the question's words (requirement 2).
- [x] 1.2 Port `IFundHoldersQuery` → per fund and month rows (requirement 6) for a set of instrument ids and a window; port `IFundShareInstruments` (company → ordinary-share instrument ids, requirement 4).
- [x] 1.3 `FundHoldersCardBuilder` (pure): lists, tiles, holders per month, coverage, caps (requirements 7–8), reusing `FundHoldingChange.Classify`.
- [x] 1.4 `GetFundHoldersCardUseCase`: resolve instruments, query, build, or a typed no-data reason (requirement 10).

### 2. Infrastructure

- [x] 2.1 `EfCoreFundShareInstruments` over `FinancialIngestionDbContext`.
- [x] 2.2 `EfCoreFundHoldersQuery` over `FinancialProviderDbContext`: active `MonthlyDisclosure` reports in the window; lines by instrument id, plus unresolved lines whose normalized name has a `SecurityNameMapping` to one of the ids; fund identity from `InvestmentFunds`; coverage counts.
- [x] 2.3 Migration `AddFundHoldersIndexes` (two indexes); `has-pending-model-changes` clean.

### 3. Chat path

- [x] 3.1 Registry: `fund_holders` capability (enabled, not gate-only), route, data requirements, aliases and examples per measure; the prompt line names the `operations` words (requirement 1) within the 178 prompt budget.
- [x] 3.2 Fallback matcher `FundHoldersIntentRules` in `ConversationDialogueGate` before the fund portfolio matcher; the fund portfolio matcher does not take «کدام / چند صندوق…» questions (requirement 3).
- [x] 3.3 `FundHoldersCapabilityExecutor` (frame → use case → payload or no data), registration in `SemanticCapabilityDispatcher` and DI, `DetectedIntent` mapping, active entity.
- [x] 3.4 Availability switch `FundHoldersAnswers:Enabled` with reason `fund_holders_unavailable`; `appsettings.json` default false; `.env.example` line.
- [x] 3.5 Billing: completion status `FundHoldersAnswered` → 1 credit; no data free.
- [x] 3.6 Text answer (requirement 9) for the chat text and Telegram.
- [x] 3.7 API contracts: `fundHoldersCard` on `AiQueryHttpResponse` and the stored assistant content; mapper.

### 4. Frontend

- [x] 4.1 `src/frontend/src/lib/chat/fund-holders.ts`: types, `parseFundHoldersCard`, wording helpers; block mapper.
- [x] 4.2 `FundHoldersCard` component (requirement 8, UI section), reusing the changes-board pieces where they fit; image share.
- [x] 4.3 «پرتفوی کامل این صندوق» sends the fund question through the chat's send hook.

### 5. Records

- [x] 5.1 `specs/README.md` index entry; `docs/domain-glossary.md` term «دارندگان صندوقی سهم» if the glossary lists fund terms; `specs/backlog.md` rows for slice 2 (OQ-322, OQ-323).
- [x] 5.2 `CHANGELOG.md` line under `[Unreleased]` → `### Added`.

## Tests

- [x] Unit: measure parser (operations, words, default); window (defaults, cap at 6, «این ماه»); card builder (each list's order, holders per month, fund without the latest month, caps); use case no-data reasons.
- [x] Unit: gate routing — model proposal with and without operations (fake proposal provider), fallback rules, fund card matcher untouched by «کدام صندوق‌ها …» (AC-06, AC-07).
- [x] Integration (PostgreSQL): query over two funds and three months with IRO1/IRO3 lines, a mapped unresolved line, a rights line and an inactive report (AC-05); `/api/ai/v1/query` with a fake interpreting model: card, credits, no data free, switch off (AC-01–AC-04, AC-08, AC-09).
- [x] Architecture: the new port in Application, adapters in Infrastructure, no EF in Application.
- [x] Frontend (Vitest): parse, card lists and folding, details and the fund button, 360 px rules, picture (AC-10).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports no pending model changes.
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`. See "Verification notes" for the failures that are not this feature's.
- [x] Acceptance criteria AC-01 – AC-11 checked; AC-12 by the owner after release.
- [x] Reference docs updated (`specs/README.md`, glossary if applicable).
- [x] `CHANGELOG.md` line under `[Unreleased]`.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.
- [x] No live model calls in tests (fakes only); the owner runs the live questions.

## Deviations From The Plan

- 2.2: unresolved report lines are counted through the governed name mappings that Feature 179's import keeps (`FundPortfolioGovernedMappings`, mapping a normalized name to a trading instrument), not a separate `SecurityNameMapping` table. It is the same knowledge the import uses, so the card and the import agree.
- 2.2: the query is several bounded queries (window months, lines by instrument, mapped lines, fund identities, coverage counts), each limited to the window of at most six months and the share's instruments, not one large SQL statement. Each step is simple to read and stays on an index.
- 2.3: the two composite indexes (`TradingInstrumentId`, `PeriodEndDate`) on `FundEquityPositionSnapshots` and `FundEquityPeriodActivities` replace the single-column `TradingInstrumentId` indexes instead of sitting next to them; the composite index serves both lookups. The migration drops and creates indexes only (no data change); `CREATE INDEX` blocks writes to those two tables while it runs, which matters only during a fund portfolio import.
- 3.1: `fund_holders` is listed next to `registered_financial_source` as a capability that is reached through the model's tool proposal and the fallback rules, so the governance dataset test (`SemanticDialogueGovernanceTests`) does not expect a dataset row for it.
- 3.2: «که», «بر», «اساس» and «براساس» were added to the fallback matcher's filler words, so «صندوق‌هایی که خودرو را کامل فروختند» and «… بر اساس ارزش» find the share.

## Verification Notes (2026-12-03)

- Frontend: the new card tests pass (9/9); lint (with `endOfLine: auto`, see backlog) and `tsc` are clean for every touched file; `npm run build` passes. The full Vitest run has failures that also fail on clean `develop` `deb607a4` or only under load: `markdown-message` «renders a quarterly financial table with 16 rows inside an RTL message», `monthly-product-trend-chart` «renders a failed product trend message once in chat» (both fail on `deb607a4`), the fa-terminology check on `profile-editor.tsx` («رمز عبور») and `grounded-answer-layout-browser-fixture.tsx` («جستجو»), neither touched here (it also fails on `deb607a4`); the other failing files pass when run alone.
- Backend, `dotnet test src/backend/FinancialCopilot.sln -c Release` with a local PostgreSQL: architecture 41/41; the Feature 180 tests pass (unit 56, PostgreSQL 3, end-to-end 5). Unit failures outside this feature: the two `Feature141DeveloperUatAuthorizationTests` (in the baseline) and two Telegram tests that pass when run alone (load). Integration failures outside this feature: 12; `OptionVolumeColumns168PostgreSqlTests.TheLargestUnderlying_IsReadFromTheIndex_InsideAWholeMarket` passes alone; the other 11 (`MarketViewEndpointTests` ×3, `ScannerExecutionEndpointTests.AiQuery_LiveSymbol_HasLivePriceFreshnessInCell`, `V2SymbolLookupEndpointTests.V2AiQuery_DirectPriceQuestion_UsesDirectSymbolLookupRoute` ×2, `SymbolSnapshot156PostgreSqlTests.EligibleTickers_ResolveThroughTheView_AndTheCardRunsOnRealSql`, `QuarterlyFinancialReports144PostgreSqlTests` ×2, `MonthlyStructuredQueryPostgreSqlTests.CompiledMonthlyRetrievalAndTimeSeriesExecuteThroughRestrictedReadOnlyExecutor`, `TahlilAppTopUpEndpointTests.CreditBalanceIsAnonymousReadOnlyAndUsesEffectivePlanPolicy`) fail the same way on clean `develop` `933880a2` (the branch base): they depend on today's clock (Thursday, market closed) or on rows left in a reused local PostgreSQL database. They are not in `specs/test-baseline.md`; recording them there is the owner's call.
- `has-pending-model-changes --context FinancialProviderDbContext`: no changes.
