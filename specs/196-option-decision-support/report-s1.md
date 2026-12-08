# Report S1: Semantic Intent Layer + options pack (Feature 196)

Status: S1 implemented on `claude/project-thread-b13v9n`, PR into `feature/196-option-decision-support` (never `develop`).
Switch: `SemanticIntent:Mode=Off` by default (`SEMANTIC_INTENT_MODE=Off`, `SEMANTIC_INTENT_CANARY_PERCENT=0`).
Date: 2026-12-08. Gate B addition G7.

## What S1 delivers

- Generic layer `Application/AI/SemanticIntent` (no option reference, architecture-tested): modes Off/Shadow/Canary/
  Primary, strict JSON schema with per-intent parameters (C1), evidence rule, backend value parsers, validator pipeline,
  `IntentPlan` (G1 Alternatives/Allocation, execution limit 3, billing = most expensive executed step), chunking,
  overflow passes and call budget (C6), timeout, circuit breaker, bounded Shadow queue drained in the background (G4),
  telemetry with a query hash only (C5, C7).
- Options pack: detector + complexity signals, `options_domain` handover entry (Canary/Primary only, OQ-461), reading
  rules (money roles never upgraded, G3), plan builder onto the existing 168/170/171/172/188 requests, G5 required
  inputs, `OptionDecisionFrame` v1 and «بقیه را هم انجام بده», deterministic fallback extractor.
- Dialogue gate wiring: the layer runs after the option rules; a simple question a fixed rule matched keeps its route
  (fast path, zero model calls); F189 rewrite is skipped when a valid plan decides the turn.
- Infrastructure: `LlmIntentExtractor` (structured output through the model registry), metrics + log telemetry sink
  with cost from `ModelPrices`, Shadow background worker; DI, `appsettings.json`, `.env.example`, `docker-compose.yml`.

## Tests run (cloud, .NET 10.0.115)

| Suite | Result |
|---|---|
| `SemanticIntent196Tests` (parsers, evidence, schema, validator, G1/G3/G5, plan, frame, detector, chunker, circuit, modes, fallback, overflow, call budget, truncation, canary, handover) | green |
| `OptionIntentCorpus196Tests` (offline corpus, 211 questions, no model call) | green |
| `SemanticIntentGate196Tests` (real dialogue gate: corpus sample Off and Shadow = today's route; Primary hedge route; selection kept on today's route; model failure → fallback) | green |
| Architecture tests (61, incl. `SemanticIntent196ArchitectureTests`) | green |
| Full unit suite | 7,871 passed, 4 failed, all known: 2 × `Feature141DeveloperUatAuthorizationTests` (`specs/test-baseline.md`), 2 × `TelegramAssistantResponseRenderer089Tests` (fail on develop in the cloud env too) |
| Integration project build (live eval compiles) | green; live eval skipped (no key in the cloud) |

### Offline corpus (task 4.1, G3)

- 211 questions in 18 sections (owner's samples, selection with money, unit missing, scenarios, hedge, covered call,
  multi-intent, follow-ups, English/Finglish, 25 non-option questions).
- **Firm money errors of the fallback: 0** (amount, unit, role; ambiguous values never firm).
- Detector: all rows correct except 4 known misses (`detector_miss`, count may not grow).
- Fallback reading: all rows correct except 28 known misses (`fallback_miss`): these are the wordings the model is for.
- Found and fixed while building the corpus: «هزار و پانصد» read as 500; «کدام اختیار X» / «زنجیره اختیار X» not seen
  as option questions; «۱ میلیون و ۹۰۰ هزار سهم» counted as money; «کاورد کال مناسب» read as contract selection;
  Finglish «kodom option» not a decision; a full Shadow queue was not counted as a drop.

## LLM cost and latency

Not measured yet: the cloud has no model key. The live eval is ready and capped at **50 questions** (owner, 22:13 UTC),
spread over the corpus sections, and prints primary-intent accuracy, firm money errors, fallbacks, tokens and p50/p95
latency:

```bash
SAPIO_LIVE_INTENT_EVAL=1 AiModelProviders__Providers__0__ApiKey=... \
  dotnet test tests/FinancialCopilot.IntegrationTests --filter "FullyQualifiedName~SemanticIntentLiveEvaluation196"
```

Per-turn cost in production is logged by the telemetry sink (`semantic_intent` metrics + log line) from `ModelPrices`.
Design estimate: one call of about 1.5k input / 0.2–0.4k output tokens for a complex question, none for simple ones.

## Acceptance criteria (S1 part)

| AC | Status |
|---|---|
| AC-02 owner's examples route | partly: Off/Shadow keep today's route (tested); selection answers come in S2 |
| AC-11 1,500-character question | partly: chunking keeps the whole message in order (tested); end-to-end with the model in the live eval/staging |
| AC-12 multi-intent | partly: plan keeps every intent, runs up to 3, bills the max (tested); the chips listing not-run steps are S2 (card) |
| AC-13 handover | registry entry and gate path done; recall and handover rate need the live eval |
| AC-14 no bare chain table on LLM failure | done for the layer (fallback reading, never the table); end-to-end with S2 |
| AC-15 corpus ≥ 200, live targets | corpus done (211); live targets pending the 50-question run |
| AC-16 / AC-25 telemetry | fields + metrics done; admin tab is S2 (10.1) |
| AC-17 routing with Off/Shadow/Primary, fast path zero calls | done |
| AC-20 per-intent parameters | done in the reader/validator tests |
| AC-24 overflow | done for 9+ intents flag, output-cap hit and chunk passes in unit tests |
| AC-27 thresholds as options with startup validation | done for S1 thresholds |
| AC-19 staging | owner |

## Deviations from the plan (for the owner)

1. Task 1.4: the shared parsers were added and checked against the hedge rules, but the existing 168/188 rules keep
   their own parsers (moving them risks changing released answers). Duplicate knowledge to remove later.
2. Task 1.6 / AC-12: S1 runs only the primary step; telling the user which steps were not run (with chips) needs the S2
   composer and card.
3. Task 2.1: strict json_schema only; no JSON-mode flag yet (no configured provider lacks json_schema).
4. Task 3.4: the > 3σ plausibility flag needs HV data and moves to S2 (5.3).
5. Canary cohort is a stable hash of the actor inside the layer, not `rolloutCoordinator` (that one is for semantic
   routing modes, not a percentage).
6. Pending steps are kept in the plan and the log; persisting them in the decision frame for «بقیه را هم انجام بده»
   across turns is done for the frame text, the execution of the rest arrives with S2.
7. A hedge question with no option word («از سرمایه‌ام محافظت کنم») is not detected; it reaches the pack only via the
   handover. Measured in the live eval.

## Remaining for S2 and the owner

- S2 groups 5–10 (selection engine, snapshot, capability, credits, recalculation, card, admin tab, docs).
- Owner: settlement terms, fees and taxes with sources (G6, task 5.4); a production option-chain export (market data
  only) for the sizing goldens; where staging runs; the 50-question live eval run with a key.
