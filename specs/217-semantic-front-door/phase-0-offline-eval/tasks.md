# Tasks: Semantic front door, phase 0: intent catalog, offline reading and measured replay

Status: Gate A: Approved by Kamran on 2026-12-18 — plan proposed, Gate B not approved

## Feature Folder

`217-semantic-front-door` — `phase-0-offline-eval/`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done: 196 layer on `develop`, 204 parser, 164 admin logs.
- [ ] Read `user-story.md`, the design proposal and `docs/ai-semantic-intent-layer.md`.
- [ ] OQ-642 (corpus location) and OQ-643 (where the replay runs) answered by the owner.

## Implementation Tasks

### 1. Inventory and intent catalog (Application)

- [ ] 1.1 Inventory of the 47 registry definitions: enabled/retired, gate-routed, slots, what its executor needs as
  input, which `*IntentRules` file routes it today and that file's example phrasings. Output:
  `phase-0-offline-eval/capability-inventory.md`.
- [ ] 1.2 Parameter types (`symbol`, `fund`, `holder`, `period`, `metric`, `number`, `expression`, `enum`) as
  records with validators that return a typed value or a named error; reuse existing resolution (Feature 178 typo
  path, `FilterExpressionParser`, period data checks).
- [ ] 1.3 Executable metric catalog: metric codes some executor answers today, each with a short description.
- [ ] 1.4 `FrontDoorIntentDefinition` on `CapabilityDefinition`; intents for every enabled capability, including
  `market.value` (read only in phase 0); `IConversationalCapabilityRegistry.GetFrontDoorIntents()`.
- [ ] 1.5 Contract test: every enabled capability has ≥ 1 intent with 2–3 examples; disabled/retired have none
  (AC-1).

### 2. Envelope, prompt and reader (Application)

- [ ] 2.1 `IntentEnvelope` v2 fields (FR-4) and schema generation from the catalog (extend `IntentSchemaBuilder`).
- [ ] 2.2 Prompt builder: catalog + filter language + conversation state; stable prefix; size budget test (AC-2).
- [ ] 2.3 `FrontDoorReader` (Offline): one `IIntentExtractor` call, validation per parameter, ≤ 1 repair call,
  timeout, circuit, usage and latency (AC-4). Options section `SemanticFrontDoor` (`EvalEnabled=false`,
  `TimeoutMilliseconds=8000`, `MaxOutputTokens=1200`, `ModelKey`), validated at start.
- [ ] 2.4 Architecture/unit test: no chat path (dialogue gate, orchestrator) references the reader (AC-6).

### 3. Replay runner (Infrastructure + API)

- [ ] 3.1 `FrontDoorEvalRunner` on the `ChatScreenerEvalRunner` pattern: one run at a time, sequential with a
  configurable delay, cancellable, report in memory; logs ids and counts only.
- [ ] 3.2 Scorer: intent type match, parameter match per type, clarification correctness; totals and per domain
  for the front door and for today's outcome; regressions; latency p50/p95; tokens and cost; repair and failure
  rates; bare-symbol latency (FR-10).
- [ ] 3.3 `AdminFrontDoorEvalController` `POST/GET/DELETE api/v1/admin/front-door/eval`, admin only, 404 when off,
  request limits of FR-9 (AC-5).
- [ ] 3.4 `.env.example` + `docker-compose.yml`: `FRONT_DOOR_EVAL_ENABLED` → `SemanticFrontDoor__EvalEnabled`,
  default `false`.

### 4. Corpus and labels (agent; owner's browser session)

- [ ] 4.1 Owner creates the private folder of OQ-642 and opens `sapioai.ir/admin` in Claude in Chrome («Browser 1»).
- [ ] 4.2 Collect 30 days of turns through `GET api/v1/admin/ai-conversation-logs` (and turn details), ≤ 60
  requests/minute; exclude owner, admin and bot accounts; dedupe; keep ~500 spread over domains and outcomes, with
  the previous question of each conversation.
- [ ] 4.3 Add the 46 screener questions, the owner's examples (design §1) and the `*IntentRules` example phrasings
  from 1.1.
- [ ] 4.4 Label gold intents and today's outcome class (FR-8).
- [ ] 4.5 Build the run request file(s) (≤ 600 items each) in the private folder.

### 5. Run and report (owner starts the live calls, OQ-641)

- [ ] 5.1 Release with the switch off (normal release, no CHANGELOG line, no migration); the owner sets
  `FRONT_DOOR_EVAL_ENABLED=true` + `docker compose up -d api`, starts the run with the prepared request, and turns
  the switch off afterwards.
- [ ] 5.2 Owner checks 50 random items and every disagreement; labels corrected; scores recomputed (AC-7).
- [ ] 5.3 `phase-0-offline-eval/report.md`: aggregates only, the three owner examples, recommendation on one-call vs
  two-step reading and on bare-symbol latency (AC-8). Owner reviews: phase 0 exit.

### 6. Docs

- [ ] 6.1 `docs/ai-semantic-intent-layer.md`: front door section (catalog, parameter types, envelope v2, reader,
  eval endpoint).
- [ ] 6.2 `specs/README.md` entry for 217; `docs/handoff.md` switch table row.

## Tests

- [ ] Unit: parameter validators (AC-3), catalog contract (AC-1), prompt budget (AC-2), reader with fake extractor
  (AC-4), scorer on a small synthetic corpus.
- [ ] API: eval endpoint switch, role and limits (AC-5).
- [ ] Architecture: Application does not reference Infrastructure; no chat path references the reader (AC-6).
- [ ] No test calls a live model.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-7 and AC-8 by the owner).
- [ ] Reference docs updated (task 6).
- [ ] No CHANGELOG line (admin-only, switch off).
- [ ] No real question, label or per-item report in the repository.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.
