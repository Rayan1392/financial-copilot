# User Story: Option decision support on a Semantic Intent Layer (slices S1 + S2)

## Feature Folder

`196-option-decision-support`

## Layers / Area

Layers: backend | frontend | telegram-gateway (API-side text only, no gateway code)
Area: AI, cross-cutting (Options, Billing)

## Priority

P1

## Complexity

XL (this story covers S1 + S2 per OQ-459; S3 covered call selection / exercise-or-sell and S4 narrative get their own Gate B)

## Depends On

167, 168, 169, 170, 171, 172, 178, 188, 189 (all done). 195 (provider routes) is required only to leave `Shadow`, not to build.

## References

- `specs/196-option-decision-support/design-proposal.md` (Gate A approved 2026-12-08; sections cited as §n)
- `specs/open-questions.md` OQ-193, OQ-194, OQ-198, OQ-199, OQ-410, OQ-411, OQ-437, OQ-448–OQ-460
- `specs/168-option-comparison-answers/`, `specs/170-option-contract-analytics/`, `specs/171-option-scenarios/`,
  `specs/172-option-screening-and-iv-history/`, `specs/188-protective-put-planner/` (incl. changes hedge-targets)
- `specs/178-chat-question-understanding/`, `specs/189-free-form-question-routing/`
- `docs/ai-provider-switching.md`, `docs/billing-and-credits-domain.md`, `docs/domain-glossary.md`
- Code: `ConversationTaskStateContracts.cs` (dialogue gate), `ConversationalCapabilityContracts.cs` (registry),
  `QuestionUnderstandingContracts.cs`, `OptionComparisonPolicy.cs`, `OptionScenario.cs`, `ContractAnalyticsCalculator.cs`,
  `OptionScreen.cs`, `OptionHedgeChat.cs` (number/unit parsing), `OptionAnalyticsCapabilityExecutors.cs` (credits),
  `OptionAnswerRefreshController.cs`, `FinancialCopilotWorkflowDefinition.cs`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who trades options,
I want to ask in my own words which option contract fits my money, expiry and expectation,
so that I get a sized, comparable, data-backed answer instead of a generic chain table, without having to know how Sapio
routes questions.

## Business Context

Today «با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟»
returns only the call table of اهرم (§1.3). Option questions are the richest decision questions in the product and the
gate rules reject exactly them. This story also builds the first slice of the shared Semantic Intent Layer (§19,
OQ-460), so later domains (funds, shareholders, valuation, stock analysis) reuse it.

## Scope

S1 — Semantic Intent Layer skeleton + options pack (switch `SemanticIntent:Mode`, default `Off`; first production
mode `Shadow`):
- Generic pieces: domain pack registry, domain pre-selection, complexity signal, structured-output envelope, evidence-span
  rule, backend parsing of amounts/percent/share counts/expiry, shared validator pipeline, plan model and executor,
  follow-up frame merge, telemetry, circuit breaker, deterministic fallback hook, golden-corpus runner.
- Options pack: detector words, schema (§5), validator rules (§6), plan builder (§7) onto existing option capabilities
  and the new `option_selection`.
- Modes `Off | Shadow | Canary | Primary` with canary cohorts through the existing rollout coordinator.

S2 — `option_selection` (switch `OptionAnswers:SelectionEnabled`, default off):
- Domain selection engine (§8): eligibility, measures, `BudgetFill`, `ExerciseCash`, scenario grid, three profiles with
  objective names, liquidity floor, deterministic ties.
- Use case, capability registration, executor, credits (§10, OQ-455), payload `optionSelection` v1, Persian text
  composer (web/mobile and Telegram), web card with budget field + scenario slider, recalculation endpoint on the
  answer's stored snapshot (OQ-456).
- Admin: `option_intent.path` filter on the AI conversation log and a «درک پرسش اختیار» summary tab.

## Out Of Scope

- Covered call selection (`stance=covered`), exercise-or-sell tool, strategy comparison → S3 / backlog.
- LLM narrative over the payload, Telegram PNG card → S4 / backlog.
- Packs for funds, shareholders, valuation, stock analysis (P1–P2 of §19) → own Gate A each.
- Changes to the hedge optimizer, scenario or screen engines.
- Retiring the F189 rewrite for non-option domains.

## Functional Requirements

1. FR-1 Domain pre-selection: a message is option-domain when §3.1 holds; otherwise the pipeline is unchanged and no
   intent-layer LLM call is made.
2. FR-2 Fast path: an option-domain message that an existing option gate matches and that has no complexity signal
   (§3.2) is answered by that gate exactly as today, with no LLM call.
3. FR-3 Extraction: other option-domain messages get one structured LLM call through `IAiModelClient` (model key
   configurable, default the interpretation model, reasoning low, max 600 output tokens, timeout 2,500 ms, one attempt;
   F195 provider fallback only for transport errors). Prompt = static taxonomy + schema + today's Jalali date + the
   compact previous frame (follow-ups) and the message truncated to 600 characters. No market data, no symbol list.
4. FR-4 Schema: strict JSON per §5, mirrored by C# records; ≤ 3 intents with exactly one primary; every field carries a
   status; money items carry a role.
5. FR-5 Evidence: any `text`/`evidence` not found (after normalization) in the message or the previous frame is dropped
   and counted as hallucinated.
6. FR-6 Parsing: amounts, units, percentages, share/contract counts, Jalali months («آذر», «برج ۹», «ماه ۹»), dates and
   relative expiries are parsed by backend code reused from the hedge/168 rules; the model never supplies a normalized
   number.
7. FR-7 Resolution: underlying via the existing symbol resolver (typo → existing "did you mean"); contract symbols must
   be listed and unexpired; a named month maps to all listed expiries of that month; a side must exist.
8. FR-8 Money roles: `option_budget` only when tied to buying options; «سرمایه» alone is `total_capital`; an amount
   that is not an option budget is used conditionally (OQ-449): the answer is computed on the full amount, labeled
   «اگر کل این مبلغ را صرف خرید اختیار کنید», with a question chip about the option share.
9. FR-9 Max loss: for bought options the spendable cap is `min(budget, max loss)`; the answer says why.
10. FR-10 Defaults are applied by the backend and shown as «فرض شده»: side call for «خرید اختیار» (OQ-450); expiries
    ≤ 90 days, grouped, never ranked across expiries (OQ-452); ranking scenario = user's move, else ±1σ of 90-day HV to
    expiry labeled as a statistical reference plus grid −20…+30% (OQ-451).
11. FR-11 Ambiguity: only a missing underlying blocks; the answer asks for it (free) and keeps every other parameter in
    the task state; the next bare symbol completes the question.
12. FR-12 Plan: §7 table; ≤ 3 steps; one payload with sections; billing = most expensive step.
13. FR-13 Follow-ups: a typed `OptionDecisionFrame` is kept in the task state; «همین برای سررسید بعدی» and «حالا با رشد
    ۱۰٪» change only the named parameter. Existing short follow-up regexes keep priority.
14. FR-14 Fallback (§6): timeout, provider error, invalid JSON, schema violation, or open circuit → deterministic
    extractor from the existing token parsers; a message with a complexity signal never ends as the bare chain table.
    Circuit opens after 5 consecutive failures within 2 minutes, for 5 minutes (config).
15. FR-15 Modes: `Off` = today; `Shadow` = today's answer, the layer runs after the response is decided and only logs
    (never delays or changes the answer; bounded background queue, drops when full); `Canary` = layer decides for the
    cohort; `Primary` = layer decides for all.
16. FR-16 F189 rewrite is not run for option-domain messages when the layer produced a valid plan (Canary/Primary).
17. FR-17 Selection eligibility and measures per §8.2–§8.3, reusing 168 fill/fees/breakeven, 169/170 BSM/IV/Greeks,
    171 expiry P&L, 172 effective leverage/spread; daily volume never sets fillable quantity.
18. FR-18 Sizing per §8.3 `BudgetFill`: n, VWAP, total cost incl. trade fee, remaining, stop reason (budget | book
    depth | position limit, OQ-411 config); explicit execution-limit sentence when the book is the limit.
19. FR-19 Exercise cash for calls: n × size × K + exercise fee (+ the 168 transfer-tax line), compared with remaining
    capital; settlement rules not modeled are listed as assumptions (OQ-457).
20. FR-20 Profiles per §8.4 with Δ bands 0.60 / 0.35 / 0.10 (config, OQ-453), liquidity floor spread ≤ 10% and ≥ 1
    contract at a current ask (OQ-454); objective names (OQ-410 style); risk appetite only orders the profiles.
21. FR-21 Text order per §9.2; fixed neutrality line (OQ-448); no banned word (OQ-193 list) in any output.
22. FR-22 Payload `optionSelection` v1 per §9.1, including `snapshotId` and the ≤ 9 rows' books needed to recompute.
23. FR-23 Recalculation: `POST /api/v1/conversations/{conversationId}/messages/{messageId}/option-selection/recalculate`
    with `{budget, scenarioPrice}` in the body, owner-only, recomputes on the stored snapshot, free, 30 requests/min per
    user, inputs never logged.
24. FR-24 Web/mobile card with budget field and scenario slider (+ ±% chips), 300 ms debounce, last response wins;
    full chain as a collapsed supporting section with no extra credit.
25. FR-25 Telegram: the same text order, table as aligned lines, grid of 3 points, follow-up suggestions as text.
26. FR-26 Credits (OQ-455): selection answer with at least one compared contract = 3 credits; extraction, clarification
    and recalculation free; other capabilities reached through the layer keep their price.
27. FR-27 Telemetry per §11 on every option-domain turn; admin filter + summary tab (compact tabs).

## Data / Schema

No new table and no migration. The selection snapshot travels inside the stored assistant message payload (existing
conversation message storage). Config sections: `SemanticIntent` (mode, model key, timeouts, token cap, circuit,
canary percent), `OptionAnswers:Selection*` (switch, Δ bands, liquidity floor, max expiry days, recalc rate limit).

## Acceptance Criteria

- [ ] AC-01 The sample question (mode Primary, selection on) returns an `option_selection` answer for اهرم calls of the
  Azar expiries whose first paragraph answers the question and states the conditional use of the 1 billion toman
  (OQ-449); the chain table is only a collapsed supporting section.
- [ ] AC-02 Owner examples 1–6, 9, 10 (design §16 AC-02) route as specified; 7 reaches the 168 covered-call view; 8
  gives the honest "not yet" sentence plus the contract analysis when a contract is known.
- [ ] AC-03 Simple questions on the fast path make zero intent-layer LLM calls (asserted with a counting fake).
- [ ] AC-04 Sizing goldens from a production chain snapshot (n, VWAP, total cost, remaining, exercise cash, stop reason)
  match hand computations to the rial, incl. mixed contract sizes and a book-limited case.
- [ ] AC-05 Scenario grid values equal the 171 calculator for every row; recalculation equals a fresh computation on
  the same snapshot.
- [ ] AC-06 Profile selection goldens: deterministic for equal inputs, ties by symbol, empty profile says why.
- [ ] AC-07 No banned word in any selection text (test over all fixtures).
- [ ] AC-08 Fallback tests: timeout, provider 403, invalid JSON, schema violation, hallucinated symbol, open circuit →
  never the bare chain table for a complexity-signal message; parameters kept on symbol clarification.
- [ ] AC-09 Golden corpus ≥ 150 questions: offline structural tests green; live eval (`SAPIO_LIVE_INTENT_EVAL=1`)
  primary intent ≥ 95%, parameters ≥ 90%, 0 hallucinated values accepted — run once by the owner or with his key.
- [ ] AC-10 Shadow mode never changes or delays the answer (test with a slow fake), and logs every §11 field.
- [ ] AC-11 Every existing option routing test passes with `SemanticIntent:Mode` Off, Shadow and Primary.
- [ ] AC-12 Web card (desktop + 360 px, light/dark) browser check, vitest; Telegram text fixtures; credits per FR-26.
- [ ] AC-13 Admin filter and summary tab show calls, p50/p95 latency, error and fallback rates, tokens and cost per day.
- [ ] AC-14 Full test on staging from `feature/196-option-decision-support` before any merge into `develop` (owner rule 2026-12-08); then production check by the owner in `Shadow` for 7 days; Canary only after F195 is live and the
  shadow error rate is < 2% (owner decision at that time).

## Assumptions

- The interpretation model route supports strict structured output; if ArvanCloud does not (F195 probe), the layer uses
  JSON mode + the validator, and the corpus target stays the same.
- A production option-chain snapshot export (market data only, same as 188 S1) is allowed for goldens.
- Settlement rules beyond exercise cash are shown as assumptions (OQ-457) until a rule source is confirmed.
