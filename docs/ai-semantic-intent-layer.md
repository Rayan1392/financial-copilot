# Semantic Intent Layer (Feature 196)

The layer reads a free-form question of one domain into a validated **plan** of existing capabilities. It never runs a
financial tool, writes state or charges credits itself: the dialogue gate executes the plan. Only one domain pack is
built: **options**. Design and decisions: `specs/196-option-decision-support/design-proposal.md` (§3, §11, §19, §20).

## Where it sits

```
question ─► dialogue gate ─► option fixed rules (168/170/171/172/188)
                 │                 │ matched and simple ─► fast path (no model call)
                 │                 ▼
                 └──────► SemanticIntentCoordinator (mode Off | Shadow | Canary | Primary)
                             detector / handover / follow-up entry
                             ─► extractor (LLM, strict JSON schema, chunks, call budget, timeout, circuit)
                             ─► validator (evidence rule, value parsers, pack rules: money roles never upgraded)
                             ─► plan (primary step + up to ExecutionLimit steps; the rest announced as not run)
```

- Generic code: `src/backend/FinancialCopilot.Application/AI/SemanticIntent/` (no domain reference; an architecture
  test holds this). Options pack: `.../SemanticIntent/Packs/Options/`.
- Infrastructure: `Infrastructure/AI/SemanticIntent/` — `LlmIntentExtractor`, `LoggingSemanticIntentTelemetrySink`,
  `SemanticIntentShadowWorker`, `SemanticIntentTurnWriter`.
- Wiring: `ConversationTaskStateContracts.DecideSemanticIntentAsync` / `RouteSemanticIntentAsync`.

## Modes and switches

| Setting (`.env` → config) | Default | Meaning |
|---|---|---|
| `SEMANTIC_INTENT_MODE` → `SemanticIntent:Mode` | `Off` | `Off`: nothing runs. `Shadow`: background reading, logged only, never changes the answer. `Canary`: decides for `SEMANTIC_INTENT_CANARY_PERCENT` of users. `Primary`: decides for all. |
| `SEMANTIC_INTENT_CANARY_PERCENT` → `SemanticIntent:CanaryPercent` | `0` | Canary cohort (by actor id). |
| `OPTION_ANSWERS_SELECTION_ENABLED` → `OptionAnswers:SelectionEnabled` | `false` | The `option_selection` answer (S2): selection, sizing, scenarios, 3 credits; the card recalculation endpoint. |
| `SemanticIntent:TimeoutMilliseconds` | `8000` | Time limit of one extraction call; past it the fixed-rule reading answers. 2500 until BUG-140, 6000 until BUG-142 (4–6 s per call; OQ-467). |
| `SemanticIntent:MaxOutputTokens` | `1200` | Output cap of one extraction call (two-intent readings used 503–800). Was 800 until BUG-140. |
| `SemanticIntent:TurnLogRetentionDays` | `90` | Days of the admin turn log. |
| `SemanticIntent:TurnLogQueueCapacity` | `2000` | Turn-log records waiting to be stored; beyond it records are dropped and counted. |
| `OptionSelection:*` | see `OptionSelectionOptions` | Snapshot retention (30 d) and freshness (15 min), risk thresholds (C9), recalculation rate limit. |

Roll back: set the mode to `Off` (and the selection switch to `false`), then `docker compose up -d api worker`.

## Observability (design §11, C5, C7)

- One structured log line per turn (`Semantic intent turn. Mode=… Entry=… Path=… LlmCalls=… EstimatedCostUsd=…`) and
  metrics on meter `FinancialCopilot.SemanticIntent` (`semantic_intent.turns`, `.llm_calls`, `.latency_ms`, `.cost_usd`,
  `.hallucinated_fields`), tagged by entry, outcome, path, shadow and chunked.
- Turn log: table `SemanticIntentTurns` (ConversationDbContext, migration `AddSemanticIntentTurns`). Ids, codes, counts,
  tokens, estimated cost and the question's hash; **never the question text**. Written in batches by
  `SemanticIntentTurnWriter` through a bounded queue; a failed batch is logged and dropped.
- Admin: «درک پرسش اختیار» (admin nav) — daily summary per entry and single vs chunked (turns, model calls, p50/p95,
  call errors, fallbacks, tokens, cost) and a turn list with filters. API: `GET /api/v1/admin/ai/semantic-intent/summary`
  and `/turns` (`AdminUsersRead`).
- «تاریخچه پرسش و پاسخ کاربران» has a filter «درک پرسش اختیار» (`semanticIntent=any|fast_path|llm|fallback|shadow`): a
  record belongs to the question stored right after it in the same conversation (exchanges are stored after the answer).

## Adding a domain pack

A new pack (P1–P4 in design §19.4) needs its own Gate A. It implements `IIntentDomainPack` (detector, schema catalog,
pack validator rules, plan builder, deterministic fallback) and registers in DI; the coordinator, telemetry, turn log
and admin tab need no change.
