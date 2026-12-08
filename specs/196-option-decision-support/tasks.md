# Tasks: Option decision support on a Semantic Intent Layer (slices S1 + S2)

Status: Gate A: Approved by Kamran on 2026-12-08 (card «تأیید Gate A با پیشنهادها», OQ-448–OQ-460 as proposed) — plan proposed, Gate B not approved

## Feature Folder

`196-option-decision-support`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Depends On features done (167–172, 178, 188, 189).
- [ ] Read `user-story.md`, `design-proposal.md` and the references.
- [ ] No open question blocks this spec (OQ-448–460 answered).

## Delivery

Owner rule (2026-12-08): this feature lives on its own feature branch **`feature/196-option-decision-support`** (cut from
`develop` 7ef6326) and reaches `develop` only after a full test on a staging environment. No part of it is merged into
`develop` or tagged before that.
- PR-1 = groups 1–4 (S1, layer + options pack, Shadow-capable) → into `feature/196-option-decision-support`.
- PR-2 = groups 5–9 (S2, selection engine, answer, card, Telegram, credits, admin) → into the same feature branch.
- Keep the feature branch current: merge `develop` into it after each release (no rebase), and resolve conflicts there.
- Staging test (owner): deploy the feature branch to staging with `SemanticIntent:Mode=Primary` and
  `OptionAnswers:SelectionEnabled=true`, run AC-01…AC-13 and the live eval (AC-09), then the owner approves the merge.
- Only then: one PR `feature/196-option-decision-support` → `develop`, switches off by default in production; owner turns
  on `SemanticIntent:Mode=Shadow` first, `OptionAnswers:SelectionEnabled` after his production check.
- No CHANGELOG line while switches are off in production.

## Implementation Tasks

### 1. Semantic Intent Layer skeleton (Application, generic)

- [ ] 1.1 `SemanticIntentOptions` (`Mode` Off/Shadow/Canary/Primary, `ModelKey`, `TimeoutMilliseconds` 2500,
  `MaxOutputTokens` 600, `ReasoningEffort` low, `MaxMessageChars` 600, circuit 5 failures / 2 min / 5 min,
  `CanaryPercent`, `ShadowQueueCapacity`) with startup validation.
- [ ] 1.2 Contracts: `IIntentDomainPack` (code, `Detect`, `HasComplexitySignal`, schema fragment, `Validate`,
  `BuildPlan`, `MergeFollowUp`), `IntentDomainPackRegistry`, `IntentEnvelope` (schema version, intents, fields with
  status/text/evidence/role), `IntentPlan`/`IntentPlanStep`, `IntentOutcome` (path, fallback reason, hallucinated count).
- [ ] 1.3 `IIntentExtractor` port (Application) + `IntentEvidenceRule` (normalized substring check against message and
  previous frame).
- [ ] 1.4 Shared parsers: extract the amount/unit/percent/share-count/Jalali-month/date parsing from
  `OptionHedgeIntentRules` and `OptionComparisonIntentRules` into `IntentValueParsers` without behavior change (their
  existing tests must stay green), add «برج ۹», «ماه ۹», «سررسید بعدی».
- [ ] 1.5 `SemanticIntentCoordinator`: pre-selection → fast path → extractor → validator → plan; modes; canary through
  `rolloutCoordinator`; circuit breaker; Shadow runs on a bounded background queue after the answer is decided.
- [ ] 1.6 Telemetry record + sink (structured log + metrics, hashed query, no message text, no inputs).

### 2. Infrastructure adapter

- [ ] 2.1 `LlmIntentExtractor` over `IAiModelClient` structured output (strict json_schema; JSON-mode fallback flag),
  prompt built from registered packs' fragments; static prefix first for caching.
- [ ] 2.2 Token/cost capture from the model response + `ModelPrices`; DI registration; config in `appsettings`,
  `.env.example`, `docker-compose.yml` mapping (`SEMANTIC_INTENT_MODE`, default `Off`).

### 3. Options pack

- [ ] 3.1 Detector (§3.1) and complexity signal (§3.2) as pure functions with tables of words.
- [ ] 3.2 Options schema fragment + C# records (§5); taxonomy text with one example per intent.
- [ ] 3.3 Validator (§6): evidence, parsing, symbol/contract/expiry/side resolution through existing ports, consistency
  checks, money roles (OQ-449), defaults with «فرض شده» provenance (OQ-450–452).
- [ ] 3.4 Plan builder (§7 table) producing existing `OptionAnalyticsRequest`/`OptionComparisonRequest`/hedge spec or the
  new selection request; `strategy_compare`/`exercise_or_sell` → honest unsupported step + nearest supported step.
- [ ] 3.5 `OptionDecisionFrame` in the task state (slot value, versioned) and follow-up merge.
- [ ] 3.6 Deterministic fallback extractor built from the existing option rules + 1.4 parsers.
- [ ] 3.7 Dialogue gate wiring in `ConversationTaskStateContracts`: coordinator runs before the option gates only when
  mode ≠ Off; fast path keeps gate precedence; F189 rewrite skipped for option-domain messages with a valid plan.

### 4. S1 tests and corpus

- [ ] 4.1 Golden corpus file (≥ 150 Persian questions with expected intents/params: owner's 10, all existing option
  gate-test wordings, paraphrases, multi-intent, follow-up pairs, English/Finglish, adversarial/hallucination cases).
- [ ] 4.2 Offline tests: detector, complexity, parsers, validator, plan builder, merge, fallback, circuit, modes (Shadow
  never changes/delays the answer — slow fake), fast path makes zero calls (counting fake).
- [ ] 4.3 Routing regression: every existing option routing test parameterized over Off/Shadow/Primary.
- [ ] 4.4 Live eval test behind `SAPIO_LIVE_INTENT_EVAL=1` reporting accuracy, hallucination and latency.
- [ ] 4.5 Architecture tests: packs depend only on Application contracts; extractor port owned by Application.

### 5. Selection engine (Domain `Financial/Options/Selection`)

- [ ] 5.1 Value objects `SelectionCriteria`, `SpendableCap`, `ScenarioGrid`, `ProfileBands`, `LiquidityFloor`.
- [ ] 5.2 `ContractCandidate` measures from existing calculators (breakeven, intrinsic/time, moneyness, BSM/IV/Greeks,
  simple/effective leverage, spread, depth, OI, trade value, staleness).
- [ ] 5.3 `BudgetFill` (5-level walk, fees, size per contract, position limit, stop reason) and `ExerciseCash`.
- [ ] 5.4 Scenario P&L on the grid via 171 `ExpiryProfitLoss`; reference ±1σ move from 90-day HV.
- [ ] 5.5 `ContractSelector`: eligibility with counted exclusions, liquidity floor, Δ/moneyness bands, per-profile
  order (§8.4), `acquire_underlying` order, ties by symbol, ≤ 9 rows.
- [ ] 5.6 Unit + property tests (monotonic n in budget, cost ≤ cap, n ≤ depth, determinism) and goldens G1–G8 from a
  production chain snapshot (needs the owner's export, market data only; synthetic goldens first).

### 6. Use case, capability, credits

- [ ] 6.1 `ContractSelectionUseCase` (reads chain/books/quote/HV/rate via existing ports; builds snapshot).
- [ ] 6.2 Capability `option_selection` (`OptionAnalyticsKind.Selection`), registry entry gated by
  `OptionAnswers:SelectionEnabled`, workflow mapping, executor, `DetectedIntent`.
- [ ] 6.3 Credits: 3 for an answer with compared contracts, free otherwise; multi-step = max; hold before run like hedge.

### 7. Answer: payload and text

- [ ] 7.1 Payload `optionSelection` v1 (§9.1) + mapper + JSON contract tests.
- [ ] 7.2 Persian text composer (§9.2 order, neutrality line, assumptions/missing data, execution-limit sentence);
  banned-word test over all fixtures.
- [ ] 7.3 Telegram text variant (aligned table, 3-point grid, follow-up suggestions).

### 8. Recalculation endpoint and web card

- [ ] 8.1 `POST …/messages/{messageId}/option-selection/recalculate` next to `OptionAnswerRefreshController`: owner
  check, stored snapshot, validation, rate limit 30/min, redacted logging; integration tests.
- [ ] 8.2 `option-selection-card.tsx`: headline, 3 profiles, comparison table, scenario grid, budget field, slider and
  ±% chips (debounced recalc), liquidity notes, assumptions, collapsed chain; message-list mapping; light/dark, 360 px.
- [ ] 8.3 Vitest + `npm run test:option-selection-browser` fixture/screenshot check.

### 9. Admin and docs

- [ ] 9.1 AI conversation log filter by `option_intent.path`; «درک پرسش اختیار» summary tab (per day: calls, p50/p95,
  error/fallback rate, tokens, cost).
- [ ] 9.2 Docs: `docs/ai-semantic-intent-layer.md` (new), `AGENTS.md` intents/tools, `specs/README.md` index,
  `/options-guide` section on asking decision questions, `docs/handoff.md` §2 switches.

## Tests

- [ ] Unit / integration / architecture tests above; existing 168/170/171/172/188/189 suites green.
- [ ] Frontend vitest + browser check.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria AC-01…AC-13 checked (AC-09 live run and AC-14 by the owner after release).
- [ ] Docs updated (9.2).
- [ ] No CHANGELOG line while switches are off; the Persian line is added in the release after the owner turns them on.
- [ ] New questions → `specs/open-questions.md`; deferred → `specs/backlog.md` (S3, S4, other packs).
