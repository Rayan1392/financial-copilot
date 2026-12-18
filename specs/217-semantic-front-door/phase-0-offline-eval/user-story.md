# User Story: Semantic front door, phase 0: intent catalog, offline reading and measured replay

## Feature Folder

`217-semantic-front-door` — phase 0 plan in `phase-0-offline-eval/` (each phase of the approved design is its own
Gate B plan, design §5).

## Layers / Area

Layers: backend | ops (switch in `.env.example` and `docker-compose.yml`)
Area: AI | Conversations | Administration

## Priority

P0

## Complexity

L

## Depends On

196 (Semantic Intent Layer infrastructure, on `develop`), 204 (Market Filter Expression parser and filter
language), 164 (admin AI conversation logs, corpus source).

## References

- `specs/217-semantic-front-door/design-proposal.md` (approved at Gate A on 2026-12-18; §3, §5 phase 0, §6, §11)
- `docs/ai-semantic-intent-layer.md` (F196 layer), `docs/domain-glossary.md` (symbol, fund, holder, period, metric)
- Code: `src/backend/FinancialCopilot.Application/AI/Orchestration/ConversationalCapabilityContracts.cs`
  (`CapabilityDefinition`, 47 registry definitions, `GateRoutedOnly`, `GetEnabled()`),
  `src/backend/FinancialCopilot.Application/AI/SemanticIntent/*` (`IntentEnvelope`, `IntentSchemaBuilder`,
  `IntentValidator`, `IIntentExtractor`, `SemanticIntentCircuit`, `SemanticIntentOptions`),
  `src/backend/FinancialCopilot.Domain/Financial/MarketFilters/FilterExpressionParser.cs`,
  `src/backend/FinancialCopilot.Infrastructure/Financial/Scanner/ChatScreenerEvalRunner.cs` and
  `src/backend/FinancialCopilot.API/Controllers/AdminChatScreenerController.cs` (pattern for the replay runner),
  `src/backend/FinancialCopilot.API/Controllers/AdminAiConversationLogsController.cs` (corpus source)
- Eval fixture: `tests/fixtures/chat-screener-eval/questions.json` (46 screener questions)
- `specs/open-questions.md` OQ-634…OQ-643; `specs/bugs.md` BUG-172

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the product owner,
I want every capability described as typed intents and a front door that reads real questions into those intents,
measured offline against today's pipeline,
so that I can decide with numbers, before any user sees it, whether one model reading can replace the routing rules.

## Business Context

31% of real turns are not fully answered and 36% of new users' first questions fail (answer-gaps analysis,
2026-12-10), because routing is decided by fixed rules before any model reads the question (design §1). Phase 0
builds the reading and measures it; it changes nothing that a user sees.

## Scope

- Intent catalog: every enabled capability declares one or more intent types with a description, typed parameters
  and 2–3 examples, owned by the capability registry. Disabled and retired capabilities are left out; nothing is
  hidden (no `GateRoutedOnly` filter for the front door).
- Closed parameter types with code validators: `symbol`, `fund`, `holder`, `period`, `metric` (code from the
  executable metric catalog), `number`, `expression` (F204), `enum`.
- `IntentEnvelope` v2 (design §3.2) and its JSON schema; prompt built from the catalog, the filter language and the
  conversation state (active task, pending question).
- `FrontDoorReader` in **Offline** mode: one structured call through the existing `IIntentExtractor` port, code
  validation of every parameter, at most one repair call. It reads; it does not execute and is not wired to chat.
- Corpus: ~500 real prod questions (30 days, owner, admins and bots excluded) with today's route and outcome, plus
  the 46 screener questions, the owner's examples (design §1) and the example phrasings of every `*IntentRules`
  file. Gold intents labelled by the agent; the owner checks 50 random questions plus every disagreement (OQ-637).
- Replay runner: admin endpoint that reads a corpus with the front door and scores it against gold and against
  today's outcome; switch off by default (OQ-643).
- Report: reach, wrong route, regression, latency p50/p95, cost per turn, repair rate, failure rate, per domain and
  for bare-symbol messages (OQ-640).

## Out Of Scope

- Shadow on prod chat turns and the admin tab «درک پرسش» (phase 1).
- Executing any intent, the new `market.value` answer and its credits (phase 2; OQ-636).
- Deleting gate branches, `*IntentRules`, rewrite or detectors (phase 3).
- The two-step reading (domain, then intents): designed only if the phase 0 numbers require it (design §3.6).
- Any change to answers, cards, prices or billing.

## Functional Requirements

1. FR-1 Intent catalog. `CapabilityDefinition` gains `FrontDoorIntents` (intent type code, Persian and English
   description, typed parameters with required/optional, 2–3 Persian examples). `IConversationalCapabilityRegistry`
   gains `GetFrontDoorIntents()`: every `Enabled` capability's intents, including gate-routed ones. A contract test
   fails when an enabled capability has no intent or an intent has no example. The catalog is the only owner of the
   intent list; the prompt and the JSON schema are generated from it.
2. FR-2 Parameter types. A closed set of parameter types, each with a validator in code that returns a typed value or
   a named error: `symbol` (existing entity resolution with the Feature 178 typo path), `fund`, `holder`, `period`
   (Jalali month/quarter/year and relative words, checked against data), `metric` (code exists in the executable
   metric catalog), `number` (the model gives the normalized value and the evidence span; code checks range),
   `expression` (`FilterExpressionParser`), `enum` (closed values of the intent). Validators never choose the
   intent.
3. FR-3 Executable metric catalog. One list of metric codes that some executor can answer today (statement,
   valuation, monthly activity and F204 market metrics such as trade value and average volume), each with a
   description for the prompt. Codes only; the user's words are never matched in code.
4. FR-4 Envelope v2. Extends F196's `IntentEnvelope` with: `intents[]` (type, typed params, evidence span),
   `subjects[]`, `isFollowUp` + `followUpChanges`, `unsupportedParts`, `clarification` (null or one named missing
   item with its question), `language`. Up to 3 intents per turn (F196 OQ-462).
5. FR-5 Prompt. Built from the catalog, the filter language and the context; a stable prefix (prompt cache) and a
   size budget test (≤ 8,000 tokens estimated for the static part; output ≤ 1,200 tokens).
6. FR-6 Reader. `FrontDoorReader.ReadAsync(message, conversationState)` → reading (envelope, validation results,
   repair used, usage, latency, failure code). One call; on a fixable validation error one repair call with the
   error text; timeout from options (default 8 s); `SemanticIntentCircuit` guards failures. No executor is called.
7. FR-7 Corpus collection (agent, owner's browser session). Read-only GETs on
   `api/v1/admin/ai-conversation-logs` at most 60/minute (OQ-639). For each turn: question, previous question of
   the same conversation (follow-up context), today's capability/route, status, outcome reason, answer kind.
   Stored only outside the repository (OQ-642).
8. FR-8 Gold labels. For each corpus item: expected intent(s) with parameters, or `clarification` with the named
   missing item, or `unsupported`; and today's outcome class: answered right / wrong route / generic clarification /
   "not recognised" / error.
9. FR-9 Replay runner. `POST api/v1/admin/front-door/eval` with `{items:[{id, question, previous?, gold, today}]}`
   (at most 600 items, question ≤ 500 characters, unique ids); `GET` returns the running or last report;
   `DELETE` cancels. One run at a time, paced, cancellable, report in memory. Returns 404 when
   `SemanticFrontDoor:EvalEnabled` is false. Admin role only. Logs carry ids and counts, never question text.
10. FR-10 Scoring and report. Per item: intent type match, parameter match per type, clarification correctness.
    Totals and per domain: front door reach, wrong route, regressions (today right, front door wrong), today's
    reach on the same items, latency p50/p95, tokens and cost per turn, repair rate, failure rate, bare-symbol
    latency. The committed `report.md` holds aggregates and synthetic or owner examples only.

## Data / Schema

None. No migration. The eval report lives in memory, like the chat screener eval.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `api/v1/admin/front-door/eval` | `{items:[{id, question, previous?, gold, today}]}` | 202 started / 409 running / 400 invalid / 404 switch off | Admin only; live model calls, started by the owner (OQ-641) |
| GET | `api/v1/admin/front-door/eval` | — | running or last report (items + aggregates) | 404 when none since start |
| DELETE | `api/v1/admin/front-door/eval` | — | 202 cancelling / 404 | |

## AI Query Path (if any)

V2 path, semantic intent layer (`specs/POLICY-V1-FREEZE.md`). Model: the interpretation route (`gpt-6-luna`), with
the configured provider fallback (F195). In phase 0 the reader is reached only from the eval endpoint; chat turns
are untouched.

## UI (if any)

None in phase 0 (the admin tab is phase 1). The owner starts the run with a prepared request (OQ-641).

## Non-Functional Requirements

- Clean Architecture: catalog, parameter types, envelope, reader and scorer in Application; extractor adapter
  already in Infrastructure; endpoint in API. Architecture tests stay green.
- No live model call in any test (fake `IIntentExtractor`).
- Timeout per call 8 s; run pacing so that a 600-item run cannot starve chat traffic (sequential, configurable
  delay); cancellation honoured.
- No question text, user id or token in logs; the corpus and per-item report never enter the public repository.

## Acceptance Criteria

- [ ] AC-1 Every enabled registry capability has at least one front-door intent with examples; disabled and retired
  ones have none in the prompt (contract test).
- [ ] AC-2 The prompt and the JSON schema are generated from the catalog; the static prompt is within the size
  budget (test).
- [ ] AC-3 Each parameter type validator accepts valid values and returns a named error for invalid ones (unit tests,
  including «دو برابر» as number 2 with its evidence, a mistyped symbol, an unknown metric code, a bad expression).
- [ ] AC-4 The reader makes one call, at most one repair call, and returns a failure code on timeout or invalid
  output (unit tests with a fake extractor).
- [ ] AC-5 With the switch off the eval endpoint returns 404; with it on, a non-admin gets 403; one run at a time
  (endpoint tests).
- [ ] AC-6 Chat behaviour is unchanged: no chat path references the front door (architecture or unit test).
- [ ] AC-7 Corpus of ~500 real questions plus the fixed sets is collected and labelled, stored outside the repo;
  the owner checked 50 random items and all disagreements (owner).
- [ ] AC-8 The owner ran the replay on prod; `report.md` shows the metrics of FR-10 for the front door and for
  today's pipeline, per domain, including the three owner examples of design §1 (owner reviews the report: phase 0
  exit criterion).

## Assumptions

- Phase 0 code ships to prod in a normal release with the switch off and no CHANGELOG line (admin only); the owner
  turns `SemanticFrontDoor:EvalEnabled` on only for the run.
- "Today's outcome" is taken from the logged turn (what the user actually got), not re-run.
- About 500 questions × ~8K input tokens costs about $0.5–1 per run on the interpretation route.
