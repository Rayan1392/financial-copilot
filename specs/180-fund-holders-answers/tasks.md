# Tasks: Fund Holders Answers

Status: Gate A: Approved by Kamran on 2026-12-03 — plan proposed, Gate B not approved

## Feature Folder

`180-fund-holders-answers`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done (179 released v1.48.0–v1.49.0; 178 slices 1–2 released).
- [ ] Read `user-story.md`, the design proposal, and the code listed under References.
- [ ] No open question in `specs/open-questions.md` blocks this spec (OQ-321 – OQ-325 answered at Gate A).

## Implementation Tasks

### 1. Domain and application contracts

- [ ] 1.1 `FundHoldersMeasure` (holders, top_holders, entries, exits, buyers, sellers, overview) and `FundHoldersWindow` (latest month, count 1–6, capped flag) as value objects; the measure parser from `operations` and from the question's words (requirement 2).
- [ ] 1.2 Port `IFundHoldersQuery` → per fund and month rows (requirement 6) for a set of instrument ids and a window; port `IFundShareInstruments` (company → ordinary-share instrument ids, requirement 4).
- [ ] 1.3 `FundHoldersCardBuilder` (pure): lists, tiles, holders per month, coverage, caps (requirements 7–8), reusing `FundHoldingChange.Classify`.
- [ ] 1.4 `GetFundHoldersCardUseCase`: resolve instruments, query, build, or a typed no-data reason (requirement 10).

### 2. Infrastructure

- [ ] 2.1 `EfCoreFundShareInstruments` over `FinancialIngestionDbContext`.
- [ ] 2.2 `EfCoreFundHoldersQuery` over `FinancialProviderDbContext`: active `MonthlyDisclosure` reports in the window; lines by instrument id, plus unresolved lines whose normalized name has a `SecurityNameMapping` to one of the ids; fund identity from `InvestmentFunds`; coverage counts.
- [ ] 2.3 Migration `AddFundHoldersIndexes` (two indexes); `has-pending-model-changes` clean.

### 3. Chat path

- [ ] 3.1 Registry: `fund_holders` capability (enabled, not gate-only), route, data requirements, aliases and examples per measure; the prompt line names the `operations` words (requirement 1) within the 178 prompt budget.
- [ ] 3.2 Fallback matcher `FundHoldersIntentRules` in `ConversationDialogueGate` before the fund portfolio matcher; the fund portfolio matcher does not take «کدام / چند صندوق…» questions (requirement 3).
- [ ] 3.3 `FundHoldersCapabilityExecutor` (frame → use case → payload or no data), registration in `SemanticCapabilityDispatcher` and DI, `DetectedIntent` mapping, active entity.
- [ ] 3.4 Availability switch `FundHoldersAnswers:Enabled` with reason `fund_holders_unavailable`; `appsettings.json` default false; `.env.example` line.
- [ ] 3.5 Billing: completion status `FundHoldersAnswered` → 1 credit; no data free.
- [ ] 3.6 Text answer (requirement 9) for the chat text and Telegram.
- [ ] 3.7 API contracts: `fundHoldersCard` on `AiQueryHttpResponse` and the stored assistant content; mapper.

### 4. Frontend

- [ ] 4.1 `src/frontend/src/lib/chat/fund-holders.ts`: types, `parseFundHoldersCard`, wording helpers; block mapper.
- [ ] 4.2 `FundHoldersCard` component (requirement 8, UI section), reusing the changes-board pieces where they fit; image share.
- [ ] 4.3 «پرتفوی کامل این صندوق» sends the fund question through the chat's send hook.

### 5. Records

- [ ] 5.1 `specs/README.md` index entry; `docs/domain-glossary.md` term «دارندگان صندوقی سهم» if the glossary lists fund terms; `specs/backlog.md` rows for slice 2 (OQ-322, OQ-323).
- [ ] 5.2 `CHANGELOG.md` line under `[Unreleased]` → `### Added`.

## Tests

- [ ] Unit: measure parser (operations, words, default); window (defaults, cap at 6, «این ماه»); card builder (each list's order, holders per month, fund without the latest month, caps); use case no-data reasons.
- [ ] Unit: gate routing — model proposal with and without operations (fake proposal provider), fallback rules, fund card matcher untouched by «کدام صندوق‌ها …» (AC-06, AC-07).
- [ ] Integration (PostgreSQL): query over two funds and three months with IRO1/IRO3 lines, a mapped unresolved line, a rights line and an inactive report (AC-05); `/api/ai/v1/query` with a fake interpreting model: card, credits, no data free, switch off (AC-01–AC-04, AC-08, AC-09).
- [ ] Architecture: the new port in Application, adapters in Infrastructure, no EF in Application.
- [ ] Frontend (Vitest): parse, card lists and folding, details and the fund button, 360 px rules, picture (AC-10).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports no pending model changes.
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria AC-01 – AC-11 checked; AC-12 by the owner after release.
- [ ] Reference docs updated (`specs/README.md`, glossary if applicable).
- [ ] `CHANGELOG.md` line under `[Unreleased]`.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.
- [ ] No live model calls in tests (fakes only); the owner runs the live questions.
