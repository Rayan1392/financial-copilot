# User Story: Option decision support on a Semantic Intent Layer (slices S1 + S2)

## Feature Folder

`196-option-decision-support`

## Layers / Area

Layers: backend | database (one table) | frontend | telegram-gateway (API-side text only, no gateway code)
Area: AI, cross-cutting (Options, Billing)

## Priority

P1

## Complexity

XL (this story covers S1 + S2, OQ-459; S3 covered-call selection / exercise-or-sell and S4 narrative get their own Gate B)

## Depends On

167, 168, 169, 170, 171, 172, 178, 188, 189 (done). 195 (provider routes) is needed only to leave `Shadow`.

## References

- `specs/196-option-decision-support/design-proposal.md` (Gate A approved 2026-12-08, rev 2; conditions C1–C9 in §20)
- `specs/open-questions.md` OQ-193, OQ-194, OQ-198, OQ-199, OQ-410, OQ-411, OQ-437, OQ-448–OQ-462
- `specs/168-*`, `specs/170-*`, `specs/171-*`, `specs/172-*`, `specs/188-*` (incl. changes hedge-targets), `specs/178-*`, `specs/189-*`
- `docs/ai-provider-switching.md`, `docs/billing-and-credits-domain.md`, `docs/domain-glossary.md`
- Code: `ConversationTaskStateContracts.cs` (dialogue gate), `ConversationalCapabilityContracts.cs` (registry),
  `CapabilityInterpretationGovernance.cs`, `QuestionUnderstandingContracts.cs`, `OptionComparisonPolicy.cs`,
  `OptionScenario.cs`, `ContractAnalyticsCalculator.cs`, `OptionScreen.cs`, `OptionHedgeChat.cs` (number/unit parsing),
  `OptionAnalyticsCapabilityExecutors.cs` (credits), `OptionAnswerRefreshController.cs`, `FinancialCopilotWorkflowDefinition.cs`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user who trades options,
I want to ask in my own words which option contract fits my money, expiry and expectation,
so that I get a sized, comparable, data-backed answer instead of a generic chain table, without having to know how Sapio
routes questions.

## Business Context

Today «با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟»
returns only the call table of اهرم (design §1.3). This story also builds the shared Semantic Intent Layer
infrastructure (§19, OQ-460) with options as its only pack.

## Scope

S1 — Semantic Intent Layer infrastructure + options pack (switch `SemanticIntent:Mode`, default `Off`):
generic pack registry, envelope schema with per-intent parameters (C1), evidence rule, value parsers, validator
pipeline, context frame, plan model/executor with execution limit and overflow handling (C6), telemetry (C5, C7), rollout
modes, circuit breaker; options pack: detector, interpretation handover (OQ-461), complexity signal, extractor, options
validator rules, deterministic fallback, plan builder onto existing capabilities, golden corpus.

S2 — `option_selection` (switch `OptionAnswers:SelectionEnabled`, default off): data completeness, measures, relative and
absolute risk (C2), objective leaders and fit, `SpendingLimits` sizing incl. acquisition with exercise cash (C8),
`SettlementTerms`, snapshot store, recalculation endpoint (C4), payload, Persian text (web/mobile/Telegram), web card,
credits, admin telemetry tab.

## Out Of Scope

- Covered-call selection, exercise-or-sell tool, strategy comparison (S3 / backlog); LLM narrative, Telegram PNG (S4).
- Any other domain pack (funds, shareholders, valuation, stock analysis) and any adapter for them.
- Changes to the hedge optimizer, scenario or screen engines; retiring the F189 rewrite outside the options domain.

## Functional Requirements

1. FR-1 Entry: a message enters the options pack through the detector (§3.1), the interpretation handover entry
   `options_domain` (§3.3) or an F189 rewrite whose target is an option capability. Otherwise nothing changes and no
   intent-layer call is made.
2. FR-2 Fast path: an existing option gate match without a complexity signal is answered as today with no LLM call.
3. FR-3 Extraction: one structured call through `IAiModelClient` (configurable model, reasoning low, output cap 800,
   timeout 2,500 ms, one attempt; F195 fallback for transport errors only). Whole message, no truncation below the chat
   input limit; chunked when over the model input budget.
4. FR-4 Schema (C1): `intents[]` (1–8) each with its own `params` (underlying, contract, side, trade side, expiry,
   scenario/expected move/target, money references with roles, shares/contracts, risk, goal, entry price); a `shared`
   block used only through `inherits_shared`; `overflow {more_intents, truncated_output}`; `follow_up`; `unsupported_parts`.
5. FR-5 Evidence spans must occur in the message or previous frame; otherwise dropped, reported in the answer and telemetry.
6. FR-6 Numbers, units, percentages, counts, Jalali months («برج ۹»), dates and relative expiries are parsed by backend code.
7. FR-7 Resolution against the database: underlying, contract, expiries of a month, side availability.
8. FR-8 Money roles: an amount is the option budget only when tied to buying options; capital never becomes the budget.
   With capital only: hypothetical allocation rows (10/25/50/100%, config) labeled «فرضی؛ پیشنهاد تخصیص نیست», allocation
   field empty.
9. FR-9 `SpendingLimits` (C8): every sizing path respects capital, allocation and max loss at once and names the binding limit.
10. FR-10 Defaults shown as «فرض شده»: calls for «خرید اختیار»; expiries ≤ 90 days grouped, never ranked across expiries.
11. FR-11 Only a missing underlying blocks; the question is free and keeps every other parameter.
12. FR-12 Plan keeps every asked intent and parameter; executes up to 3 steps (config); the rest listed with chips;
    «بقیه را هم انجام بده» runs them. Hedge does not suppress other intents.
13. FR-13 Overflow (C6): more than 8 intents or an output-cap hit triggers a further chunk pass or the deterministic
    extractor; any part still unread is named in the answer.
14. FR-14 Follow-ups through the typed `OptionDecisionFrame` («برای سررسید بعدی»، «حالا با رشد ۱۰٪»); existing short
    follow-up regexes keep priority.
15. FR-15 Fallback: timeout, provider error, invalid JSON, schema violation or open circuit → deterministic extractor; a
    complexity-signal message never ends as the bare chain table.
16. FR-16 Modes Off/Shadow/Canary/Primary; Shadow never changes or delays the answer (bounded background queue).
17. FR-17 Data completeness (§8.2): stale book, no ask, no bid, non-converging IV, missing OI/trade data → shown with
    reasons and labeled measures; never silently dropped or filled.
18. FR-18 Measures (§8.3) for calls and puts with |Δ|; formula functions per side with correct fee/tax bases (C3).
19. FR-19 Risk (C2): relative risk within the expiry forms the three groups; absolute risk is a separate label per
    contract and per expiry; |Δ| < 0.10 tagged and never conservative/balanced; thresholds configurable.
20. FR-20 Leaders per objective (§8.5); scenario-return leader only with a user-stated move/target; HV ±1σ only a
    labeled reference; «مناسب‌تر برای هدف شما» only with a stated goal and a quantitative criterion, with criteria,
    assumptions and the fixed neutrality line; no banned word, no guarantee wording.
21. FR-21 Sizing (§8.6): `trade_profit` and `acquire_underlying` (exercise cash inside the limit); acquisition results
    only when every needed `SettlementTerms` entry is valid for the contract and date; otherwise the unverified term is
    named and only the premium side is shown.
22. FR-22 Snapshot: all contracts of the requested side/expiries with inputs, stored server-side, 30-day retention
    (config), daily cleanup.
23. FR-23 Recalculation (C4): `POST /api/v1/conversations/{conversationId}/messages/{messageId}/option-selection/recalculate`
    with `{allocation?, scenarioPrice? | scenarioMove?}`; owner-only (404 otherwise), snapshot derived from the message,
    bounds validated, 30/min per user (config), inputs not logged; reruns the full engine; results carry `asOf` and
    `executable` and are labeled as a simulation when the snapshot is not current.
24. FR-24 Text order (§9.2) on web/mobile and Telegram; Telegram follow-ups recompute on a fresh snapshot.
25. FR-25 Web/mobile card with allocation field, scenario slider and ±% chips; whole card replaced from each recalculation;
    changed leaders marked; chain table collapsed.
26. FR-26 Credits (OQ-455): selection 3; extraction, clarification and recalculation free; multi-intent = most expensive
    executed step.
27. FR-27 Telemetry (§11, C5, C7) on every option-domain turn; admin filter on the AI conversation log and a compact
    «درک پرسش اختیار» tab split by entry path and chunked vs single.

## Data / Schema

One new table in the main conversation DbContext (exact context chosen in task 6.1 from where conversation messages live):
`OptionSelectionSnapshots` (Id uuid PK, ConversationId, MessageId unique, OwnerUserId, CreatedAt, ExpiresAt, AsOf,
PayloadVersion, CompressedPayload bytea; indexes on MessageId and ExpiresAt). One migration; data-free; rollback =
drop table. No other schema change. Config sections `SemanticIntent` and `OptionAnswers:Selection*`, plus
`OptionSettlementTerms` (versioned values approved by the owner).

## Acceptance Criteria

AC-01 … AC-19 of design §16, plus the Gate B conditions:

- [ ] AC-01 Sample question → `option_selection` answer; 1 billion toman treated as capital (hypothetical rows, empty field).
- [ ] AC-02 Owner's 10 examples route as in design §16 AC-02.
- [ ] AC-03 Calls and puts: same fixtures on a call and a put chain; |Δ|, breakeven direction, moneyness, effective cost
  and P&L correct for both.
- [ ] AC-04 Relative vs absolute risk (C2): a near-expiry chain still splits into three relative groups while every
  contract shows the high absolute-risk label; |Δ| < 0.10 rules hold.
- [ ] AC-05 No scenario-return leader without a stated move; HV reference labeled.
- [ ] AC-06 «مناسب‌تر برای هدف شما» only under its conditions; banned-word and guarantee-word test over all fixtures.
- [ ] AC-07 Sizing goldens from a production chain snapshot (to the rial; mixed sizes; book-limited case); daily volume
  never used.
- [ ] AC-08 Exercise-cash sufficiency in acquisition; unverified settlement term → no executable acquisition sizing.
- [ ] AC-09 Recalculation over the whole snapshot with a leader change fixture; equals a fresh run on the same snapshot.
- [ ] AC-10 Data completeness fixtures (stale book, no ask, no bid, IV not converging, missing OI).
- [ ] AC-11 A 1,500-character question keeps all parameters.
- [ ] AC-12 Multi-intent: 5 intents kept, 3 executed, 2 listed with chips; «بقیه را هم انجام بده» runs them; hedge + another intent runs both.
- [ ] AC-13 Detector false negatives reach the pack via handover; detector recall and handover rate reported.
- [ ] AC-14 LLM failures never produce the bare chain table for a complexity-signal message.
- [ ] AC-15 Corpus ≥ 200 questions; live eval targets met (primary ≥ 95%, parameters ≥ 90%, 0 hallucinated accepted).
- [ ] AC-16 Telemetry fields present; admin tab shows them.
- [ ] AC-17 Existing option routing tests green with Off/Shadow/Primary; fast path makes zero extraction calls.
- [ ] AC-18 Web (desktop + 360 px, light/dark) and Telegram fixtures; credits per FR-26.
- [ ] AC-19 Full staging test of the feature branch by the owner before any merge into `develop`.
- [ ] AC-20 (C1) Per-intent parameters: «P/E… نه؛ کال‌های اهرم آذر با ۲۰۰ میلیون و پوت‌های خودرو دی با رشد منفی ۱۰٪»-style
  fixtures keep each intent's own underlying, expiry and scenario through validation, plan and execution.
- [ ] AC-21 (C3) Independent formula goldens per side for break-even, effective cost, exercise cash and scenario P&L
  with fee/tax bases, expectations computed by hand.
- [ ] AC-22 (C4) Recalculation on a non-current snapshot is labeled simulation and `executable=false`; another user's
  message id returns 404; snapshot id cannot be supplied by the client; inputs absent from logs.
- [ ] AC-23 (C5) Live eval report lists amounts, currency unit, expiry, option side, financial constraints, conversation
  context and domain false positives separately.
- [ ] AC-24 (C6) Overflow tests: 9+ intents, output-cap hit, chunk boundary mid-sentence; nothing dropped silently.
- [ ] AC-25 (C7) Telemetry and admin tab split cost/latency by entry path and chunked vs single, incl. LLM call counts.
- [ ] AC-26 (C8) Property tests: for random combinations of capital, allocation and max loss, every sizing path respects
  all present limits and names the binding one.
- [ ] AC-27 (C9) Every threshold listed in §20 C9 is an option with startup validation.

## Assumptions

- The interpretation route supports strict structured output; otherwise JSON mode + the validator (F195 probe).
- The owner allows a production option-chain export (market data only) for goldens, as for 188.
- The owner confirms the `OptionSettlementTerms` values (fee rates, tax, settlement types, exercise window, sources)
  during S2 task 5.4; until then acquisition sizing stays non-executable by design.
- Staging environment location to be given by the owner (not documented in the repository).
