# Tasks: Holdings of a Major Shareholder

Status: Gate B: Approved by Kamran on 2026-12-04

## Feature Folder

`182-major-shareholders-answers/changes/holder-holdings`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (181 and 182 released).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-357 – OQ-361 answered).

## Implementation Tasks

### 1. Domain

- [x] `HolderNameQuery` in `Domain/Financial/Shareholders/`: `Create(text)` (fold, words, ≥ 3 letters), `Fold(key)`, `Rank(key)` → `HolderMatchRank?` (requirements 4–7).

### 2. Application — answer

- [x] Contracts in `FinancialData/Shareholders/Answers/ShareholderHoldingsContracts.cs`: `IShareholderHoldingsReader` (`LoadCurrentAsync`, `LoadClosingPricesAsync`), `CurrentHolding`, `ShareholderHoldingsCard` and its rows, `ShareholderHoldingsResult` / failure kinds, `IGetShareholderHoldingsCardUseCase`.
- [x] `ShareholderHoldingsCardBuilder` (pure): group by key, rank, order, cap 8, values, totals, dates (requirements 11–14, 18).
- [x] `GetShareholderHoldingsCardUseCase`: query → load (cached) → match → prices for the shown rows → build; failures for invalid query, no lists, no holder (requirements 15–17).
- [x] `ShareholderHoldingsTextComposer` (requirement 22) and the no-data sentences.

### 3. Application — chat

- [x] `ShareholderHoldingsIntentRules.TryMatch` + `BuildInterpretation` (requirements 1–3) in `AI/Orchestration/MajorShareholders/`.
- [x] `IShareholderHoldingsMatcher` / `ShareholderHoldingsMatcher` (switch check, rules).
- [x] `ShareholderHoldingsCapabilityExecutor` (reads the holder text from `MetricSet`, symbol hint via `ICanonicalQueryEntityResolver` exact match, observer log).
- [x] `ShareholderHoldingsBillingPolicy` (1 credit, `ShareholderHoldingsAnswered`) wired where `MajorShareholdersBillingPolicy` is.
- [x] Capability code, route, registry definition (gate-routed only, `MetricSet` slot), availability under the 182 switch, `DetectedIntent`, billing operation selector, required-data list.
- [x] `ConversationDialogueGate.PrepareAsync`: the matcher before 182's matcher; holder text into the `MetricSet` slot.

### 4. Infrastructure

- [x] `EfCoreShareholderHoldingsReader` (newest snapshot per active ordinary share, holdings, prices in one query each) and the 10-minute memory cache decorator (single-flight).
- [x] Telemetry observer, DI registration in `ServiceCollectionExtensions`.
- [x] The card through `AiOrchestrationContracts`, `ConversationContracts`, workflow messages, `FinancialCopilotWorkflowDefinition` (text answer), `FinancialCopilotAgentWorkflowRunner`, `MessagePersistenceFunction`, `EfCoreAdminChatHistoryQueries`, `AiFacadeContracts`, `AiFacadeHttpMapper`, `AiFacadeBillingHook`.

### 5. Frontend

- [x] `lib/chat/shareholder-holdings.ts` (types, formatting), `chat.functions.ts` and `assistant-block-mapper.ts` mapping.
- [x] `components/app/shareholder-holdings-card.tsx` (requirements 19–21), rendered in `message-list.tsx`; picture file name.

### 6. Docs

- [x] `docs/domain-glossary.md` terms; `specs/README.md` index entry under 182; `specs/backlog.md` OQ-342 line updated; `CHANGELOG.md` Persian line under `[Unreleased]`.

## Tests

- [x] Unit: `HolderNameQuery` (fold, words, rank, owner's example, other spacing, too short).
- [x] Unit: rules — accepted wordings, left-alone wordings, gate order against 182 / 180 / 179, switch off.
- [x] Unit: builder, use case (fakes), executor, composer, billing status.
- [x] PostgreSQL integration: reader (newest list only, inactive and non-ordinary instruments left out, prices).
- [x] HTTP integration: the card in the chat response and stored history; 1 credit.
- [x] Frontend (Vitest): single holder, chips, more-holders line, values missing, row tap, wide table.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (and the known cloud-only failures).
- [x] No database change (`has-pending-model-changes` clean).
- [x] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [x] Acceptance criteria AC-1 – AC-11 checked; AC-12 is the owner's check after release.
- [x] Reference docs and CHANGELOG updated.
- [x] Merged to `develop` (PR #16), released as v1.56.0 per `AGENTS.md`; tag commands given to the owner.

## Verification (2026-12-04, cloud container)

- Release build: 0 warnings, 0 errors. Architecture tests 45/45.
- Unit tests: 6,555 passed; the same 4 fail on a clean `develop` worktree (`Feature141DeveloperUatAuthorizationTests` ×2, `TelegramAssistantResponseRenderer089Tests` ×2: environment).
- Integration tests (PostgreSQL 16): every failure also fails on clean `develop` in this container (SMTP/OpenAPI startup, intraday-clock and admin-endpoint tests); the new `ShareholderHoldings182PostgreSqlTests` and `ShareholderHoldings182E2ETests` pass.
- Frontend: 7 new Vitest tests pass; `npm run build` green; `lint`, `test` and `typecheck` report exactly the failures of clean `develop` (no new one).
- No real TSETMC or model call in any test.

