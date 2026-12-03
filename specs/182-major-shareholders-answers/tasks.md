# Tasks: Major Shareholders Answers («سهامداران عمدهٔ {نماد}»)

Status: Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`182-major-shareholders-answers`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] Feature 181 is done: its `tasks.md` definition of done is ticked and its code is on `develop` (commit `5052da48`, with the change `history-backfill` merged as `0d177ea8` on 2026-12-03). 178 and 180 are released.
- [x] Read `user-story.md`, `design-proposal.md`, `mockup.html` and the code listed under References; compare the Feature 181 names in the story's References with the code on `develop` and report any difference before task 1.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-333 – OQ-343 answered at Gate A).
- [x] Work on branch `feature/182-major-shareholders-answers` from `develop`. Other sessions edit the same shared files (`ConversationTaskStateContracts.cs`, `ConversationalCapabilityContracts.cs`, `message-list.tsx`): stage only this feature's changes.

## Implementation Tasks

Order: 1 → 2 → 3 → 4 give a card from the API (checkpoint A); 5 puts it on screen (checkpoint B); 6 closes the records. Tick each task after its tests pass.

### 1. Domain (`FinancialCopilot.Domain/Financial/Shareholders/`)

- [x] 1.1 `ShareholdingWindow` (`Latest`, `Days7`, `Days30`, `Days90`; codes `latest`, `d7`, `d30`, `d90`) and `ShareholdingWindowBase.Choose(snapshotDates, window)` → the base date and `partial`, or none (requirement 11).
- [x] 1.2 `CapitalChangeGuard.HasChanged(base, current)` (requirement 12, both thresholds).
- [x] 1.3 `ShareholdingChangeSet.Build(window, base, current, closingPriceRial?)`: items from `ShareholdingComparison.Compare` without `Unchanged`, deltas, the `capitalChanged` form, values in Toman, totals, order (requirements 11 – 13).

### 2. Application (`FinancialCopilot.Application/FinancialData/Shareholders/Answers/`)

- [x] 2.1 Contracts: `MajorShareholdersCard` and its parts (schema version 1, requirement 15), `MajorShareholdersView` (`List`, `Changes`), `MajorShareholdersRequest` with its `metricSet` slot value and parser, `MajorShareholdersFailure` (`NotAListedShare`, `NoSnapshot`), `MajorShareholdersAnswersOptions` (section `MajorShareholdersAnswers`).
- [x] 2.2 Port `IMajorShareholdersReader`: `FindInstrumentAsync(companyId, symbol)` → the instrument of requirement 8 with its snapshot dates (newest first, at most 400) or a failure; `LoadAsync(instrumentCode, dates)` → the lists with their display dates (at most four).
- [x] 2.3 `MajorShareholdersCardBuilder` (pure): totals, holders, the change sets that exist, Jalali date texts, the fallback of an absent window (requirements 9, 10, 15).
- [x] 2.4 `GetMajorShareholdersCardUseCase`: instrument → dates → bases → lists → price (`IRawDailyPriceReader`, requirement 13) → card or failure; cancellation.
- [x] 2.5 `MajorShareholdersTextComposer` and the fixed sentences (requirements 16, 17).

### 3. Infrastructure

- [x] 3.1 `EfCoreMajorShareholdersReader` (`Financial/Ingestion/Shareholders/`): instruments of the company (`NormalizedCompanyId`, active, `OrdinaryShareIsin.Prefixes`), snapshot dates per instrument, lists with holdings, the run's `AfterSession` and the snapshot's `ProviderDate` when the column exists (requirement 10); `AsNoTracking`; the instrument with the newest snapshot wins.
- [x] 3.2 `MajorShareholdersTelemetry` (`IMajorShareholdersObserver`, requirement 23).
- [x] 3.3 DI in `ServiceCollectionExtensions` (reader, use case, options) and `CyclicalWavesV2ServiceCollectionExtensions` (matcher, observer, executor, the switch in `ChatCapabilityAvailability`).

### 4. Chat path (`FinancialCopilot.Application/AI/Orchestration/MajorShareholders/` and the shared contracts)

- [x] 4.1 `MajorShareholdersCapability.Code`, `MajorShareholdersIntentRules`: the word lists, `TryMatch`, `RequestFrom(message, interpretation)`, `BuildInterpretation` (requirements 1, 2, 6).
- [x] 4.2 `IMajorShareholdersMatcher` / `MajorShareholdersMatcher`: switch, insight guard, fund alias guard, exact entity resolution, the no-share form; a catalog failure is no match (requirement 3).
- [x] 4.3 Gate: the matcher after the fund portfolio matcher in `ConversationDialogueGate.PrepareAsync`, its early interpretation, and the request written to `metricSet` for both tiers (requirements 4, 6).
- [x] 4.4 Registry: route `CapabilityExecutionRoutes.MajorShareholders`, the `major_shareholders` definition with aliases, examples and `PromptOperations`, data requirements; the registry count test and the model-tool list of `SemanticDialogueGovernanceTests` updated (requirement 5).
- [x] 4.5 `MajorShareholdersCapabilityExecutor` (frame → request → use case → card or the sentences), `DetectedIntent.MajorShareholders` and its two mappings (`FinancialCopilotAgentWorkflowRunner`, `FinancialCopilotWorkflowDefinition`), the semantic intent mapping in `SemanticCapabilityExecutionContracts`.
- [x] 4.6 Switch: `ChatCapabilityAvailability` (constructor flag, reason `major_shareholders_unavailable`, Persian and English messages), `appsettings.json` (`MajorShareholdersAnswers:Enabled` false), `.env.example` line, `majorShareholders` on the availability endpoint (`AiFacadeController`) (requirement 21).
- [x] 4.7 Billing: `MajorShareholdersBillingPolicy` (status `MajorShareholdersAnswered`, 1 credit), the completion status in `SemanticCapabilityExecutionContracts`, `AiQueryBillingOperationSelector`, `AiFacadeBillingHook` (requirement 22).
- [x] 4.8 The card through the contracts: `AiOrchestrationContracts`, `ConversationContracts`, `AiFacadeContracts` (both records), `AiFacadeHttpMapper` (both mappings), `FinancialCopilotWorkflowMessages` (three records), `FinancialCopilotWorkflowDefinition` (payload, text from the composer), `FinancialCopilotAgentWorkflowRunner`, `MessagePersistenceFunction`, `EfCoreAdminChatHistoryQueries` (card name list).
- [x] **Checkpoint A:** the HTTP integration tests of AC-03, AC-04 and AC-09 pass; report to the owner before the frontend work if anything in the plan had to change.

### 5. Frontend (`src/frontend/src`)

- [x] 5.1 `lib/chat/major-shareholders.ts`: types, `parseMajorShareholdersCard`, number and date wording (requirement 18 units), labels; `assistant-block-mapper.ts`; the response type in `chat.functions.ts` (`majorShareholdersCard`, `majorShareholders` availability).
- [x] 5.2 `components/app/major-shareholders-card.tsx`: header, ownership bar, tiles, the tab switch, «تغییرها» with window chips, «همهٔ سهامداران» as rows and as a table (container query), states, footer; view and window as props with change callbacks, so `message-list.tsx` owns them (requirement 18). No server function import.
- [x] 5.3 `components/app/major-shareholders-poster.tsx`: the post and story layouts with the row limits and the «و n تغییر دیگر در ساپیو» line (requirement 19).
- [x] 5.4 Picture formats: `use-answer-image.tsx` accepts several named formats and draws the one asked for (cache per theme and format); `answer-share-frame.tsx` gains a fixed-size mode without its own name line; `answer-actions.tsx` shows a `DropdownMenu` of formats when an answer has more than one (disabled items with their reason, warm-up on focus of an item); `answer-image.ts` file names. An answer with one picture behaves exactly as now.
- [x] 5.5 `message-list.tsx`: the card instead of its text, the lifted view and window, the four formats.
- [x] 5.6 `use-capability-availability.ts` (`majorShareholders`) and the symbol menu item in `symbol-prompts.ts` with its callers (requirement 20).
- [x] **Checkpoint B:** run the app locally with a seeded instrument (two snapshots, one with a capital change) and look at the card at 375 px and on a wide screen in both themes, and at the four pictures; compare with `mockup.html` and report differences.

### 6. Records

- [x] 6.1 `specs/README.md` index entry; `docs/domain-glossary.md` terms (change set, entry to the list, exit from the list, capital change guard); `docs/ui-copy-glossary-fa.md` if a new fixed Persian term is used.
- [x] 6.2 `specs/backlog.md` rows: reverse question (OQ-342), another threshold (OQ-343), carousel pages, Telegram pictures, holder history chart, alerts, and the active-symbol follow-up if the assumption fails.
- [x] 6.3 `CHANGELOG.md` line under `[Unreleased]` → `### Added` (Persian, user-facing).

## Tests

- [x] Unit, domain (1.1 – 1.3): window bases, `partial`, one snapshot, guard thresholds including a holder near 1% and a short list, items, deltas, order, totals, values — AC-05, AC-06, AC-07.
- [x] Unit, rules and matcher (4.1, 4.2): every accepted example, half-space / Arabic letters / Persian, Arabic-Indic and Latin digits, windows, the no-share form, every collision row, fund alias, switch off — AC-01, AC-02, AC-03.
- [x] Unit, gate (4.3, 4.4): the matcher against the gauge, option, production/sales and fund portfolio matchers before it and the sales-report, bare-symbol and Feature 180 fallback rules after it; a model proposal with and without operations (fake proposal provider); the clarification without a share — AC-02, AC-04.
- [x] Unit, builder, use case, executor, composer (2.3 – 2.5, 4.5, 4.7): card content, failures, billing status, text answer — AC-07, AC-10.
- [x] Integration, PostgreSQL (3.1): two ordinary-share instruments of one company, several snapshots, `AfterSession` from the run — AC-08.
- [x] Integration, HTTP: card, credits, free outcomes, stored history, switch off, availability endpoint — AC-03, AC-09.
- [x] Architecture: Domain and Application free of EF, HTTP and API types; adapters in Infrastructure — AC-14.
- [x] Frontend (Vitest): parse; both views; chips; table on a wide container; states; 375 px rules; each picture format with its size and row limit; disabled formats; an answer of another kind keeps one picture and no menu; the symbol menu item — AC-11, AC-12, AC-13.
- [x] No test calls a live model or TSETMC; the owner runs the live wordings (AC-15).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (failures that also fail on the branch base are listed in the verification notes, not hidden).
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports no pending model changes (this feature adds no migration).
- [~] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`.
- [x] Acceptance criteria AC-01 – AC-14 checked; AC-15 and AC-16 by the owner.
- [x] Reference docs updated (6.1), backlog rows (6.2), `CHANGELOG.md` line (6.3).
- [x] New questions → `specs/open-questions.md`; defects found → `specs/bugs.md`.

## Deviations From The Plan

- **Up to six lists per answer, not four (2.2).** The card carries the latest change and the 7, 30 and 90 day sets; besides the newest list and the one before it, each window base and the oldest list (for «از … پایش می‌شود») are loaded. Each list is small (about 10 – 20 holders); the dates are read first and only the needed lists are loaded.
- **Poster rows are measured, not fixed (5.3).** `POSTER_ROW_LIMIT` (6 post, 8 story) is the maximum; after the first layout the poster keeps the rows that fit above the footer, because a long holder name takes two lines. With one-line names a post holds about five rows and a story about six; the rest go to «و n تغییر دیگر در ساپیو».
- **The picture format menu is a plain inline menu (5.4)**, `role="menu"` with `menuitem`s and keyboard support, not the Radix `DropdownMenu`: the share must start inside the tap on iOS, and a plain item's own click handler keeps that simple and testable without a portal. Answers with one picture keep the single button; a test asserts that.
- **The wide layout is chosen by measuring the card (5.2)**, `ResizeObserver` with a `layout` prop (`auto`, `narrow`, `wide`; table from 640 px), not a CSS container query: the picture renderer draws the card off screen at a fixed width and has to force one layout.
- **`use-answer-image.tsx` (5.4)** gained an `AnswerImageFormat` list and `getBlob(drawn?)`; the cache is per theme and format as planned.
- **Constants** for the poster sizes and limits live in `lib/chat/major-shareholders.ts` instead of the poster component (the React Refresh lint rule allows only components to be exported from a component file).
- **The HTTP test factory** registers an in-memory `FinancialProviderDbContext`: the fund alias guard (requirement 3) reads the fund catalog and, by design, treats a catalog failure as «no match», so without a catalog every fixed-rule question fell through to other routes.
- **Checkpoint B** was done on a fixture page in real Chrome (`src/frontend/scripts/major-shareholders.browser.mjs`, `npm run test:major-shareholders-browser`, 24 checks: 375 px and 1280 px, both themes, both views, the four pictures with their sizes), not by running the app against a seeded database. Screenshots: `evidence/browser/`. Differences from `mockup.html` that came out of it: selected tab on `bg-background` with a ring (contrast), change rows as a two-line grid on a phone so the figure never squeezes the name.
- **Two existing tests changed:** `MajorShareholders181ArchitectureTests.Application_UsesItsDomainOnly_AndNoDatabaseHttpOrConfigurationType` scans the whole Application `Shareholders` folder, so it now allows inner `FinancialCopilot.Application.*`/`Domain.*` and `System.Globalization`/`System.Text` usings (storage, HTTP, `IOptions` and JSON stay forbidden); `CyclicalWavesV2DomainAndMappingTests.Availability_CoversEveryRouteInBothModes` covers the new switch.

## Verification Notes (2026-12-03)

- **Backend, whole solution in Release:** architecture 45/45 (after the test change above); unit 6 246 run, the only failures outside 182 were the two baseline `Feature141DeveloperUatAuthorizationTests` and `CyclicalWavesV2SyncTests.Worker_RunsTheMarketHoursSlotOnlyWhenTheSwitchIsOn`, which passes alone (timing under load); integration 1 578 run (170 skipped), failures under load were `TelegramFinancialStatement143EndToEndTests.Gateway_post_with_auto_backfill_disabled_is_claimed_without_provider_requests`, `ValuationGaugeForwardEstimateE2ETests.AllGauges_CarrySapiosForwardEstimate_ForTheSameCredits_AndReplayFromHistory` and `OptionScreen172PostgreSqlTests.Screener_OverTheWholeMarket_HasP95Under500Ms` (p95 617 ms); all three pass alone. Feature 182's own tests: `MajorShareholders182Tests` (32 tests, 81 data rows), `MajorShareholders182E2ETests` (8 HTTP tests), `MajorShareholders182PostgreSqlTests` (2, Testcontainers PostgreSQL) — all green.
- **Migrations:** `has-pending-model-changes --context FinancialIngestionDbContext` → no changes.
- **Frontend:** `vitest run` 1 294 tests, 6 failed in 9 files; none is a 182 file. `markdown-message` (16-row quarterly table), `monthly-product-trend-chart` (failed trend message), `fa-terminology` («رمز عبور» in `profile-editor.tsx`, «جستجو» in a fixture) and `scripts/quarterly-financial-table-png.browser.test.mjs` fail the same way on a clean `develop` checkout (`0d177ea8`); `option-answer-refresh-analytics`, `option-practice-panel` and `install-card` pass alone. The 182 tests (card 19, lib, symbol prompts; 48 in the four files) pass. `tsc --noEmit`: 37 errors in 17 files, exactly `specs/test-baseline.md`. `vite build` green. ESLint with `endOfLine: auto` is clean on every file 182 touched; the whole tree reports 1 125 problems in files 182 does not touch, so `npm run lint` is not green as a whole (pre-existing).
- **Not checked by me:** the app running against a real API and database in a browser; live model wordings (no test calls a model or TSETMC); Instagram on a phone (AC-15) and capital increases on production data (AC-16) are the owner's.
- **No new open question;** no defect recorded.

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
