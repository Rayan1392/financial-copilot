# Tasks: Chat question understanding — slice 2

Status: Gate A: Approved by Kamran on 2026-12-02 for D7 — Gate B: Approved by Kamran on 2026-12-02 for D7 (task groups 0–4, 6, 7). D9 (task group 5) deferred by the owner: BUG-086 stays open until slice 2 is implemented and its effect on such questions is seen.

## Feature Folder

`178-chat-question-understanding` (slice 2; folder `slice-2-question-understanding/`)

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (D9 not in scope).
- [x] The features in `Depends On` are done (slice 1 definition of done is ticked).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [~] OQ-313 to OQ-315 answered, or the affected tasks are paused. (Open: OQ-313 belongs to D9, deferred; task 1.4 waits for OQ-315; OQ-314 implemented as proposed and still open.)

## Implementation Tasks

### 0. Evidence

- [x] 0.1 Write `evidence/stored-turn.sql` that reads the stored assistant payload of the «عملکرد کحافظ» turn
  (conversation `9eb35ff9-0e76-4674-acad-06bb0c7d308a`) without personal data: outcome, reason, which result blocks are
  present (`comprehensiveAnalysisResult`, `symbolLookupTable`, …), the clarification text and the length of `Content`.
  The owner runs it; the result decides D9's first case (assumption 1). (Done: `evidence/stored-turn.sql`; the owner runs it.)
- [~] 0.2 Reproduce BUG-086 in an integration test with fake model and fake tools (lookup clarification + analysis
  posts) and record which text the chat would show, before and after slice 2 (the owner reviews it before D9). (Deferred with D9 by the owner, 2026-12-02.)
- [x] 0.3 Record the current prompt size and the tokens of a typical interpreted message (from the fake request) in
  `evidence/prompt-baseline.md`.

### 1. Prompt v3 (D7a, requirements 1, 2, 4)

- [x] 1.1 `CapabilityPromptSection` (Application): built from the registry per registry version; code, Persian
  alias(es), first Persian and English example; cached string.
- [x] 1.2 `LlmQueryInterpretationProposalProvider` uses it under `PromptV3Enabled`; the v2 prompt stays for the switch.
- [x] 1.3 Request-word line in the prompt; budget test (requirement 2).
- [~] 1.4 Persian examples added for vague words per OQ-315. (Paused: waits for OQ-315.)

### 2. Catalog facts (D7b, requirement 3)

- [x] 2.1 `IQueryInterpretationProposalProvider.ProposeAsync` receives the slice 1 `SymbolGrounding` (optional
  parameter; callers without it unchanged).
- [x] 2.2 Facts section builder: exact mentions with names; up to three candidates per typo word; 6-line cap.

### 3. Schema v3 and model correction (D7c, requirements 5, 6)

- [x] 3.1 `QueryInterpretationProposal_v3` contract with `correctedText`; parser keeps v2 validation.
- [x] 3.2 Correction rule in `SymbolGroundingArbitration` (requirement 6); ignored corrections logged.
- [x] 3.3 Resolver / guidance: the model's symbol first in "did you mean" when slice 1 asks.

### 4. Second attempt (D7d, requirements 7–12)

- [x] 4.1 Port `IQuestionRewriteProvider` (Application) and the LLM implementation on `IAiModelExecutionService`
  with contract `QuestionRewrite_v1`; own workload kind for usage. (Deviation: reuses `ScannerParsing`; report deviation 1.)
- [x] 4.2 Rewrite validation (requirement 8).
- [x] 4.3 Gate integration: trigger conditions (requirement 7), one-attempt marker, time limit (requirement 10),
  fallback to the first reply.
- [x] 4.4 `QuestionRewrite` on `ValidatedQueryFrame`, `AssistantMessagePayload`, `AiQueryResponse`, HTTP contracts,
  mapper. (Deviation: on `AiQueryRequest`, not the frame; report deviation 5.)
- [~] 4.5 Billing: failed attempt free; answered turn charged as its capability; rewrite tokens in usage. (Failed attempt free and rewrite tokens in usage: done. Tariff of the rewritten capability: OQ-316, see report deviation 6.)

### 5. Agent path repair (D9, requirement 13) — deferred by the owner on 2026-12-02; not in this implementation

- [ ] 5.1 Tool clarification texts never become the reply or `clarificationMessage` shown to the user.
- [ ] 5.2 Another tool's data answers the turn: card + source; prose only when the consistency check passes.
- [ ] 5.3 Otherwise Persian reply with up to three capability buttons for the resolved company.

### 6. Channels

- [x] 6.1 Web: rewrite notice above the answer (`message-list.tsx`), types and mapper (`chat.functions.ts`,
  `assistant-block-mapper.ts`).
- [x] 6.2 Telegram: notice prepended (`TelegramAssistantResponseRenderer`).

### 7. Configuration and observability

- [x] 7.1 `QuestionUnderstanding` options with validation on start; `appsettings.json` section.
- [x] 7.2 Log lines (second attempt, ignored correction); SQL for counts and token cost in
  `docs/sql-queries/178-symbol-understanding.sql`. (Token cost of an attempt is in the log line only; the SQL counts stored rewrites.)
- [x] 7.3 Live evaluation script `scripts/ai/178-slice2-live-eval.*` for the owner (reads questions from a file, prints
  route, entity, rewrite and tokens; never run by the agent).

## Tests

- [x] Unit: prompt section (content, stability, budget), facts section, v3 parsing, correction rule, rewrite
  validation, trigger conditions, one-attempt guard, notices, switches. Fake model only.
- [x] Integration (endpoint, fake model): AC-04 to AC-11; existing routing suites unchanged.
- [x] Frontend: rewrite notice (web), old payloads unchanged.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
  `specs/test-baseline.md`. (Failures of the full run pass alone, except BUG-087, flaky, Feature 133; see the report.)
- [x] In `src/frontend`: `npm run lint`, `npm run test` and `npm run build` green; `npm run typecheck` adds no error. (Lint clean on the changed files, build green, typecheck at the baseline 37. The full Vitest run fails only outside this feature, the same files as in slice 1's run; see the report.)
- [~] Acceptance criteria in `user-story.md` all checked; AC-12 `[~]` until the owner's live run. (AC-04 `[~]` for the tariff, OQ-316; AC-09/AC-10 belong to the deferred D9.)
- [x] Reference docs updated: `specs/README.md`, `docs/domain-glossary.md` (question rewrite), design-proposal status.
- [x] User-visible change: a Persian line under `## [Unreleased]` in `CHANGELOG.md` with the switch keys.
- [x] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.
