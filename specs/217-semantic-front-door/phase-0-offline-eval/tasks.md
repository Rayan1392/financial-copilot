# Tasks: Semantic front door, phase 0: intent catalog, offline reading and measured replay

Status: Gate B: Approved by Kamran on 2026-12-18 («Feature 217 — Phase 0: Final Architecture Approval», verdict GATE_B_APPROVED; OQ-642…649 approved, D-1/D-2 approved, final safeguards S1–S8 added below)

## Feature Folder

`217-semantic-front-door` — `phase-0-offline-eval/`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [x] D-1 and D-2 (OQ-644, OQ-645) approved and the design proposal's §3.1/§3.2 wording updated.
- [x] OQ-642, OQ-643, OQ-646…OQ-649 answered.
- [ ] The features in `Depends On` are done: 196 layer on `develop`, 204 parser, 164 admin logs.
- [ ] Read `user-story.md`, `architecture-review-response.md`, the design proposal and `docs/ai-semantic-intent-layer.md`.

## Final safeguards (Gate B conditions, 2026-12-18)

- S1 Leakage: gold labels, expected parameters, the current turn's legacy route and production outcome reach only the
  scorer. The reader gets the question and the snapshot of **earlier** turns only (task 3.1, AC-10).
- S2 Evidence: every parameter's evidence must occur in the question or in the permitted earlier-turn context
  (normalized text); a parsable but absent evidence is a validation error (task 1.3, AC-3).
- S3 Catalog consistency: `Planned`/`NotPlanned` intents stay readable and are never reported as executable; filtering
  disabled capabilities never removes them. Dependency references: unknown, self, circular or unresolved references
  are validation errors; nothing is executed (tasks 1.2, 2.4, AC-1, AC-4).
- S4 «همت» in the shared parser: F196 and options tests stay green; an explicit regression test pins existing parses
  (task 1.4, AC-5).
- S5 Budget: every provider call (first, repair, fallback) counts towards the cost cap and pacing (task 3.1, AC-6).
- S6 Earlier assistant answers in the corpus get the same scrubbing and retention as questions (task 4.2).
- S7 The owner saves each report (GET) to the private folder before turning the switch off or restarting the API
  (task 5).
- S8 Final evaluation on the frozen Holdout with a frozen prompt; if Holdout findings are later used to tune the prompt
  or catalog, that Holdout is marked contaminated and a new independent set is built for the next measurement (task 5).

## Implementation Tasks

### 1. Inventory, catalog and parameters (Application)

- [x] 1.1 Inventory of the 47 registry definitions → `capability-inventory.md`: proposed intent, purpose, parameters,
  capability, executor, executable today, dependencies, overlaps/ambiguities, routing `*IntentRules` file and its
  example phrasings.
- [x] 1.2 `FrontDoorIntentCatalog` (FR-1): intent definitions, naming rules, `Version`, capability map,
  executability; `market.value` as `Planned`. Coverage contract test (AC-1).
- [x] 1.3 Parameter types and validators (FR-2): one-parameter contract; entity resolution with the F178 typo path;
  `FilterExpressionParser`; Jalali periods against `asOf`. Test that no validator takes the message (AC-3).
- [x] 1.4 Number semantics (FR-2a): kind/value/unit/scale/evidence; rials normalization; evidence re-parse with
  `IntentValueParsers`; add «همت» to its scale words (F196 tests stay green).
- [x] 1.5 Metric catalog with kind/unit and executability (FR-3).

### 2. Envelope, snapshot, prompt and reader (Application)

- [x] 2.1 `FrontDoorEnvelope` v1 and its schema builder (FR-4); F196 types untouched.
- [x] 2.2 `ConversationStateSnapshot` record (FR-5) and its prompt rendering.
- [x] 2.3 Prompt builder: catalog + filter language + snapshot + `asOf`; stable prefix; size budget; SHA-256 hash
  (AC-2).
- [x] 2.4 `FrontDoorReader` (FR-6): own `SemanticIntentCircuit` instance, per-call 8 s / per-reading 20 s, ≤ 1
  repair, usage of every attempt, reading dimensions. Options `SemanticFrontDoor` validated at start (AC-4).
- [x] 2.5 Compatibility: snapshot tests of the options pack schema and prompt (AC-5).
- [x] 2.6 Architecture tests: no chat path references the reader; the reader references no executor, billing or
  conversation write (AC-7).

### 3. Replay runner and scorer (Infrastructure + API)

- [x] 3.1 `FrontDoorEvalRunner` (FR-9): run id, states, progress, partial report; one run per process; one call at a
  time with delay; caps (calls, cost, duration); cancel; logs ids/counts/codes only (not the screener runner's item
  log).
- [x] 3.2 Scorer (FR-10, §Metrics): per dataset, per domain, Wilson intervals, legacy vs front door, regressions,
  latency, tokens and cost, repair/failure, bare-symbol latency, consistency.
- [x] 3.3 `AdminFrontDoorEvalController` `POST/GET/DELETE api/v1/admin/front-door/eval` (AC-6).
- [x] 3.4 `.env.example` + `docker-compose.yml`: `FRONT_DOOR_EVAL_ENABLED` → `SemanticFrontDoor__EvalEnabled`,
  default `false`; caps as options.
- [x] 3.5 Report header fields (FR-10).

### 4. Corpus, datasets and gold (agent; owner's browser session)

- [x] 4.1 Private folder created outside the repository; the owner signed in to `sapioai.ir/admin` in the desktop
  app's built-in browser (deviation: not Claude in Chrome).
- [~] 4.2 Collected turns from 2026-11-18 (≤ 60 GET/min, read-only), user rows only, questions and earlier assistant
  answers scrubbed in the page before leaving the browser (S6), last 3 earlier turns per item, `incompleteContext`
  flagged. Open: owner confirms whether the three heaviest accounts are staff or test accounts.
- [x] 4.3 Dev 142 / Holdout 340 by hashed turn order with Holdout users disjoint from Dev users, at most 10 turns a
  user; Regression 88 (screener fixtures, the owner's examples, hand-written phrasings); near-duplicates dropped
  across sets and against catalog examples (16). Not-Answered turns oversampled to about half of the new Holdout;
  population weights recorded privately.
- [x] 4.4 Gold labeled by the agent from the question and earlier turns only (no model output); legacy routes mapped
  through the capability map. Labeling and legacy-class rules are in the private folder's README.
- [x] 4.5 Owner checks 50 random Dev+Holdout labels; corrections; freeze (SHA-256) (AC-8). 2026-12-19: the owner
  corrected «… را تفسیر کن» (BUG-173, 20 labels); at the owner's request the agent reviewed the other 48 rows and found
  advice and forecast questions labeled unsupported although the catalog offers `advice.personal` (27 labels
  relabeled). The owner accepted the corrected sample and froze the labels («Accept and freeze», 2026-12-19). Later
  label changes (task 5.4) are logged in the private folder and change the gold hash. Frozen hashes (SHA-256):

  | Set | Items | datasetHash | goldHash |
  |---|---|---|---|
  | dev | 142 | `670b0522abd46708af2713394af66af74dbf87e640c91555c2721139074f01c7` | `7323385171d5bbae164e25afcd0a762a5e52a18a9c138485166eef5e43595f8d` |
  | holdout | 340 | `5af2078f65010349a8eb2c5e6ac2db8e667add6c8d006b2f58b0605bf2666efe` | `0e64f03bc1a0ab3c69e4f3131bed68140cde966b0f1f003aff0ab1816c4da4b1` |
  | regression | 88 | `e027c4ca72291351dcdbb47088da31068848b7addba1f4f6aa7b64948b550cd5` | `d91ec9c35b80e1a0f0b9153d91e379b5a2863a6cf454a8638df08b3a09a4c222` |
  | consistency | 50 × 3 | `c134810752e69a43548f7d387667cdbba08f5a26f112c7ca6450bc06057680a0` | `3c18bc8da258e26fb102e40dcee660196f724d9e956653378715c6c5fe6a0755` |
- [x] 4.6 One request file per dataset (dev, holdout, regression, consistency 50 × 3), checked against the catalog
  and the request limits. Cost cap per run is `FRONT_DOOR_EVAL_MAX_COST_USD` (owner: $2 for the Holdout run, OQ-653); check the Dev
  report's cost per item first.

### 5. Runs and report (owner starts live calls, OQ-641)

- [x] 5.1 Release with the switch off (normal release, no CHANGELOG line, no migration). Tagged in v2.9.0, whose
  deploy was cancelled (BUG-174); reached production with v2.10.0 on 2026-12-19.
- [x] 5.2 Owner turns the switch on, runs Dev; prompt and examples may be tuned on Dev only. 2026-12-19: the owner
  turned the switch on (cap $2) and started a first run from the browser console, lost when the v2.11.0 deploy
  restarted the API (reports live in memory); a 2-item smoke run then checked the path. At the owner's request
  («تست تا سقف 2 دلاری انجام بده», OQ-641) the agent ran Dev from the owner's admin session in the desktop app's
  browser: 142 items, $0.93. No prompt or example was tuned (same prompt hash in every run).
- [x] 5.3 Owner runs Holdout and Regression once with the frozen prompt (S8); then the consistency subset; saves every
  report to the private folder (S7); switch off. 2026-12-19, agent at the owner's request: cap raised to $3 for
  Holdout (owner's answer to OQ-653's follow-up); Holdout 340 items $2.45, Regression 88 items $0.51, consistency
  50 × 3 $0.92; every report saved before any restart; switch off and API restarted at the end.
- [x] 5.4 Disagreement review; logged label corrections; recompute. Every miss of Dev, Holdout and Regression read
  again; 30 labels corrected under existing labeling rules (10 of them the P/E and P/S code), logged in the private
  README with the v2 gold hashes; corrected items re-scored. Summary in `report.md` §3.
- [~] 5.5 `report.md`: aggregates only, header, the three owner examples, recommendation on one-call vs two-step
  and on bare-symbol latency; owner reviews against OQ-646 (AC-9). Written 2026-12-19; four of six thresholds not met
  on Holdout; the owner's review and decision (OQ-654) are open.

### 6. Docs

- [x] 6.1 `docs/ai-semantic-intent-layer.md`: front door section (catalog, parameters, envelope, snapshot, reader,
  eval endpoint, isolation).
- [x] 6.2 `specs/README.md` entry; `docs/handoff.md` switch table row; `specs/backlog.md` rows (F204 unit check,
  technology spike).

## Tests

- [x] Unit: catalog coverage (AC-1), prompt budget and hash (AC-2), validators and number semantics (AC-3), reader
  with fake extractor (AC-4), scorer on a synthetic corpus, F196 snapshots (AC-5).
- [x] API: endpoint switch, role, conflict, caps, cancel, no question text in logs (AC-6).
- [x] Architecture: AC-7 and existing layer rules.
- [x] No test calls a live model.

## Implementation Notes (2026-12-18)

Software for groups 1–3 and 6 is implemented on `claude/217-semantic-front-door-phase0`; groups 4–5 (corpus, live
runs) wait for the owner. Deviations and decisions within the approved scope:

- Catalog v2 has 39 intents (`capability-inventory.md`); v1 (38) missed Feature 162 Report Discussion, which is not a
  registry capability (BUG-173, found in the owner's label check on 2026-12-19): v2 adds `report.discuss`, offered while
  `ReportDiscussion:Enabled` is on, and the coverage test now checks such conversation routes. No run used v1. Two parameter types beyond FR-2's list: `name` (industry,
  product, fund category, topic; evidence-checked only in phase 0) and `condition` (one fundamental threshold «METRIC
  op» + number, for `market.screen`). Fund and holder names are evidence-checked but not resolved in phase 0
  (`EntityResolution.NotChecked`); the scorer compares them as written.
- Numbers travel as flat nullable fields (`number_kind`, `number_value`, `unit`, `scale`) so strict providers accept
  the schema; the scorer treats multiplier m and percent growth (m − 1) × 100 as equal.
- The reader prices a call from the provider's USD cost when reported, else from `SemanticFrontDoor` token prices; a
  call answered by the fallback provider also pays one estimated extra input; a failed call counts as
  `AiProviderFallback.MaxProviderAttempts` provider calls (S5). Before each item the run checks that the item's worst
  case still fits the call cap.
- `IntentCallUsage` gained an optional `AttemptNumber` (additive; `LlmIntentExtractor` fills it). The options pack's
  prompt, schema and user message are pinned by hash (`SemanticIntentCompatibility217Tests`).
- «همت» was added to the shared scale and toman words; it never starts a bare number. Existing F196 and options
  tests pass unchanged (S4).
- The run report is in memory only and is never logged; the runner logs run id, state, counts, cost, prompt hash and
  aggregate rates (architecture test `EvalRunner_LogsNoQuestionOrReading`).

## Definition Of Done

- [~] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
  2026-12-19: architecture 68/68; no new failure against `develop` 287cf401 run the same way (two branch-only
  integration failures pass alone: flaky). Not ticked: `develop` itself has unit and integration failures that are
  not in `specs/test-baseline.md`, plus one CP-SAT oracle timing failure.
- [ ] Acceptance criteria in `user-story.md` all checked (AC-8 and AC-9 by the owner).
- [x] Reference docs updated (task 6).
- [x] No CHANGELOG line (admin-only, switch off).
- [x] No real question, label or per-item report in the repository.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`; defects → `specs/bugs.md`.
