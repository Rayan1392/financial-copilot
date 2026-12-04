# Tasks: Holdings of a Major Shareholder

Status: Gate A: Approved by Kamran on 2026-12-04 — plan proposed, Gate B not approved

## Feature Folder

`182-major-shareholders-answers/changes/holder-holdings`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (181 and 182 released).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-357 – OQ-361 answered).

## Implementation Tasks

### 1. Domain

- [ ] `HolderNameQuery` in `Domain/Financial/Shareholders/`: `Create(text)` (fold, words, ≥ 3 letters), `Fold(key)`, `Rank(key)` → `HolderMatchRank?` (requirements 4–7).

### 2. Application — answer

- [ ] Contracts in `FinancialData/Shareholders/Answers/ShareholderHoldingsContracts.cs`: `IShareholderHoldingsReader` (`LoadCurrentAsync`, `LoadClosingPricesAsync`), `CurrentHolding`, `ShareholderHoldingsCard` and its rows, `ShareholderHoldingsResult` / failure kinds, `IGetShareholderHoldingsCardUseCase`.
- [ ] `ShareholderHoldingsCardBuilder` (pure): group by key, rank, order, cap 8, values, totals, dates (requirements 11–14, 18).
- [ ] `GetShareholderHoldingsCardUseCase`: query → load (cached) → match → prices for the shown rows → build; failures for invalid query, no lists, no holder (requirements 15–17).
- [ ] `ShareholderHoldingsTextComposer` (requirement 22) and the no-data sentences.

### 3. Application — chat

- [ ] `ShareholderHoldingsIntentRules.TryMatch` + `BuildInterpretation` (requirements 1–3) in `AI/Orchestration/MajorShareholders/`.
- [ ] `IShareholderHoldingsMatcher` / `ShareholderHoldingsMatcher` (switch check, rules).
- [ ] `ShareholderHoldingsCapabilityExecutor` (reads the holder text from `MetricSet`, symbol hint via `ICanonicalQueryEntityResolver` exact match, observer log).
- [ ] `ShareholderHoldingsBillingPolicy` (1 credit, `ShareholderHoldingsAnswered`) wired where `MajorShareholdersBillingPolicy` is.
- [ ] Capability code, route, registry definition (gate-routed only, `MetricSet` slot), availability under the 182 switch, `DetectedIntent`, billing operation selector, required-data list.
- [ ] `ConversationDialogueGate.PrepareAsync`: the matcher before 182's matcher; holder text into the `MetricSet` slot.

### 4. Infrastructure

- [ ] `EfCoreShareholderHoldingsReader` (newest snapshot per active ordinary share, holdings, prices in one query each) and the 10-minute memory cache decorator (single-flight).
- [ ] Telemetry observer, DI registration in `ServiceCollectionExtensions`.
- [ ] The card through `AiOrchestrationContracts`, `ConversationContracts`, workflow messages, `FinancialCopilotWorkflowDefinition` (text answer), `FinancialCopilotAgentWorkflowRunner`, `MessagePersistenceFunction`, `EfCoreAdminChatHistoryQueries`, `AiFacadeContracts`, `AiFacadeHttpMapper`, `AiFacadeBillingHook`.

### 5. Frontend

- [ ] `lib/chat/shareholder-holdings.ts` (types, formatting), `chat.functions.ts` and `assistant-block-mapper.ts` mapping.
- [ ] `components/app/shareholder-holdings-card.tsx` (requirements 19–21), rendered in `message-list.tsx`; picture file name.

### 6. Docs

- [ ] `docs/domain-glossary.md` terms; `specs/README.md` index entry under 182; `specs/backlog.md` OQ-342 line updated; `CHANGELOG.md` Persian line under `[Unreleased]`.

## Tests

- [ ] Unit: `HolderNameQuery` (fold, words, rank, owner's example, other spacing, too short).
- [ ] Unit: rules — accepted wordings, left-alone wordings, gate order against 182 / 180 / 179, switch off.
- [ ] Unit: builder, use case (fakes), executor, composer, billing status.
- [ ] PostgreSQL integration: reader (newest list only, inactive and non-ordinary instruments left out, prices).
- [ ] HTTP integration: the card in the chat response and stored history; 1 credit.
- [ ] Frontend (Vitest): single holder, chips, more-holders line, values missing, row tap, wide table.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (and the known cloud-only failures).
- [ ] No database change (`has-pending-model-changes` clean).
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [ ] Acceptance criteria AC-1 – AC-11 checked; AC-12 is the owner's check after release.
- [ ] Reference docs and CHANGELOG updated.
- [ ] Merged to `develop`, released per `AGENTS.md`; tag commands given to the owner.
