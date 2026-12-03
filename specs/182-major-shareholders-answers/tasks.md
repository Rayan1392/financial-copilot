# Tasks: Major Shareholders Answers («سهامداران عمدهٔ {نماد}»)

Status: Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`182-major-shareholders-answers`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] Feature 181 is done: its `tasks.md` definition of done is ticked and its code is on `develop` (on 2026-12-03 it is being implemented in another session, uncommitted). 178 and 180 are released.
- [ ] Read `user-story.md`, `design-proposal.md`, `mockup.html` and the code listed under References; compare the Feature 181 names in the story's References with the code on `develop` and report any difference before task 1.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-333 – OQ-343 answered at Gate A).
- [ ] Work on branch `feature/182-major-shareholders-answers` from `develop`. Other sessions edit the same shared files (`ConversationTaskStateContracts.cs`, `ConversationalCapabilityContracts.cs`, `message-list.tsx`): stage only this feature's changes.

## Implementation Tasks

Order: 1 → 2 → 3 → 4 give a card from the API (checkpoint A); 5 puts it on screen (checkpoint B); 6 closes the records. Tick each task after its tests pass.

### 1. Domain (`FinancialCopilot.Domain/Financial/Shareholders/`)

- [ ] 1.1 `ShareholdingWindow` (`Latest`, `Days7`, `Days30`, `Days90`; codes `latest`, `d7`, `d30`, `d90`) and `ShareholdingWindowBase.Choose(snapshotDates, window)` → the base date and `partial`, or none (requirement 11).
- [ ] 1.2 `CapitalChangeGuard.HasChanged(base, current)` (requirement 12, both thresholds).
- [ ] 1.3 `ShareholdingChangeSet.Build(window, base, current, closingPriceRial?)`: items from `ShareholdingComparison.Compare` without `Unchanged`, deltas, the `capitalChanged` form, values in Toman, totals, order (requirements 11 – 13).

### 2. Application (`FinancialCopilot.Application/FinancialData/Shareholders/Answers/`)

- [ ] 2.1 Contracts: `MajorShareholdersCard` and its parts (schema version 1, requirement 15), `MajorShareholdersView` (`List`, `Changes`), `MajorShareholdersRequest` with its `metricSet` slot value and parser, `MajorShareholdersFailure` (`NotAListedShare`, `NoSnapshot`), `MajorShareholdersAnswersOptions` (section `MajorShareholdersAnswers`).
- [ ] 2.2 Port `IMajorShareholdersReader`: `FindInstrumentAsync(companyId, symbol)` → the instrument of requirement 8 with its snapshot dates (newest first, at most 400) or a failure; `LoadAsync(instrumentCode, dates)` → the lists with their display dates (at most four).
- [ ] 2.3 `MajorShareholdersCardBuilder` (pure): totals, holders, the change sets that exist, Jalali date texts, the fallback of an absent window (requirements 9, 10, 15).
- [ ] 2.4 `GetMajorShareholdersCardUseCase`: instrument → dates → bases → lists → price (`IRawDailyPriceReader`, requirement 13) → card or failure; cancellation.
- [ ] 2.5 `MajorShareholdersTextComposer` and the fixed sentences (requirements 16, 17).

### 3. Infrastructure

- [ ] 3.1 `EfCoreMajorShareholdersReader` (`Financial/Ingestion/Shareholders/`): instruments of the company (`NormalizedCompanyId`, active, `OrdinaryShareIsin.Prefixes`), snapshot dates per instrument, lists with holdings, the run's `AfterSession` and the snapshot's `ProviderDate` when the column exists (requirement 10); `AsNoTracking`; the instrument with the newest snapshot wins.
- [ ] 3.2 `MajorShareholdersTelemetry` (`IMajorShareholdersObserver`, requirement 23).
- [ ] 3.3 DI in `ServiceCollectionExtensions` (reader, use case, options) and `CyclicalWavesV2ServiceCollectionExtensions` (matcher, observer, executor, the switch in `ChatCapabilityAvailability`).

### 4. Chat path (`FinancialCopilot.Application/AI/Orchestration/MajorShareholders/` and the shared contracts)

- [ ] 4.1 `MajorShareholdersCapability.Code`, `MajorShareholdersIntentRules`: the word lists, `TryMatch`, `RequestFrom(message, interpretation)`, `BuildInterpretation` (requirements 1, 2, 6).
- [ ] 4.2 `IMajorShareholdersMatcher` / `MajorShareholdersMatcher`: switch, insight guard, fund alias guard, exact entity resolution, the no-share form; a catalog failure is no match (requirement 3).
- [ ] 4.3 Gate: the matcher after the fund portfolio matcher in `ConversationDialogueGate.PrepareAsync`, its early interpretation, and the request written to `metricSet` for both tiers (requirements 4, 6).
- [ ] 4.4 Registry: route `CapabilityExecutionRoutes.MajorShareholders`, the `major_shareholders` definition with aliases, examples and `PromptOperations`, data requirements; the registry count test and the model-tool list of `SemanticDialogueGovernanceTests` updated (requirement 5).
- [ ] 4.5 `MajorShareholdersCapabilityExecutor` (frame → request → use case → card or the sentences), `DetectedIntent.MajorShareholders` and its two mappings (`FinancialCopilotAgentWorkflowRunner`, `FinancialCopilotWorkflowDefinition`), the semantic intent mapping in `SemanticCapabilityExecutionContracts`.
- [ ] 4.6 Switch: `ChatCapabilityAvailability` (constructor flag, reason `major_shareholders_unavailable`, Persian and English messages), `appsettings.json` (`MajorShareholdersAnswers:Enabled` false), `.env.example` line, `majorShareholders` on the availability endpoint (`AiFacadeController`) (requirement 21).
- [ ] 4.7 Billing: `MajorShareholdersBillingPolicy` (status `MajorShareholdersAnswered`, 1 credit), the completion status in `SemanticCapabilityExecutionContracts`, `AiQueryBillingOperationSelector`, `AiFacadeBillingHook` (requirement 22).
- [ ] 4.8 The card through the contracts: `AiOrchestrationContracts`, `ConversationContracts`, `AiFacadeContracts` (both records), `AiFacadeHttpMapper` (both mappings), `FinancialCopilotWorkflowMessages` (three records), `FinancialCopilotWorkflowDefinition` (payload, text from the composer), `FinancialCopilotAgentWorkflowRunner`, `MessagePersistenceFunction`, `EfCoreAdminChatHistoryQueries` (card name list).
- [ ] **Checkpoint A:** the HTTP integration tests of AC-03, AC-04 and AC-09 pass; report to the owner before the frontend work if anything in the plan had to change.

### 5. Frontend (`src/frontend/src`)

- [ ] 5.1 `lib/chat/major-shareholders.ts`: types, `parseMajorShareholdersCard`, number and date wording (requirement 18 units), labels; `assistant-block-mapper.ts`; the response type in `chat.functions.ts` (`majorShareholdersCard`, `majorShareholders` availability).
- [ ] 5.2 `components/app/major-shareholders-card.tsx`: header, ownership bar, tiles, the tab switch, «تغییرها» with window chips, «همهٔ سهامداران» as rows and as a table (container query), states, footer; view and window as props with change callbacks, so `message-list.tsx` owns them (requirement 18). No server function import.
- [ ] 5.3 `components/app/major-shareholders-poster.tsx`: the post and story layouts with the row limits and the «و n تغییر دیگر در ساپیو» line (requirement 19).
- [ ] 5.4 Picture formats: `use-answer-image.tsx` accepts several named formats and draws the one asked for (cache per theme and format); `answer-share-frame.tsx` gains a fixed-size mode without its own name line; `answer-actions.tsx` shows a `DropdownMenu` of formats when an answer has more than one (disabled items with their reason, warm-up on focus of an item); `answer-image.ts` file names. An answer with one picture behaves exactly as now.
- [ ] 5.5 `message-list.tsx`: the card instead of its text, the lifted view and window, the four formats.
- [ ] 5.6 `use-capability-availability.ts` (`majorShareholders`) and the symbol menu item in `symbol-prompts.ts` with its callers (requirement 20).
- [ ] **Checkpoint B:** run the app locally with a seeded instrument (two snapshots, one with a capital change) and look at the card at 375 px and on a wide screen in both themes, and at the four pictures; compare with `mockup.html` and report differences.

### 6. Records

- [ ] 6.1 `specs/README.md` index entry; `docs/domain-glossary.md` terms (change set, entry to the list, exit from the list, capital change guard); `docs/ui-copy-glossary-fa.md` if a new fixed Persian term is used.
- [ ] 6.2 `specs/backlog.md` rows: reverse question (OQ-342), another threshold (OQ-343), carousel pages, Telegram pictures, holder history chart, alerts, and the active-symbol follow-up if the assumption fails.
- [ ] 6.3 `CHANGELOG.md` line under `[Unreleased]` → `### Added` (Persian, user-facing).

## Tests

- [ ] Unit, domain (1.1 – 1.3): window bases, `partial`, one snapshot, guard thresholds including a holder near 1% and a short list, items, deltas, order, totals, values — AC-05, AC-06, AC-07.
- [ ] Unit, rules and matcher (4.1, 4.2): every accepted example, half-space / Arabic letters / Persian, Arabic-Indic and Latin digits, windows, the no-share form, every collision row, fund alias, switch off — AC-01, AC-02, AC-03.
- [ ] Unit, gate (4.3, 4.4): the matcher against the gauge, option, production/sales and fund portfolio matchers before it and the sales-report, bare-symbol and Feature 180 fallback rules after it; a model proposal with and without operations (fake proposal provider); the clarification without a share — AC-02, AC-04.
- [ ] Unit, builder, use case, executor, composer (2.3 – 2.5, 4.5, 4.7): card content, failures, billing status, text answer — AC-07, AC-10.
- [ ] Integration, PostgreSQL (3.1): two ordinary-share instruments of one company, several snapshots, `AfterSession` from the run — AC-08.
- [ ] Integration, HTTP: card, credits, free outcomes, stored history, switch off, availability endpoint — AC-03, AC-09.
- [ ] Architecture: Domain and Application free of EF, HTTP and API types; adapters in Infrastructure — AC-14.
- [ ] Frontend (Vitest): parse; both views; chips; table on a wide container; states; 375 px rules; each picture format with its size and row limit; disabled formats; an answer of another kind keeps one picture and no menu; the symbol menu item — AC-11, AC-12, AC-13.
- [ ] No test calls a live model or TSETMC; the owner runs the live wordings (AC-15).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (failures that also fail on the branch base are listed in the verification notes, not hidden).
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending model changes (this feature adds no migration).
- [ ] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria AC-01 – AC-14 checked; AC-15 and AC-16 by the owner.
- [ ] Reference docs updated (6.1), backlog rows (6.2), `CHANGELOG.md` line (6.3).
- [ ] New questions → `specs/open-questions.md`; defects found → `specs/bugs.md`.

## Risks And Blockers

- **Blocked on Feature 181** (implementation in progress elsewhere). Starting earlier means building on uncommitted code.
- **Little data at release** (OQ-339): without a backfill in 181 most cards show the «از … پایش می‌شود» state for the first days. The `Last` service takes no date, but the dated service `Shareholder/{insCode}/{yyyyMMdd}` does: probed on 2026-12-03 for فولاد, the dates 20261101 and 20260601 each returned two full lists (12 holders with shares and percent). A backfill is therefore possible; it is a change of Feature 181 and is not planned yet.
- **The picture format menu touches shared code** (`answer-actions.tsx`, `use-answer-image.tsx`) used by seven other answers; their existing tests must stay green and one test asserts they have no menu.
- **Share from a menu item on iOS**: the share must start inside the tap. The format is drawn on focus of the item (warm-up); if a picture is not ready in time, the existing fallback (share text, then «ارسال تصویر» on the next tap) applies. Checked in AC-15.

## Release Notes For The Owner (after merge)

- No migration.
- Needs Feature 181 switched on and at least one completed all-symbols run.
- Before switching on: AC-16 (capital increases on production data).
- Server `.env`: `MajorShareholdersAnswers__Enabled=true`, then `docker compose up -d api`.
