# Tasks: Free-Form Questions Reach Gate-Routed Answers

Status: Gate A: Approved by Kamran on 2026-12-07 — plan proposed, Gate B not approved

## Feature Folder

`189-free-form-question-routing`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done (178 slice 2, 184 tasks ticked).
- [ ] Read `user-story.md`, the references it lists, and `docs/architecture.md` (dialogue gate, follow-ups).
- [ ] No open question in `specs/open-questions.md` blocks this spec (OQ-399 meaning words reviewed at Gate B).

## Implementation Tasks

### 1. Rewrite targets on the capability definitions (Application)

- [ ] Add `RewriteTarget` to `CapabilityDefinition` (default false); set it on the 13 answers in requirement 1.
- [ ] Add the approved Persian meaning words as `fa` aliases on those definitions (gate-routed definitions only, so the
      deterministic interpreter and guidance, which read `GetEnabled()`, are unaffected).
- [ ] `IConversationalCapabilityRegistry.GetRewriteTargets()`: enabled definitions with `RewriteTarget`.

### 2. Rewrite prompt (Application, `QuestionUnderstandingContracts.cs`)

- [ ] `QuestionRewriteRequest` gets `IReadOnlyCollection<string> OfferedTargets`.
- [ ] `CapabilityPromptSection.BuildRewriteTargets(registry, offered)`: one line per offered target (code, meaning
      words, «Persian example»); cached by registry version + offered codes; `RewriteTokenBudget`.
- [ ] `LlmQuestionRewriteProvider.SystemPrompt` appends the section and the instructions of requirements 2, 7 and the
      «ارزان» rule; the existing first part is unchanged.

### 3. Gate (Application, `ConversationDialogueGate`)

- [ ] Compute offered targets from `capabilityAvailability.EvaluateForV2(route, code)` once per rewrite and pass them.
- [ ] `SecondAttemptApplies`: add the missing-share case (detected capability has a required `symbol` slot and entity is
      `Missing`); carry `SecondAttemptReason` (`not_understood` | `missing_share`).

### 4. Follow-ups (Application, `FollowUps/`)

- [ ] `GreenValueBuyersFollowUpProvider`: on an answered green-value card, suggest the other green-value question when
      that answer is available; register it in the pipeline with an order before the generic single-symbol provider.

### 5. Telemetry (Infrastructure)

- [ ] Extend the "Question rewrite" log line with `RewriteTargetsOffered` and `SecondAttemptReason`.

### 6. Paraphrase set and evaluation

- [ ] `tests/fixtures/free-form-routing/paraphrases.json`: ≥ 5 Persian paraphrases each for green holders, green funds,
      fund portfolio, shareholder holdings, fund category list, valuation gauges, each with its expected capability.
- [ ] Opt-in live evaluation (integration test, skipped unless `SAPIO_LIVE_REWRITE_EVAL=1` and a provider key are set)
      that runs each paraphrase through the real rewrite + gate and prints the hit rate per answer.

## Tests

- [ ] Unit: AC-1 (fake rewrite → green holders answer + notice), AC-2 (switch off → no line), AC-3 (help and
      unavailable topic never offered), AC-4 (round trip of every target's example through the gate), AC-5
      (interpretation prompt snapshot unchanged), AC-6 (missing share: one rewrite, unchanged → same "which share?"),
      AC-7 (`added_symbol` still discards), AC-8 (follow-up both ways and switch off), AC-9 (budgets).
- [ ] Existing Feature 178, 180, 182, 184, 187 test suites stay green (no fixed rule or order changed).
- [ ] AC-10: run the live evaluation once and record the hit rates in `user-story.md`.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria AC-1 to AC-10 checked; AC-11 left for the owner after release.
- [ ] Reference docs updated: `specs/README.md` index entry, `docs/architecture.md` (gate-routed answers are offered
      to the rewrite, not to the interpreter), `docs/domain-glossary.md` (rewrite target).
- [ ] User-visible change: a Persian line under `## [Unreleased]` in `CHANGELOG.md`.
- [ ] OQ-398 admin filter → `specs/backlog.md`; new questions → `specs/open-questions.md`.
