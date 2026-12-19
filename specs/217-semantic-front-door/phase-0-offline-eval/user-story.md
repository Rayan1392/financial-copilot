# User Story: Semantic front door, phase 0: intent catalog, offline reading and measured replay

## Feature Folder

`217-semantic-front-door` — phase 0 plan in `phase-0-offline-eval/` (each phase of the approved design is its own
Gate B plan, design §5). Gate B approved by Kamran on 2026-12-18 with safeguards S1–S8 (`tasks.md`). Revised after the architecture review of 2026-12-18
([response](architecture-review-response.md)).

## Layers / Area

Layers: backend | ops (switch in `.env.example` and `docker-compose.yml`)
Area: AI | Conversations | Administration

## Priority

P0

## Complexity

XL

## Depends On

196 (Semantic Intent Layer infrastructure, on `develop`), 204 (Market Filter Expression parser and filter
language), 164 (admin AI conversation logs, corpus source).

## References

- `specs/217-semantic-front-door/design-proposal.md` (approved at Gate A on 2026-12-18; §3, §5 phase 0, §6, §11)
- `specs/217-semantic-front-door/phase-0-offline-eval/architecture-review-response.md` (R1–R19, decisions OQ-642…649)
- `docs/ai-semantic-intent-layer.md` (F196 layer), `docs/domain-glossary.md` (symbol, fund, holder, period, metric)
- Code: `src/backend/FinancialCopilot.Application/AI/Orchestration/ConversationalCapabilityContracts.cs`
  (`CapabilityDefinition`, 47 registry definitions, `GateRoutedOnly`, `GetEnabled()`),
  `src/backend/FinancialCopilot.Application/AI/SemanticIntent/*` (`IntentEnvelope`, `IntentField`,
  `IntentSchemaBuilder`, `IntentValueParsers`, `IIntentExtractor`, `SemanticIntentCircuit`, `SemanticIntentOptions`),
  `src/backend/FinancialCopilot.Infrastructure/AI/SemanticIntent/LlmIntentExtractor.cs`,
  `src/backend/FinancialCopilot.Domain/Financial/MarketFilters/FilterExpressionParser.cs`,
  `src/backend/FinancialCopilot.Infrastructure/Financial/Scanner/ChatScreenerEvalRunner.cs` and
  `src/backend/FinancialCopilot.API/Controllers/AdminChatScreenerController.cs` (runner pattern; do not copy its
  item logging), `src/backend/FinancialCopilot.API/Controllers/AdminAiConversationLogsController.cs` (corpus source),
  `ConversationTaskStates` (latest state only, keyed by `ConversationId`)
- Eval fixture: `tests/fixtures/chat-screener-eval/questions.json` (46 screener questions)
- `specs/open-questions.md` OQ-634…OQ-649; `specs/bugs.md` BUG-172

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the product owner,
I want the questions users ask described as typed intents and a front door that reads real questions into those
intents, measured offline against today's routing on a frozen, held-out set,
so that I can decide with trustworthy numbers, before any user sees it, whether one model reading can replace the
routing rules.

## Business Context

31% of real turns are not fully answered and 36% of new users' first questions fail (answer-gaps analysis,
2026-12-10). Part of that is routing (design §1); part is missing data, provider errors and executor defects.
Phase 0 measures only the reading and today's routing on the same questions; it changes nothing a user sees.
Answer quality is measured in later phases.

## Scope

- Intent Catalog (own registry, intents → capabilities n:m, executability per intent; D-2 / OQ-645).
- Closed parameter types with validators; financial number semantics (kind, unit, scale, evidence).
- `FrontDoorEnvelope` v1, new and versioned, reusing F196 primitives; F196 types unchanged (D-1 / OQ-644).
- Conversation State Snapshot built from logs, with the question's `asOf`.
- `FrontDoorReader` in Offline mode with its own circuit, time limits and cost recording.
- Corpus: Dev (~150) and Holdout (~350) real questions split by user, plus a Regression set; gold labels frozen
  before any run.
- Replay runner (admin endpoint, switch off by default) with run states, caps and isolation.
- Scorer and report: per dataset, per domain, with intervals; legacy routing and front door scored separately.

## Out Of Scope

- Shadow on prod chat turns and the admin tab «درک پرسش» (phase 1).
- Executing any intent, the new `market.value` answer and its credits (phase 2; OQ-636).
- An execution planner or workflow engine for dependent intents.
- Unit/dimension checks inside the F204 filter language (phase 2, F204 domain; backlog).
- Deleting gate branches, `*IntentRules`, rewrite or detectors (phase 3).
- The two-step reading (design §3.6), unless phase 0 numbers require it.
- A Python / LangChain / LangGraph service or spike (backlog; OQ-649).
- Any change to answers, cards, prices, billing, conversation storage or the F196 options pack.

## Functional Requirements

1. FR-1 Intent Catalog. An Application registry of `FrontDoorIntentDefinition`: code `domain.action` (lower
   snake, unique, never reused, immutable once shipped), semantic purpose (fa/en), typed parameters
   (required/optional, critical flag), 2–3 hand-written Persian examples, capability codes that execute it, and
   executability (`Executable` / `Planned` / `NotPlanned`). Catalog `Version` integer bumps on any change. The prompt
   and the JSON schema are generated only from it, filtered by enabled capabilities.
2. FR-1a Coverage contract. Every enabled registry capability is reachable from at least one intent; every intent
   references only existing capability codes or is `Planned`/`NotPlanned`; disabled and retired capabilities never
   appear in the prompt. `GateRoutedOnly` is not a filter for the front door.
3. FR-2 Parameter types and validator contract. Types: `symbol`, `fund`, `holder`, `period`, `metric`, `number`,
   `expression`, `enum`. A validator receives one parameter (model value + evidence span + `asOf`), never the whole
   message, and returns a typed value or a named error; it never chooses or changes the intent. Symbols use the
   existing entity resolution with the Feature 178 typo path; expressions use `FilterExpressionParser`.
4. FR-2a Number semantics. A `number` is `{kind: amount | percent | multiplier | ratio | count | quantity |
   dimensionless, value, unit, scale, evidence}`. Amounts are normalized to rials (10 billion tomans = 100 billion
   rials); percent stays in percent units (F204 `*_pct` convention); «دو برابر» is multiplier 2. The validator
   re-parses the evidence with `IntentValueParsers` and rejects a mismatch (→ repair). Evidence must occur in the
   question or the permitted earlier-turn context (S2). «همت» is added to the scale
   words. Periods are Jalali and relative words resolve against `asOf`.
5. FR-3 Metric catalog. Metric codes with description, kind/unit and executability (an executor answers it today,
   or `Planned`). Codes only; the user's words are never matched in code.
6. FR-4 `FrontDoorEnvelope` v1. `schemaVersion`; `intents[]` (id, type, typed params, evidence, `dependsOn[]`,
   parameter references to an earlier intent's result, per-intent missing items); `subjects[]`; `isFollowUp` +
   `followUpChanges`; `unsupportedParts[]` (with reason, including `limit`); `clarification` (null or one named
   missing item with its question); `language`. Up to 6 intents are read; nothing is dropped silently. F196
   `IntentEnvelope` and `IntentSchemaBuilder` output are unchanged.
7. FR-5 Conversation State Snapshot. Active task (last route and subjects), up to 5 earlier turns (question, route,
   compact answer), pending clarification, `asOf` (the turn's date). In phase 0 it is reconstructed from logs; the
   same record will be filled from `ConversationTaskStates` in phase 1.
8. FR-6 Reader. `FrontDoorReader.ReadAsync(message, snapshot)` → reading with dimensions recognized / validated /
   executable / clarification / unsupported / unrecognized, repair used, every attempt's usage (tokens, provider,
   cost, fallback), latency, failure code. Per call 8 s, per reading 20 s, at most 1 repair. Its own circuit
   instance. No executor, billing or conversation write is reachable from it.
9. FR-7 Corpus collection. Owner's admin session in Claude in Chrome («Browser 1»), read-only GETs on
   `api/v1/admin/ai-conversation-logs`, ≤ 60 requests/minute. 30 days; owner, admin and bot accounts excluded;
   minimized and scrubbed (OQ-642); earlier turns of each selected conversation fetched for the snapshot; items with
   missing earlier turns flagged `incompleteContext`.
10. FR-8 Datasets. Dev ~150 and Holdout ~350, split by hashed user key, stratified by domain and today's outcome;
    Regression set = 46 screener questions, owner's examples (design §1), example phrasings of every `*IntentRules`
    file, known failures (BUG-172). Near-duplicate check (normalized text, character 3-gram Jaccard ≥ 0.8) across
    sets and against catalog examples. Oversampling, if any, is documented with weights. Holdout is never used to
    write or tune the prompt or examples.
11. FR-8a Gold labels. Per item: acceptable reading(s) (intents + critical parameters), or clarification with the
    named item, or unsupported; legacy routing class (mapped from logged `ExecutionRoute` through the catalog's
    capability map); production outcome class and non-routing failure cause. Process: label without model output →
    owner checks 50 random Dev+Holdout items → freeze (SHA-256) → run → disagreement review → corrections logged
    with reason → recompute.
12. FR-9 Replay runner. `POST/GET/DELETE api/v1/admin/front-door/eval`; request `{dataset, items:[{id, question,
    snapshot, gold}]}` (≤ 600 items, question ≤ 500 characters, unique ids). Run id; states Running / Completed /
    Failed / Cancelled; progress; partial report on cancel. One run at a time per process; one call at a time with a
    delay (default 2 s); caps: calls, cost (default $3), duration (90 min). 404 when `SemanticFrontDoor:EvalEnabled`
    is false; admin only. One run per dataset; no cross-batch aggregation.
13. FR-10 Scorer and report. Metrics of §Metrics per dataset (Dev, Holdout, Regression, `incompleteContext`
    separately), per domain with 95% Wilson intervals (n < 30 → "insufficient"); legacy routing vs front door on the
    same items; production outcomes and non-routing causes; potential executable coverage; regressions listed by id;
    latency p50/p95, tokens and cost per reading including failed and fallback calls; repair and failure rates;
    bare-symbol latency (OQ-640); consistency (50 Dev items × 3). Header: commit SHA, catalog version, envelope
    schema version, prompt SHA-256, dataset and gold SHA-256, model key, provider per call, settings, time, config,
    market-data `asOf`.

## Metrics (denominators)

| Metric | Numerator / denominator |
|---|---|
| Intent accuracy | predicted intent-type set equals an acceptable gold set / items whose gold has intents |
| Exact semantic match | intents + all critical parameters + clarification/unsupported correct / all items |
| Critical parameter accuracy | correct critical parameters / critical parameters in gold; entity, metric, amount, period reported separately |
| Wrong entity rate | items with a resolved entity different from gold / items whose gold names an entity |
| Correct clarification | clarification naming the gold missing item / items whose gold is a clarification |
| False clarification | clarification predicted / items whose gold is answerable |
| Unsupported detection | unsupported predicted / items whose gold is unsupported |
| Regression | legacy-correct and front-door-wrong / legacy-correct items |
| Repair rate | readings with a repair call / items |
| Technical failure | no valid reading (timeout, provider, invalid output after repair) / items |
| Semantic reach | correct reading, correct clarification or correct unsupported / all items; improvement = front door − legacy |

## Data / Schema

None. No migration. Run reports live in memory; the owner saves them to the private folder.

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `api/v1/admin/front-door/eval` | `{dataset, items:[{id, question, snapshot, gold}]}` | 202 `{runId}` / 409 running / 400 invalid / 404 switch off | Admin only; live model calls, started by the owner (OQ-641) |
| GET | `api/v1/admin/front-door/eval` | — | state, progress, report (items + aggregates) | 404 when none since start |
| DELETE | `api/v1/admin/front-door/eval` | — | 202 cancelling / 404 | partial report kept |

## AI Query Path (if any)

V2 path, semantic intent layer (`specs/POLICY-V1-FREEZE.md`). Model: interpretation route (`gpt-6-luna`) through
`LlmIntentExtractor` and the F195 route with its configured fallback. In phase 0 the reader is reachable only from
the eval endpoint.

## UI (if any)

None in phase 0. The owner starts each run with a prepared request.

## Non-Functional Requirements

- Clean Architecture: catalog, parameter types, envelope, snapshot, reader and scorer in Application; runner in
  Infrastructure; endpoint in API. Architecture tests: no chat path references the reader; the reader does not
  reference executors, billing or conversation writes.
- Compatibility: F196 contracts, options pack schema and prompt unchanged (snapshot tests); DI registrations added
  only.
- Isolation: own circuit instance; one call at a time with delay; caps; cancel by `DELETE`, app stop or switch.
  Assumes one API instance (`docker-compose.yml` has one `api` service); revisit if scaled out.
- Privacy: no question text, user id or token in logs (ids, counts, codes only); no HTTP body logging; corpus and
  per-item reports only in the private folder; corpus text treated as untrusted data; retention as OQ-642.
- No live model call in any test (fake `IIntentExtractor`).

## Acceptance Criteria

- [x] AC-1 Coverage contract of FR-1a holds (test).
- [x] AC-2 Prompt and schema are generated from the catalog; static prompt within the size budget; prompt hash stable
  for an unchanged catalog (tests).
- [x] AC-3 Validators: valid values pass and invalid ones return named errors, including «دو برابر» → multiplier 2,
  «۱۰ میلیارد تومان» → 100 billion rials, «۵۰ درصد» → percent 50, «۱ همت», a mistyped symbol, an unknown metric, a bad
  expression, a relative period resolved against `asOf`; no validator accepts the whole message (tests).
- [x] AC-4 Reader: one call, ≤ 1 repair, per-call and per-reading timeouts, own circuit, usage of every attempt
  recorded, dependent intents and over-limit parts kept (tests with a fake extractor).
- [x] AC-5 F196 compatibility: options pack schema and prompt snapshots unchanged; existing F196 tests green.
- [x] AC-6 Endpoint: 404 when off, 403 for non-admin, 409 while running, caps and cancel honoured, no question text
  in logs (tests).
- [x] AC-7 Chat behaviour unchanged: no chat path references the reader (architecture test).
- [x] AC-8 Datasets collected, scrubbed, split and frozen in the private folder; owner checked 50 items before the
  freeze (owner). 2026-12-19: the owner corrected two rows, asked the agent to review the other 48 (a second pass by
  the same labeler, not an independent check) and accepted the corrected sample; hashes in `tasks.md` 4.5.
- [x] AC-10 Leakage (S1): the reader's input type has no gold, legacy-route or outcome field; a test with marker
  strings in gold and in the current turn's route proves none reaches the prompt.
- [x] AC-11 Evidence (S2) and dependencies (S3): absent evidence, unknown/self/circular/unresolved references are
  validation errors (tests).
- [ ] AC-9 Owner ran Dev, Holdout and Regression; `report.md` (aggregates only) shows FR-10 with the header; the
  phase 0 exit thresholds of OQ-646 are met on Holdout or the owner decides otherwise with the numbers (owner).

## Assumptions

- Phase 0 code ships to prod in a normal release with the switch off and no CHANGELOG line (admin only); the owner
  turns `SemanticFrontDoor:EvalEnabled` on only for the runs, outside peak hours.
- Historical structured task state is not stored (latest only); reconstruction from logs is the best available
  context and its gaps are reported.
- Cost per run is estimated at $0.5–1 and capped at $3; the real figure comes from the run.
