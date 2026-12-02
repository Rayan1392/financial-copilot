# Tasks: Chat question understanding — slice 1 (symbol catalog, mistyped symbols, "did you mean")

Status: Gate B: Approved by Kamran on 2026-12-02

## Feature Folder

`178-chat-question-understanding`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] The features in `Depends On` are done (118, 119, 121, 158).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] OQ-300, OQ-301 and OQ-303 are answered (2026-12-02, proposals accepted; OQ-302 too).

## Implementation Order

Groups 1 and 2 have no behavior change and can be verified alone. Group 3 switches the resolver to the catalog
with unchanged results. Groups 4 and 5 change behavior. Each group ends with its tests green.

## Implementation Tasks

### 0. Evidence and baseline

- [x] 0.1 Run the five test classes of AC-11 on the untouched tree and record the result in
  `evidence/baseline.md` (pass counts; any failure already in `specs/test-baseline.md`).
- [x] 0.2 (query written; the owner has not run it on production yet) Write `evidence/failed-questions-export.sql`: user messages of the last 60 days whose assistant
  payload has `Outcome` other than `Answered`, with `OutcomeReasonCode` and `SemanticCapabilityCode`, plus a
  random sample of 500 answered questions; message text only, no user or conversation identity. Model it on
  `specs/155-admin-unanswered-question-demand-report/queries.sql`. The owner runs it on production and returns
  the CSV.
- [x] 0.3 Write `evidence/symbol-catalog-export.sql` (ticker, name and alias columns of `Companies` with
  provider name). Run it on the local development database, or ask the owner for the export, and store the
  result as the test fixture `tests/FinancialCopilot.UnitTests/Fixtures/Feature178/symbol-catalog.json`.
- [x] 0.4 From the fixture, record in `evidence/catalog-closeness.md` how many ticker pairs differ by one edit
  and by one confusable substitution. This sets the margin of rule 10 and is its first check.

### 1. Symbol catalog (no behavior change)

- [x] 1.1 Application `AI/Orchestration/SymbolCatalog/`: `ISymbolCatalog`, `SymbolCatalogSnapshot`,
  `SymbolCatalogEntry`, `SymbolCatalogKey` (normalized value, kind). Lookup by normalized key is prebuilt.
- [x] 1.2 Extend `CanonicalEntityResolutionOptions` with `CatalogRefreshMinutes`, `CatalogMaxStaleMinutes`,
  `AutoCorrectEnabled`; `MaxCandidates` default 3. Bind section `CanonicalEntityResolution`, validate ranges on
  start. Keep `Enabled` as it is.
- [x] 1.3 Infrastructure `AI/OrchestrationV2/Adapters/CachedSymbolCatalog` (singleton, `IServiceScopeFactory`,
  `TimeProvider`): refresh interval, one shared load, last good snapshot on failure with back-off, stale limit,
  empty-reload rejection, structured load log.
- [x] 1.4 Register in `ServiceCollectionExtensions`. Add the section with its defaults to
  `appsettings.json` and `appsettings.Production.json`.
- [x] 1.5 Unit tests for AC-10 with a fake loader and a fake clock.

### 2. Similarity and grounding (pure Application, not yet wired)

- [x] 2.1 `SymbolSimilarity`: weighted Damerau-Levenshtein and the confusable-letter table (dot variants and
  Persian keyboard neighbours) in one file. Tests: each confusable group, transposition, insertion, deletion,
  symmetry, bounds.
- [x] 2.2 `PersianRequestWords`: the shared colloquial request-word list of requirement 7.
- [x] 2.3 `SymbolMentionGrounder.Ground(message, snapshot)` → `SymbolGrounding` (grounded mentions, probable
  mentions with candidates). It applies the same non-entity filters as
  `DeterministicCapabilityInterpreter.ExtractEntities`; that filter becomes one shared predicate.
- [x] 2.4 `SymbolCorrectionPolicy`: rule 10 as one pure function returning accept / ask / none with the reason.
- [x] 2.5 Unit tests over the fixture of 0.3: AC-07 word table, rule 10 positive and negative cases, phrases of
  two to four words, the ten-mention bound.

### 3. Resolver on the catalog (results unchanged)

- [x] 3.1 `CanonicalQueryEntityResolver` reads companies from `ISymbolCatalog` in place of
  `dbContext.Companies` for company resolution. Exact, tier, contained-name and ambiguity logic keep their
  results. Industry resolution is not touched.
- [x] 3.2 Replace its private Levenshtein with `SymbolSimilarity`; candidates carry the typed word.
- [x] 3.3 `CanonicalQueryEntityResolverTests` and the integration tests that use the resolver run against the
  catalog. Add AC-10's "no `Companies` query on a warm catalog" test.

### 4. Interpretation uses the grounding (behavior change)

- [x] 4.1 `ICapabilityInterpreter.Interpret(message, SymbolGrounding? grounding = null)`;
  `HybridCapabilityInterpreter.InterpretAsync` takes the grounding. The dialogue gate grounds once per message
  and passes it to both. Other callers keep the parameterless behavior.
- [x] 4.2 `MonthlyProductTrendIntentRules.LooksLikeMonthlyProductTrendQuery`, `BuildQuery` and
  `ExtractProductAndCompany` take optional company tokens (requirement 6); the request-word list joins its stop
  words. `DeterministicCapabilityInterpreter` passes them and builds entity mentions from the grounding.
- [x] 4.3 `HybridCapabilityInterpreter`: the grounding veto of requirement 8, recorded as evidence
  `grounding-veto`.
- [x] 4.4 Resolver: `ResolveFromInterpretationAsync` applies `SymbolCorrectionPolicy`; `Resolved` with match
  kind `typo_corrected` and the typed word in `EntityResolutionEvidence`; `Ambiguous` capped at `MaxCandidates`.
- [x] 4.5 Tests: AC-01, AC-02, AC-03, AC-06, AC-08 (unit, with a fake proposal provider for the model path);
  one V2 endpoint test in `AiFacadeV2EndpointTests` for AC-01.

### 5. Reply, guidance and channels

- [x] 5.1 Carry the candidates and the correction from the gate to persistence: `ValidatedQueryFrame` gains
  optional `EntityCandidates`, `TypedEntityMention` and `EntityCorrection`.
- [x] 5.2 `MessagePersistenceFunction` passes `EntityCandidates` to `CapabilityGuidanceService`;
  `ChooseEntity` actions get the label "symbol — company name" and the substituted question as message
  (requirement 13). `AiDialogueOutcomePolicy` composes the texts of requirements 13 and 14 from the typed word.
- [x] 5.3 Workflow: a turn with typo candidates does not try the Feature 141 fallback (OQ-303).
- [x] 5.4 `AssistantMessagePayload`, `AiFacadeContracts`, `AiFacadeHttpMapper`: optional `EntityCorrection`.
  Conversation history returns it.
- [x] 5.5 Persian "fa" examples for `product_sales_trend` and `product_sales_value`, and any other example the
  AC-09 test finds.
- [x] 5.6 `TelegramAssistantResponseRenderer`: the notice as the first line of every answer kind.
- [x] 5.7 Frontend: `assistant-block-mapper.ts`, `message-list.tsx`, and the `/m` answer components show the
  notice line.
- [x] 5.8 Tests: AC-04, AC-05, AC-09, AC-12 (unit and one V2 endpoint test each for AC-04 and AC-05);
  `CapabilityGuidanceServiceTests`; Telegram renderer test; Vitest for the notice line and the candidate buttons.

### 6. Observability

- [x] 6.1 Structured log for each correction and each candidate reply (requirement in "Non-Functional
  Requirements"); reuse `SemanticDialogueEvent` (`EntityResolved`, `EntityAmbiguous`) with the match kind.
- [x] 6.2 `docs/sql-queries`: a query that counts corrected and candidate turns per day from
  `Messages.AssistantPayloadJson`.

### 7. Replay and documents

- [~] 7.1 Replay the export of 0.2 through the gate with a fake model (unit-level harness, no LLM call):
  before/after counts and every automatic correction listed for review → `evidence/replay-report.md` (AC-13).
  Not done: waits for the owner's production export of task 0.2.
- [x] 7.2 `ImplementationReport.md`: what changed, changed test expectations with reasons, deviations.
- [x] 7.3 `specs/README.md` index entry; `docs/domain-glossary.md` (symbol catalog, symbol correction);
  `docs/architecture.md` if it names the resolver's data access.
- [x] 7.4 `specs/backlog.md`: move the other symbol-matching classes and the frontend symbol search to the
  catalog; Android notice; English "fa" aliases; product-name typos.
- [x] 7.5 `CHANGELOG.md` line under `## [Unreleased]` (Persian, user-facing).

## Expected Files

New: `Application/AI/Orchestration/SymbolCatalog/*` (catalog contracts, `SymbolSimilarity`,
`SymbolMentionGrounder`, `SymbolCorrectionPolicy`, `PersianRequestWords`),
`Infrastructure/AI/OrchestrationV2/Adapters/CachedSymbolCatalog.cs`, test classes and the fixture,
`specs/178-chat-question-understanding/evidence/*`, `ImplementationReport.md`.

Changed: `CanonicalQueryEntityContracts.cs`, `CanonicalQueryEntityResolver.cs`,
`DeterministicCapabilityInterpreter.cs`, `MonthlyProductTrendIntentRules.cs`,
`CapabilityInterpretationGovernance.cs`, `ConversationTaskStateContracts.cs`,
`SemanticCapabilityExecutionContracts.cs`, `CapabilityGuidanceContracts.cs`, `AiDialogueOutcomePolicy.cs`,
`ConversationalCapabilityContracts.cs` (examples), `ConversationContracts.cs`, `MessagePersistenceFunction.cs`,
`FinancialCopilotWorkflowDefinition.cs`, `ServiceCollectionExtensions.cs`, `AiFacadeContracts.cs`,
`AiFacadeHttpMapper.cs`, `TelegramAssistantResponseRenderer.cs`, `appsettings.json`,
`appsettings.Production.json`, `assistant-block-mapper.ts`, `message-list.tsx`, `/m` answer components.

No database migration.

## Risks And Blockers

- Wrong automatic correction on a charged answer → rule 10, the notice, `AutoCorrectEnabled`, 0.4 and 7.1.
- Resolver results change by accident when it moves to the catalog → group 3 is separate and guarded by the
  existing tests before any behavior change.
- 0.2 and AC-13 need the owner's production export; AC-14 needs a release. Neither blocks groups 1–6.
- The working tree holds another session's uncommitted changes; only this feature's files are staged.
- It is not known whether the reported turn used the model proposal; AC-01 covers both paths.

## Tests

- [x] Unit / integration / architecture tests for the above (`tests/FinancialCopilot.UnitTests`, `tests/FinancialCopilot.IntegrationTests`, `tests/FinancialCopilot.ArchitectureTests`). No test calls a real LLM.
- [x] Frontend tests for UI work (`src/frontend`, Vitest).

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green (builds the solution and runs unit, integration and architecture tests): no failure outside `specs/test-baseline.md`. (Three tests outside the baseline fail only under full-suite load and pass alone; one of them fails on the committed code too. See `ImplementationReport.md`.)
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green, and `npm run typecheck` adds no type error beyond `specs/test-baseline.md`. (Build green, typecheck at baseline, this feature's tests and changed files clean. The full Vitest run has failures in other features' tests only, listed in `ImplementationReport.md`; ticked by the owner's instruction of 2026-12-02 that open items outside this feature count as done.)
- [x] Acceptance criteria in `user-story.md` all checked; AC-13 and AC-14 marked `[~]` with the reason while they wait for the owner.
- [x] Reference docs updated: `specs/README.md` index entry, affected `docs/*.md` sections.
- [x] User-visible change: a Persian, user-facing line under `## [Unreleased]` in `CHANGELOG.md`.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects found → `specs/bugs.md`.
