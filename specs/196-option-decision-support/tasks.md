# Tasks: Option decision support on a Semantic Intent Layer (slices S1 + S2)

Status: Gate A: Approved by Kamran on 2026-12-08 (rev 2; conditions C1–C9 in design §20). Gate B: Approved by Kamran on 2026-12-08 (message 21:52 UTC) for S1 and S2 with additions G1–G7 below; S1 first, then S2.

## Feature Folder

`196-option-decision-support`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On features done (167–172, 178, 188, 189).
- [x] Read `user-story.md`, `design-proposal.md` (rev 2 + §20) and the references.
- [x] No open question blocks this spec (OQ-448–462 answered).

## Gate B additions (owner, 2026-12-08)

- [x] G1 Multi-intent: shared financial limits enforced at **plan** level. Plan mode `alternatives` (steps compare
  options for the same money; each step may use the whole allocation) vs `allocation` (steps open positions at the same
  time; the shared capital/allocation/max loss is split and consumed once across steps). Default `alternatives`; the
  answer says which mode applies; `allocation` only when the user says the positions are taken together.
- [x] G2 Max loss of the option position and the investment risk after physical exercise and ownership of the
  underlying shown separately (acquisition answers: option max loss = premium + fees; after exercise: shares held at the
  effective price, exposure and the loss at the scenario/grid prices).
  Done: `PostExerciseRisk` (Domain) on each sized call acquisition; payload `afterExercise`, text line and web card block
  «پس از اعمال …» beside the option's own max loss (premium). Value changes are before later selling costs (not assumed).
- [x] G3 Financial golden corpus: **zero** accepted errors in amount, currency unit, budget and max-loss values; an
  ambiguous amount/unit/role is never accepted as a firm value (asked or shown as unresolved).
- [x] G4 Shadow mode changes no conversation state, charges no credit, creates no snapshot, and runs no financial tool
  twice (extraction + validation only; plan built but not executed). Tests assert each.
- [x] G5 Required parameters per intent: underlying required for selection/sizing/scenario/hedge/covered call/contract
  analysis; not blocking for market-wide screen, underlyings list, valuation_compare across the market and education.
- [x] G6 Settlement terms, fees and taxes are never assumed: task 5.4 asks the owner for values and sources; until
  confirmed, acquisition sizing stays non-executable.
  Done 2026-12-09: the owner confirmed the fee table as official («همون ها رسمی بودن»); see 5.4.
- [x] G7 Separate reports for S1 and S2: tests run, AC status, LLM cost, latency, remaining items
  (`specs/196-option-decision-support/report-s1.md`, `report-s2.md`).

## Branching and delivery (owner rule 2026-12-08)

- All work on `feature/196-option-decision-support`. Each slice is developed on a `claude/…` branch and merged by PR into
  the feature branch (never into `develop`).
- PR-1 = groups 1–4 (S1). PR-2 = groups 5–10 (S2). Both with switches off by default.
- `develop` is merged into the feature branch after each release (merge, no rebase); conflicts resolved there.
- Staging: the owner deploys the feature branch with `SemanticIntent:Mode=Primary`, `OptionAnswers:SelectionEnabled=true`,
  runs AC-01…AC-27 and the live eval; only after his approval one PR feature branch → `develop`. No release tag before that.
- No CHANGELOG line while switches are off in production.

## Implementation Tasks

### S1 — Semantic Intent Layer + options pack

#### 1. Generic infrastructure (Application/AI/SemanticIntent, domain-free)

- [x] 1.1 `SemanticIntentOptions` (mode, model key, timeout 2500 ms, output cap 800 (BUG-140: 6000 ms / 1200), reasoning low, model input budget,
  execution limit 3, intent cap 8, circuit 5 failures / 2 min / 5 min, canary percent, shadow queue capacity) with
  startup validation (C9).
- [x] 1.2 Envelope contracts (C1): `IntentEnvelope { schemaVersion, shared, intents[1..8] { type, role, params,
  inheritsShared[] }, overflow { moreIntents, truncatedOutput }, followUp, unsupportedParts, confidence }`; field type
  `IntentField<T> { status, text, evidence, role? }`.
- [x] 1.3 `IIntentDomainPack` (code, detect, complexity, schema fragment, validate, build plan, merge follow-up),
  `IntentDomainPackRegistry` (only the options pack registered), `IIntentExtractor` port.
- [ ] 1.4 Shared value parsers: move amount/unit/percent/count/Jalali-month/date parsing out of
  `OptionHedgeIntentRules` and `OptionComparisonIntentRules` into `IntentValueParsers` with no behavior change (their
  tests stay green); add «برج ۹», «ماه ۹», «سررسید بعدی».
  [~] S1: `IntentValueParsers` added and checked against the hedge rules' reading (same values); the existing
  rules still use their own parsers (not moved, to keep 168/188 behavior byte-identical). See report-s1.md.
- [x] 1.5 Validator pipeline: schema → evidence rule → parsing → pack rules; dropped fields recorded for the answer.
- [ ] 1.6 Plan model + executor: every intent kept; execution limit; not-executed steps with parameters and chips;
  billing = most expensive executed step.
  [~] S1: plan, limit and billing done; only the primary step runs; announcing not-executed steps with chips is in
  S2 (composer/card, 7.4/9.1).
- [x] 1.7 Overflow handling (C6): length finish reason / `overflow` flags → further chunk pass within the model input
  budget, else deterministic extractor; unread parts named.
- [x] 1.8 Chunking for messages over the model input budget (order-preserving, envelopes merged).
- [x] 1.9 `SemanticIntentCoordinator`: entries (detector / handover / follow-up) → fast path → extractor → validator →
  plan; modes; canary through `rolloutCoordinator`; circuit breaker; Shadow on a bounded background queue.
- [x] 1.10 Telemetry (C5, C7): entry, path, llm_calls, chunks, per-call tokens/latency/cost (from `ModelPrices`),
  schema_valid, hallucinated fields, intents asked/executed, fallback reason, circuit state; hashed query only.

#### 2. Infrastructure adapter

- [ ] 2.1 `LlmIntentExtractor` over `IAiModelClient` structured output (strict json_schema; JSON-mode flag for providers
  without it); static prefix first.
  [~] S1: strict json_schema only; the JSON-mode flag for providers without it is not added (no such provider is
  configured).
- [x] 2.2 DI, `appsettings`, `.env.example`, `docker-compose.yml` (`SEMANTIC_INTENT_MODE` default `Off`).

#### 3. Options pack

- [x] 3.1 Detector and complexity signal (word tables in config-free code, thresholds in options).
- [x] 3.2 Interpretation handover (OQ-461): model-visible `options_domain` registry entry (no executor) + F189 rewrite
  target → handover; registry tests updated.
- [x] 3.3 Options schema fragment + typed params records per intent type (C1); taxonomy prompt with examples.
- [x] 3.4 Options validator rules: DB resolution, consistency/plausibility (no fixed ±90%; > 3σ flagged), money roles,
  defaults with «فرض شده».
  [~] S1: money roles, evidence, plausibility (no ±90% cap), «فرض شده» assumptions done; the > 3σ flag needs HV and
  moves to S2 (5.3).
  Done in S2: per expiry the stated move/target in σ (90-day HV to expiry); beyond `UnusualMoveSigmas` (default 3,
  config, C9) the answer is still computed and marked «فراتر از دامنهٔ معمول نوسان» (text + card).
- [x] 3.5 Plan builder (design §7) onto existing requests (`OptionAnalyticsRequest`, `OptionComparisonRequest`, hedge
  spec) and the selection request; unsupported intents kept and announced.
- [x] 3.6 `OptionDecisionFrame` (versioned slot) and follow-up merge, incl. «بقیه را هم انجام بده».
- [x] 3.7 Deterministic fallback extractor (existing rules + 1.4 parsers, whole message).
- [x] 3.8 Dialogue gate wiring in `ConversationTaskStateContracts`: only when mode ≠ Off; fast path keeps gate precedence;
  F189 rewrite skipped for option-domain messages with a valid plan.

#### 4. S1 tests and corpus

- [x] 4.1 Golden corpus ≥ 200 questions: owner's 10, existing option gate wordings, paraphrases, per-intent parameter
  cases (C1), multi-intent and overflow (C6), follow-up pairs, calls and puts, long questions, English/Finglish,
  hallucination traps, detector false negatives and **domain false positives** (non-option questions).
- [x] 4.2 Offline tests: parsers, envelope/validator, evidence rule, plan + execution limit, overflow and chunking,
  merge, fallback, circuit, modes (Shadow never changes/delays the answer — slow fake), fast path zero calls.
- [x] 4.3 Routing regression: existing option routing tests parameterized over Off/Shadow/Primary.
- [x] 4.4 Live eval behind `SAPIO_LIVE_INTENT_EVAL=1` with the separate C5 metrics and C7 cost/latency per path.
  Owner 2026-12-08 22:13 UTC: the live run uses at most **50** curated questions (OpenAI token budget); the offline
  corpus (4.1) makes no model call and stays larger.
- [x] 4.5 Architecture tests: SemanticIntent infrastructure has no options reference; pack depends on Application
  contracts only; extractor port owned by Application.

### S2 — Option selection

#### 5. Domain selection engine (`Domain/Financial/Options/Selection`)

- [x] 5.1 Formula functions per side (C3): break-even, effective cost, effective purchase/sale price, exercise cash,
  scenario P&L at expiry (via 171 `ExpiryProfitLoss`), each with its fee/tax basis.
- [x] 5.2 `ContractCandidate` with `DataStatus` and per-measure availability (FR-17); HV-based Δ labeled when IV fails.
- [x] 5.3 `RiskAssessment` (C2): relative risk within the expiry (|Δ| and `z_BE` percentiles) → groups; absolute risk
  label (time, |Δ| < 0.10, liquidity, capital at risk); thresholds from options.
- [x] 5.4 `SettlementTerms` from versioned `OptionSettlementTerms` config (values, effective dates, sources) with
  validation per contract/date; **owner confirms the values** before this task is ticked.
  [~] Engine + config done (`OptionSelection:SettlementTerms`, empty by default → acquisition sizing not executable).
  Instruction 1397 in `references/`; it gives settlement rules but no rates. Waiting for the owner's confirmed values.
  2026-12-09: owner sent `references/option-fees-candidate.md` (status PendingOfficialVerification: trade 0.00103 TSE /
  0.00102 IFB buy, exercise 0.0005 of strike, transfer tax 0.005 seller, ETF 0). Its fixture is a test
  (`OptionFeeCandidate196Tests`); config stays empty until official tariff + owner approval.
  2026-12-09 06:42Z the owner confirmed those values are official. Code default `OptionSelectionOptions.OfficialTerms20261209`
  (exercise 0.0005 of strike value, transfer tax 0.005 delivering side, ETF units 0, physical settlement; production
  image has no appsettings.json, so the default lives in code). Trade fee 0.00103 is BUG-137's
  `OptionAnswers:TradeFeeRate` on develop (reaches this branch with the next develop merge). IFB buy 0.00102 and the
  200M rial cap stay out (backlog of BUG-137).
- [x] 5.5 `SpendingLimits` (C8) + `BudgetFill` for `trade_profit` and `acquire_underlying` (exercise cash inside the limit;
  put delivery checked against holding); binding limit named.
- [x] 5.6 `ContractSelector`: eligibility with counted reasons, liquidity floor, objective leaders, fit order, |Δ| < 0.10
  rules, ties by symbol, hypothetical allocation rows.
- [~] 5.7 Tests: hand-computed formula goldens per side (C3), property tests (monotonic n, all limits held, n ≤ depth,
  determinism, random limit combinations C8), relative/absolute risk fixtures incl. a near-expiry chain, data-completeness
  fixtures, goldens from a production chain snapshot (needs the owner's export; synthetic first).
  [~] Hand goldens, property tests (2,000 runs) and synthetic fixtures green; production-chain goldens wait for the export.

#### 6. Snapshot store and use case

- [x] 6.1 Locate the DbContext that owns conversation messages; add `OptionSelectionSnapshots` + migration; EF store
  behind `IOptionSelectionSnapshotStore`; daily cleanup job in Worker (retention from options).
  Deviation: the cleanup runs as a hosted service in the API (like the Feature 194 helper retention), because the
  selection registrations live in the API host; migration `AddOptionSelectionSnapshots` (ConversationDbContext).
- [x] 6.2 `ContractSelectionUseCase`: reads chain/books/quote/HV/rate/settlement terms via existing ports, runs the
  engine, stores the snapshot (all contracts of the requested side/expiries).

#### 7. Capability, credits, payload, text

- [x] 7.1 Capability `option_selection` (`OptionAnalyticsKind.Selection`), registry entry gated by
  `OptionAnswers:SelectionEnabled`, workflow mapping, executor, `DetectedIntent`.
- [x] 7.2 Credits (FR-26): hold of 3 before run like hedge; free outcomes; multi-intent max.
- [x] 7.3 Payload `optionSelection` v1 (design §9.1 + relative/absolute risk, `executable`, `asOf`) + mapper + contract tests.
- [x] 7.4 Persian text composer (§9.2), neutrality line, banned/guarantee word test over all fixtures; Telegram variant.
  Notes: payload lives in the option analytics envelope (v8 `selection`, `OptionSelectionAnalysis` v1); Telegram uses the
  same text (no gateway change). Not-run steps carry intent + reason only (their parameters stay in the plan log).
  Guide link points to the comparison section until task 10.2 adds a selection section.

#### 8. Recalculation endpoint (C4)

- [x] 8.1 `POST …/messages/{messageId}/option-selection/recalculate` beside `OptionAnswerRefreshController`: owner check
  (404 otherwise), snapshot from the message, bounds validation, rate limit, redacted logging, full engine rerun,
  `executable`/simulation label by snapshot freshness.
- [x] 8.2 Integration tests: owner/non-owner, expired snapshot, non-current snapshot simulation label, leader change,
  rate limit, no inputs in logs.
  Done as use-case unit tests (`OptionSelection196RecalculationTests`: owner, expired, simulation after 15 min, leader
  change, bounds, switch, no-selection message) + endpoint tests (`OptionSelection196RecalculateEndpointTests`: status
  codes, own rate limit, body not logged). Expired = 410 Gone.

#### 9. Web and mobile card

- [x] 9.1 `option-selection-card.tsx`: answer, relative groups with absolute-risk labels, leaders, fit, table, scenario
  grid with HV reference, sizing / hypothetical rows, not-executed parts with chips, excluded contracts, collapsed chain;
  allocation field + slider + ±% chips with debounced recalculation and changed-leader marks; simulation banner.
  Done: card reached through `OptionAnalyticsCard` (kind `Selection`), recalculation through
  `OptionSelectionRecalculateContext` (supplied by `OptionAnswerRefreshScopeProvider`, server fn
  `recalculateOptionSelection`). Deviation: not-run parts are listed with their reason, not as send-chips (a card cannot
  send a chat turn today). Budget section names why no row was sized (simulation / settlement unconfirmed / budget),
  same sentence as the text answer (`OptionSelectionTextComposer.NoSizingReason`).
- [x] 9.2 Vitest + `npm run test:option-selection-browser` (desktop + 360 px, light/dark). 17 vitest cases on the
  server's own payloads (`fixtures/option-selection-*.json`, written by
  `OptionSelection196UseCaseTests.Writes_the_web_card_fixtures_when_asked` with `SELECTION_FIXTURES_OUT`); browser
  check 12 cases (1280/390/360, both themes), evidence in `evidence/browser/`.

#### 10. Admin and docs

- [x] 10.1 AI conversation log filter by entry/path; compact «درک پرسش اختیار» tab (per day; split by entry path and
  chunked vs single: calls, LLM calls, p50/p95, errors, fallback, tokens, cost).
  Done: table `SemanticIntentTurns` (migration `AddSemanticIntentTurns`, codes/counts/hash only, 90-day retention) fed
  by the telemetry sink through a bounded queue (`SemanticIntentTurnQueue`, drops counted) and a batching writer
  (`SemanticIntentTurnWriter`); `GET api/v1/admin/ai/semantic-intent/summary|turns` (AdminUsersRead); conversation log
  `semanticIntent=any|fast_path|llm|fallback|shadow` pairs a record with its turn by conversation and time (the record
  starts after the previous question was stored and before this one). Admin nav «درک پرسش اختیار» with two tabs
  (daily summary, turns) and filters. Tests: `SemanticIntentTurnLog196Tests` (unit), `SemanticIntentTurnLog196PostgreSqlTests`
  (summary split, retention, log filter), `semantic-intent-panel.test.tsx`.
- [x] 10.2 Docs: `docs/ai-semantic-intent-layer.md` (new), `AGENTS.md`, `specs/README.md` index, `/options-guide`
  section on decision questions, `docs/handoff.md` switches, staging test checklist for the owner.
  Done: guide section `contract-selection` (intermediate; anchor pinned on both sides, card and text link to it),
  `staging-checklist.md`, `.env.example` / `docker-compose.yml` `OPTION_ANSWERS_SELECTION_ENABLED` (default false).

## Tests

- [ ] Unit / integration / architecture tests above; existing 168/170/171/172/188/189 suites green.
- [x] Frontend vitest + browser check.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] `dotnet ef migrations has-pending-model-changes` clean for the touched DbContext.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] AC-01…AC-27 checked (AC-15 live run, AC-19 staging test by the owner).
- [x] Docs updated (10.2).
- [ ] Nothing merged into `develop` and no tag before the owner's staging approval; CHANGELOG line only when switches go on.
- [ ] New questions → `specs/open-questions.md`; deferred → `specs/backlog.md` (S3, S4, other packs).
