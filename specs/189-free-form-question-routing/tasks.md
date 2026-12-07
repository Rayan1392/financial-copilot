# Tasks: Free-Form Questions Reach Gate-Routed Answers

Status: Gate A: Approved by Kamran on 2026-12-07. Gate B: Approved by Kamran on 2026-12-07 (decision card «تأیید Gate B»; OQ-398 → backlog, OQ-399 meaning words as drafted)

## Feature Folder

`189-free-form-question-routing`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (178 slice 2, 184 tasks ticked).
- [x] Read `user-story.md`, the references it lists, and `docs/architecture.md` (dialogue gate, follow-ups).
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-399 meaning words reviewed at Gate B).

## Implementation Tasks

### 1. Rewrite targets on the capability definitions (Application)

- [x] Add `RewriteHints` to `CapabilityDefinition` (`IsRewriteTarget` = gate-routed with hints); set on the 13 answers in requirement 1.
- [x] Add the approved Persian meaning words as `RewriteHints` (not aliases: aliases must be unique across the catalog
      and feed other readers).
- [x] `GetRewriteTargets()` extension on `IConversationalCapabilityRegistry`: enabled rewrite targets.

### 2. Rewrite prompt (Application, `QuestionUnderstandingContracts.cs`)

- [x] `QuestionRewriteRequest` gets `IReadOnlyCollection<string> OfferedTargets`.
- [x] `CapabilityPromptSection.BuildRewriteTargets(registry, offered)`: one line per offered target (code, meaning
      words, «Persian example»); cached by registry version + offered codes; `RewriteTokenBudget`.
- [x] `LlmQuestionRewriteProvider.SystemPrompt` appends the section and the instructions of requirements 2, 7 and the
      «ارزان» rule; the existing first part is unchanged.

### 3. Gate (Application, `ConversationDialogueGate`)

- [x] Compute offered targets from `capabilityAvailability.EvaluateForV2(route, code)` once per rewrite and pass them.
- [x] `SecondAttemptApplies`: add the missing-share case (detected capability has a required `symbol` slot and entity is
      `Missing`); carry `SecondAttemptReason` (`not_understood` | `missing_share`).

- [x] Screener turns (OQ-400): one rewrite, kept only when an offered gate-routed answer takes it
      (`requiredTargets`, returns before any state is written).

### 4. Follow-ups (Application, `FollowUps/`)

- [x] `GreenValueBuyersFollowUpProvider`: on an answered green-value card, suggest the other green-value question when
      that answer is available; register it in the pipeline with an order before the generic single-symbol provider.

### 5. Telemetry (Infrastructure)

- [x] Extend the "Question rewrite" log line with `RewriteTargetsOffered` and `SecondAttemptReason`.

### 6. Paraphrase set and evaluation

- [x] `tests/fixtures/free-form-routing/paraphrases.json`: ≥ 5 Persian paraphrases each for green holders, green funds,
      fund portfolio, shareholder holdings, fund category list, valuation gauges, each with its expected capability.
- [x] Opt-in live evaluation (`FreeFormRewriteLiveEvaluation189Tests`, skipped unless `SAPIO_LIVE_REWRITE_EVAL=1`; provider via `AiModelProviders__…` env vars)
      that runs each paraphrase through the real rewrite + gate and prints the hit rate per answer.

## Tests

- [x] Unit: AC-1 (fake rewrite → green holders answer + notice), AC-2 (switch off → no line), AC-3 (help and
      unavailable topic never offered), AC-4 (round trip of every target's example through the gate), AC-5
      (interpretation prompt snapshot unchanged), AC-6 (missing share: one rewrite, unchanged → same "which share?"),
      AC-7 (`added_symbol` still discards), AC-8 (follow-up both ways and switch off), AC-9 (budgets).
- [x] Existing Feature 178, 180, 182, 184, 187 test suites stay green (no fixed rule or order changed).
- [~] AC-10: run the live evaluation once (needs a provider key; not available in the cloud session) and record the hit rates in `user-story.md`.

## Definition Of Done

- [x] Unit (7,031: 4 fail, 2 in the baseline, 2 `TelegramAssistantResponseRenderer089Tests` also fail on develop b05bc26 in this
      environment) and architecture (45) tests run; related integration tests (F121 follow-ups, F178 rewrite endpoints)
      pass except `Greeting_KeepsItsSampleQuestions`, which also fails on develop b05bc26. PostgreSQL tests skipped (no Docker).
- [x] Acceptance criteria AC-1 to AC-9 checked; AC-10 built, first run pending; AC-11 left for the owner after release.
- [x] Reference docs updated: `specs/README.md` index entry, `docs/architecture.md` (gate-routed answers are offered
      to the rewrite, not to the interpreter), `docs/domain-glossary.md` (rewrite target).
- [x] User-visible change: a Persian line under `## [Unreleased]` in `CHANGELOG.md`.
- [x] OQ-398 admin filter → `specs/backlog.md`; new questions → `specs/open-questions.md`.
