# Feature 196 — Option Investment Decision Support + LLM Option Intent Understanding

| | |
|---|---|
| **Status** | **Gate A approved by Kamran on 2026-12-08 (revision 2; message of 21:47 UTC). OQ-448–OQ-462 as proposed in rev 2. Gate B conditions in §20.** Gate B not approved. Rev 1 kept as `design-proposal-rev1.md`. |
| Feature folder | `specs/196-option-decision-support/` (provisional number; 194 and 195 are taken) |
| Layers / Area | backend, frontend, telegram-gateway (text only) · AI, cross-cutting (Options) |
| Priority / Complexity | P1 · XL (delivered in slices, section 13) |
| Depends on | 167, 168, 169, 170, 171, 172, 178, 188, 189; 195 (provider routes) for reliable LLM availability |
| Base | `develop` at `7ef6326` (v1.86.0), read 2026-12-08 |
| Open questions | OQ-448 … OQ-462 (provisional; renumber at merge if another thread takes them) |

The owner's request has two parts: (A) turn the option answers into a decision-support assistant for questions such as
«با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟», and
(B) a lightweight LLM option-intent layer so that complex, multi-goal option questions are understood instead of being
reduced to "symbol + option word → chain table". This proposal covers both as one feature, because (B) is what makes
(A) reachable and (A) is the first big consumer of (B).

### Revision 2 — owner's Gate A corrections (2026-12-08)

| # | Correction | Where |
|---|---|---|
| 1 | Risk by \|Δ\| for calls and puts, \|Δ\| < 0.10 handled, risk not by delta alone (4 dimensions) | §8.3, §8.4, OQ-453 |
| 2 | Capital never equals the option budget; independent contract analysis; interactive allocation; 100% only a labeled hypothetical | §6, §8.6, §9, OQ-449 |
| 3 | No leader from a hypothetical scenario; leaders by objective; HV ±1σ only as a statistical reference | §8.5, OQ-451 |
| 4 | Recalculation on the snapshot of all eligible contracts, ranking redone | §8.7, §9.3, OQ-456 |
| 5 | Exercise cash inside acquisition sizing; settlement terms validated before results | §8.6, OQ-457 |
| 6 | No 600-char truncation, no 3-intent cap, no fixed ±90%, hedge keeps other intents; only execution is limited and announced | §5, §6, §7, OQ-462 |
| 7 | «مناسب‌تر برای هدف شما» allowed with quantitative criteria and assumptions; no definitive advice or guarantee | §8.5, OQ-448 |
| 8 | Second entry: handover from the general interpretation; detector false negatives in the corpus | §3.3, §11, OQ-461 |
| 9 | Generic infrastructure extensible, only the options pack built | §3, §13, §19.4 |
| 10 | Credits approved | §10, OQ-455 |
| 11 | New acceptance criteria (call/put, leader change after recalc, exercise cash, long questions, false negatives, no loss in multi-intent) | §16 |
| 12 | Incomplete data never dropped silently or filled | §8.2, §14 |

---

## 1. Current state (what the code does today)

### 1.1 Option capabilities

| Capability code | Feature | Engine (reused) | Credits |
|---|---|---|---|
| `option_comparison` | 168 | `OptionComparisonUseCase` / `OptionComparisonPolicy`: call, put and covered-call views of one underlying; order-book fill over 5 levels (`Fill`), fees (`OptionFeeRates`: trade 0.1%, exercise 0.05%, transfer tax), breakeven / effective price, BSM theoretical price with HV, highlights, book freshness | 1 |
| `option_contract_analysis` | 170 | `ContractAnalyticsCalculator`: Greeks, IV (`ImpliedVolatilitySolver`), theoretical value, leverage, data-quality flags | 1 |
| `option_volatility` | 170/172 | HV / IV history | 1 |
| `option_scenario` | 171 | `OptionScenarioCalculator`, `OptionPosition` (Long / Short / Covered), expiry P&L with costs, `StrategyPosition` (share + option legs, generalized in 188) | 1 |
| `option_screen` | 172 | `OptionScreen`: filters (side, days, moneyness, delta, OI, trade value, spread, depth, IV, IV/HV) and sort keys (OI, difference to theoretical, IV/HV, effective leverage, theta/price, spread) | 1 |
| `option_underlyings` | 188 A | list of underlyings with options | free |
| `option_hedge` | 188 B | protective-put optimizer (B&B + CP-SAT solver service), `HedgeAssessment`, budget / max-loss targets (BUG-131), payload v2 card, form | 3 |

Neutrality: OQ-193 (no buy/sell advice, banned words such as «پیشنهاد», «توصیه», «بخرید»); OQ-410/OQ-431 allowed
objective-named results («بیشترین حفاظت», «کمترین هزینهٔ بدون زیان») and threshold verdicts under it. OQ-194: no
probability of expiring in the money. OQ-198: option answers are deterministic Persian text; an LLM explanation only
later, behind a switch, with a validator that rejects numbers not in the payload.

### 1.2 How an option question is routed

1. **Deterministic gates** in `ConversationTaskStateContracts` (dialogue gate), in this order: hedge rules
   (`OptionHedgeIntentRules`) → hedge follow-up → scenario (171) → screen (172) → underlyings (188 A) → contract
   analytics / volatility (170) → short follow-ups; Feature 168 (`OptionComparisonIntentRules`) separately.
   All are token rules with `MaxMessageLength = 100` and **reject lists**: «بخرم», «پیشنهاد», «توصیه», «یا», «و»,
   «تحلیل», … (168); advice words (170).
2. **LLM interpretation** (Feature 141/178 semantic routing, `gpt-6-luna`, 1,200 output tokens, low reasoning) sees
   only capabilities from `registry.GetEnabled()`. **All seven option capabilities are `GateRoutedOnly = true`**, so the
   interpretation model cannot choose any of them.
3. **Feature 189 rewrite** (`LlmQuestionRewriteProvider`): when the first reading is not understood / needs input, the
   model rewrites the question into the canonical wording of a gate-routed answer (hints for 168: «آپشن خرید»,
   «کال», «اختیار خرید یک سهم»), and the rewrite is kept only if a fixed gate then takes it.

### 1.3 Why the sample question gets the chain table (diagnosis)

The sample message is ~110 characters and contains «پیشنهاد» and «با»/«برای» framing, so every option gate rejects it
(length > 100 and reject word). The interpretation model cannot pick an option capability (GateRoutedOnly), so the
first reading is "not understood / needs input", the F189 rewrite produces something like «اختیار خرید اهرم سررسید
آذر», and the 168 gate accepts that. **The rewrite keeps only what the 168 slot can carry (view, symbol, month) and
drops the amount and the goal.** Result: the call table of اهرم, which is exactly the complaint.
*Status of this diagnosis:* derived from code; to be confirmed on one production log line (admin AI conversation log
shows the rewrite notice «پرسش شما را این‌طور فهمیدیم») during Gate B. It does not change the design.

### 1.4 Weaknesses

| # | Weakness | Effect |
|---|---|---|
| W1 | Option capabilities are invisible to the interpretation model | Any wording outside the token rules either fails or is squeezed through a rewrite |
| W2 | Rewrite target is a single canonical sentence | Budget, goal, risk, expected move, multi-intent are lost by construction |
| W3 | Token rules reject advice words and long messages | The most valuable questions (decision questions) are exactly the ones rejected |
| W4 | No "contract selection" or "position sizing" capability | Even a perfectly understood question has no engine that answers "which contract, how many, for my budget" |
| W5 | No combined plan | «اگر ۱۵٪ رشد کند کدام بیشترین بازده را دارد» needs screen + scenario together; today it is one or the other |
| W6 | Follow-ups only by short regex («دلتاش», «در سررسید؟») | «همین را برای سررسید بعدی», «حالا با رشد ۱۰٪» do not carry the previous decision context |
| W7 | No measurement of option-intent accuracy | Misroutes are found only when the owner notices them |

---

## 2. Goals and non-goals

Goals
- G1. Understand option questions by goal and parameters, including multi-intent and follow-ups, with a typed
  structured output that never invents values.
- G2. A deterministic **contract selection and sizing engine** (budget, real contract size, fees, 5-level book,
  exercise cash, scenarios) built on the existing calculators.
- G3. An answer that first answers the question, then gives conservative / balanced / aggressive options with reasons,
  a return-and-risk table, liquidity limits, budget analysis, assumptions and missing data; the chain table becomes
  supporting information.
- G4. Interactive scenario price and budget on web and mobile; readable text on Telegram.
- G5. No regression in 168/170/171/172/188 answers and wordings; simple questions keep their deterministic route.
- G6. Observable cost, latency, tokens, accuracy and error rate of the new layer.

Non-goals (v1)
- No buy/sell advice, no price forecasts, no probability of profit (OQ-193, OQ-194).
- No multi-leg strategy construction (spreads, straddles) beyond comparing what exists; strategy comparison returns an
  honest "not supported yet" with the nearest supported answer (backlog).
- No new market data source; no order placement.

---

## 3. Proposed architecture

```
message ─┬─► (1a) OptionDomainDetector (deterministic, cheap)
         └─► (1b) general interpretation (F141/178) proposes an option-related intent   ── handover (§3.3)
              │ neither ──► today's pipeline (unchanged)
              ▼
           (2) Simple-question fast path: existing gates (168/170/171/172/188) match
               AND no ComplexitySignal ──► today's route (unchanged)
              │ otherwise
              ▼
           (3) Intent extractor (light LLM, structured JSON, options pack schema, 2.5 s timeout)
              │ fails / times out / invalid / low confidence
              │      └──► (3f) deterministic extractor (reused token parsers) ──► same plan path, flagged
              ▼
           (4) Shared validator (schema, evidence spans, backend parsing, DB resolution) + options pack rules
              ▼
           (5) Options pack plan builder ──► IntentPlan { every asked intent kept; steps executed up to the
               per-turn execution limit; the rest listed as "not executed" with their parameters }  (§7)
              ▼
           (6) Plan executor: existing use cases + new ContractSelection use case
              ▼
           (7) Deterministic composer (payload + Persian text); optional LLM narrative (S4, OQ-198 rules)
```

Placement and reuse (no parallel infrastructure):
- The generic parts (pack registry, envelope schema, evidence rule, value parsers, validator pipeline, context frame,
  plan model + executor, telemetry, rollout modes, circuit breaker) are built once in `Application/AI/SemanticIntent/`
  and are domain-free. **Only the options pack is implemented in this feature** (owner item 9); no other pack, adapter or
  speculative extension point is built. The second pack (later feature) validates the abstraction.
- (1)–(3) live inside the existing dialogue gate in front of the option gates, behind `SemanticIntent:Mode` =
  `Off | Shadow | Canary | Primary` (same rollout vocabulary as `SemanticRoutingMode`; canary cohorts reuse
  `rolloutCoordinator`).
- (3) uses the existing `IAiModelClient` structured-output path, so Feature 195's `AI_MODEL_ROUTE_PROVIDER`
  (ArvanCloud) and its fallback apply. Model key configurable, default the interpretation model (`gpt-6-luna`,
  reasoning low). No new HTTP client.
- (5)(6) produce ordinary `OptionAnalyticsRequest`s for existing capabilities, plus one new capability
  `option_selection` (kind `Selection`). Workflow, billing hooks, task state, payload/card pipeline and Telegram renderer
  are the existing ones.
- Feature 189 rewrite stays for non-option questions. For option-domain messages it is **not** used when (3) produced a
  valid plan (it is the cause of W2), and a rewrite whose target is an option capability becomes a handover (§3.3).

Layering (Clean Architecture / DDD):
- Domain `Financial/Options/Selection/`: `ContractCandidate`, `SelectionCriteria`, `RiskAssessment`, `BudgetFill`,
  `SettlementTerms`, `ExerciseCash`, `ContractSelector` (pure). No I/O.
- Application: generic `SemanticIntent` contracts + options pack (schema records, validator rules, plan builder, frame
  merge), `ContractSelectionUseCase`, `IIntentExtractor` port, `IOptionSelectionSnapshotStore` port.
- Infrastructure: `LlmIntentExtractor` (adapter over `IAiModelClient`), prompt, telemetry sink, EF snapshot store.
- The LLM never computes money, never chooses a contract and never writes numbers into the answer.

### 3.1 OptionDomainDetector (entry 1a)

Deterministic: true when the message has an option word («اختیار»، «آپشن»، «کال»، «پوت»، «کاورد»), a contract-like
token (`IsContractLike`), an option-only term («سررسید» + «اعمال»/«قرارداد»، «پوشش ریسک»، «هج»، «سربه‌سر»، «دلتا»…),
or the active task is an option capability and the message is a follow-up («حالا/همین/برای سررسید بعدی/اگر…»).

### 3.2 ComplexitySignal (step 2)

Any of: a money amount («میلیارد»، «میلیون»، «تومان»، «ریال»), a percentage, goal / decision words («کدام»، «پیشنهاد»،
«مناسب»، «بهترین»، «بخرم»، «بفروشم»، «اعمال کنم»), risk words («ریسک‌پذیری»، «حداکثر زیان»، «تحمل»), expected-move words
(«رشد»، «افت»، «اگر … برسد»), words of two or more option capabilities, a message longer than the gates accept (100
characters), or a follow-up that changes a parameter. With a signal the LLM path runs even when a gate matches.
**Without a signal and with a gate match** the gate answers as today («اختیارهای خرید اهرم را نشان بده» stays
deterministic and costs no LLM call).

### 3.3 Second entry: handover from the general interpretation (owner item 8)

The detector is not the only way in. The general interpretation prompt (F141/178) gains one domain-level entry,
`options_domain` («پرسش دربارهٔ اختیار معامله: زنجیره، انتخاب قرارداد، اندازهٔ موقعیت، سناریو، پوشش ریسک، کاورد کال،
اعمال یا فروش»), registered as a model-visible handover capability with no executor of its own. When the model picks it
(or the F189 rewrite targets an option capability), the turn is handed to the options pack (step 3) with the original
message; the handover is logged as `entry=interpretation`. Detector false negatives (messages the pack should take but
1a missed) are a separate metric and corpus section (§11).

---

## 4. Intent taxonomy

| Intent | Meaning | Executed by |
|---|---|---|
| `chain_view` | show calls/puts of an underlying (table) | 168 (existing) |
| `contract_analysis` | figures of one named contract | 170 (existing) |
| `valuation_compare` | which contracts are cheap/expensive vs theoretical / IV vs HV | 172 screen, sort `Difference` / `ImpliedToHistorical` (existing) |
| `contract_selection` | which contract(s) fit my budget/goal/risk | **new `option_selection`** |
| `position_sizing` | how many contracts with X money | **new**, part of `option_selection` (also alone for a named contract) |
| `scenario_analysis` | P&L if the underlying goes to X / ±N% | 171 for one contract; `option_selection` scenario grid for many |
| `hedge` | protective put for a holding | 188 B (existing; LLM fills `OptionHedgeSpec`) |
| `covered_call` | covered call for a holding | 168 covered-call view today; selection with `stance=covered` in slice 3 |
| `exercise_or_sell` | sell my option or exercise | **new small deterministic tool**, slice 3 |
| `strategy_compare` | spread vs call, collar … | not supported in v1: honest sentence + nearest supported answer; backlog |
| `underlyings_list` | which symbols have options | 188 A (existing) |
| `screen` | market-wide filter/sort | 172 (existing) |
| `volatility` | HV / IV of underlying | 170 (existing) |
| `education` | what is a call / how exercise works | 173 options guide / F186 guide answer |
| `out_of_scope` | not an option question after all | today's pipeline |

---

## 5. Structured output schema (LLM step 3)

Strict JSON schema (OpenAI `json_schema` strict / provider equivalent), mirrored by C# records with
`System.Text.Json` source-generated deserialization. **The model returns text spans, not normalized numbers**; the
backend parses them with the existing Persian number/unit parsers (BUG-131 compound numbers, «برج ۹», Jalali dates).

```jsonc
{
  "schema_version": "1",
  "intents": [                                   // 1..8 (JSON guard), in the order the user asked; all kept
    { "type": "contract_selection", "role": "primary" },
    { "type": "scenario_analysis",  "role": "secondary" }
  ],
  "underlying":   { "status": "stated|absent|ambiguous|inherited", "text": "اهرم" },
  "contract":     { "status": "...", "text": null },              // «ضهرم۹۰۱۲»
  "option_side":  { "status": "...", "value": "call|put|unknown", "evidence": "خرید اختیار" },
  "trade_side":   { "status": "...", "value": "buy|write|hold|unknown" },
  "money": [                                     // 0..3 amounts, each with its role
    { "text": "یک میلیارد تومان", "role": "total_capital|option_budget|max_loss|holding_value|unknown",
      "evidence": "با سرمایه یک میلیارد تومان" }
  ],
  "shares_held":  { "status": "...", "text": null },              // «۱۰ هزار سهم»
  "contracts_qty":{ "status": "...", "text": null },
  "expiry":       { "status": "...", "text": "برج ۹", "relative": "none|next|nearest|same_as_before" },
  "direction":    { "status": "...", "value": "up|down|flat|unknown" },
  "expected_move":{ "status": "...", "text": null },              // «۱۵ درصد رشد», «به ۵۰۰ تومان»
  "risk_appetite":{ "status": "...", "value": "low|medium|high|unknown", "evidence": null },
  "goal":         { "status": "...", "value": "trade_profit|acquire_underlying|protect_holding|income|unknown" },
  "entry_price":  { "status": "...", "text": null },
  "follow_up":    { "is_follow_up": false, "changes": [] },        // ["expiry","expected_move",...]
  "unsupported_parts": [],                                         // e.g. "spread strategy"
  "confidence": 0.0                                                // model self-report, used only as one signal
}
```

Rules in the prompt and enforced by the validator:
- Every non-null `text`/`evidence` must be a substring of the message (after normalization) or of the provided previous
  frame; otherwise the field is dropped as **hallucinated** and counted in telemetry.
- `status = absent` when not in the message; never a default. Defaults are applied later by the backend and are
  shown to the user as «فرض شده».
- `role` of money: `option_budget` only when the message ties the amount to buying options («برای خرید اختیار ۲۰۰
  میلیون»، «بودجهٔ اختیار»); «سرمایه»/«دارایی» alone is `total_capital`; unclear is `unknown`. The validator does not
  upgrade roles. (Owner requirement: total capital ≠ option budget unless stated; handling in OQ-449.)
- Prompt carries: the taxonomy with one Persian example each, the schema, today's Jalali date, and (follow-ups) the
  compact previous frame (symbol, side, expiry, budget, scenario, last capability) — **no market data, no symbol
  list** (symbols are resolved by DB).
- Size: prompt ≈ 1.3–1.8k tokens + the whole message (mostly cacheable static prefix), output ≈ 150–400 tokens,
  max 800, reasoning low. No message truncation (§6).

---

## 6. Validation, ambiguity and fallback

Validator (deterministic; shared pipeline + options pack rules):
1. Schema valid, enums known, exactly one primary intent; any number of secondary intents up to the schema's safety cap
   of 8 (a JSON-size guard, not a product limit). Nothing asked is discarded (§7).
2. Evidence spans present in the message/previous frame; otherwise the field is dropped and the drop is reported in the
   answer's "not understood" line and in telemetry.
3. Parse spans: amounts (unit required; «تومان» default only where the parser already defaults, OQ-437, flagged as
   assumption), percentages, share counts, expiry (Jalali month name or number, «برج ۹», date, «بعدی»).
4. **DB resolution**: underlying via the existing symbol resolver (typos → existing "did you mean"); contract symbol
   must be a listed, unexpired contract; expiry month must match listed expiries of that underlying (several in the
   month → all of them, labeled; none → say so and offer the listed expiries); side must exist for that underlying.
5. Plausibility checks (no fixed ±90% window): a price move must keep the scenario price above zero (a fall > −100% is
   invalid and explained); a target price must be positive; moves beyond the statistical range of the 90-day HV to
   expiry (e.g. > 3σ) are computed **and** marked «فراتر از دامنهٔ معمول نوسان». `max_loss ≤ total_capital`, budget > 0,
   shares > 0; «اختیار فروش» with `goal=protect_holding` → hedge; writing calls with a holding → covered call.
6. Confidence: accept when schema-valid, primary intent known, and every value used by the plan passed 2–4. The
   model's `confidence` < 0.5 only lowers to "conditional answer + one question", never to the table.

Message length (owner item 6): the extractor receives the **whole message** up to the chat input's own limit; there is
no extra truncation. If a message exceeds the model's input budget, the deterministic extractor reads the whole text and
the LLM reads it in order-preserving chunks whose envelopes are merged; nothing is dropped silently.

Ambiguity policy (answer first, ask second):
- Missing underlying → the only blocking case: ask for the symbol, keep every other parameter in the task state
  (BUG-131 pattern). Free.
- Missing expiry → evaluate every listed expiry ≤ 90 days (OQ-452), grouped per expiry, never ranked across expiries.
- Missing budget → contracts are analyzed **independently of any budget** (per-contract measures, cost of one contract,
  most contracts the book can fill) and the budget field is empty on the card.
- Amount stated as capital, not as an option budget → OQ-449 (rev 2): never treated as the option budget.
- Missing side with «خرید اختیار» → calls, stated as assumption, put chip offered (OQ-450).
- Missing expected move → no scenario-based leader; objective leaders + HV statistical reference (§8.4, OQ-451).

Fallback (never silently degrade to the general table):

| Failure | Behavior |
|---|---|
| LLM timeout (2.5 s), provider error, 403, invalid JSON, schema violation | Deterministic extractor (3f): reuses the hedge/168/171 token parsers on the whole message to read symbol, side, money, %, expiry; intents inferred from ComplexitySignal words. Answer carries «برخی جزئیات پرسش را با اطمینان کامل نخواندم» and the understood parameters as editable chips. |
| Extractor also cannot find the underlying | Ask for the symbol (free), parameters kept |
| Plan step fails (no data / stale book) | That section says why; other sections still answer; never replaced by the chain table |
| Unsupported intent (`strategy_compare`, and `exercise_or_sell` before S3) | Kept in the plan, announced «این بخش هنوز پشتیبانی نمی‌شود» with its parameters, plus the nearest supported answer |
| Switch `Off` | Exactly today's behavior |

Circuit breaker: after N consecutive LLM failures in M minutes the layer goes deterministic-only for a cool-down,
reported in telemetry. No retries inside the turn (F195 provider fallback is the only second call, transport errors only).

---

## 7. Plan building and tool composition

`OptionPlanBuilder` maps the validated intent set to ordered steps (pure, table-driven, unit tested). **Every intent and
parameter the user stated stays in the plan and in the task state** (owner item 6). Only *execution* is limited:

- Per-turn execution limit (config, default 3 tool steps, because each step is a full answer section and a latency
  cost). Steps beyond the limit are listed in the answer as «اجرا نشد در این پاسخ» with one-tap chips that carry their
  full parameters; nothing is lost.
- Billing = the most expensive executed step (OQ-455, approved).

| Intents | Steps |
|---|---|
| selection (+ sizing) | `option_selection` |
| selection + scenario («اگر ۱۵٪ رشد کند کدام بیشترین بازده») | `option_selection` with the user's scenario as a stated criterion |
| scenario + named contract | 171 |
| valuation_compare with underlying | 172 screen limited to the underlying, sort by `Difference` |
| hedge (+ other intents) | 188 B with `OptionHedgeSpec` from the frame, **plus** the other executable steps (e.g. scenario on the chosen put, selection of calls); none is dropped |
| covered_call + shares | 168 covered-call view (S2); `option_selection stance=covered` (S3) |
| chain_view + complexity | `option_selection` first, chain table as supporting section (collapsed) |
| exercise_or_sell | S3 tool; before S3 an announced "not yet" + contract analysis |

Conversation context: the task state keeps a typed `OptionDecisionFrame` (underlying, side, expiry(s), allocated budget
and capital with their roles, max loss, expected move, risk, goal, all asked intents incl. not-executed ones, last
capability, answer id, snapshot id). Follow-ups:
- «همین تحلیل را برای سررسید بعدی انجام بده» → `expiry.relative = next` → next listed expiry after the frame's.
- «حالا با فرض رشد ۱۰ درصدی مقایسه کن» → `expected_move` replaced, everything else inherited.
- «بقیه را هم انجام بده» → runs the not-executed steps of the frame.
- Existing short follow-ups («دلتاش»، «در سررسید؟»، hedge follow-ups) keep their regex path first.
Merge is deterministic: explicit new values replace, `inherited` keeps, nothing else changes.

---

## 8. Contract selection and sizing engine (`option_selection`)

Pure Domain code over a snapshot (chain + 5-level books + underlying quote + HV/IV + fees + risk-free rate + settlement
terms), reusing 168/169/170/171 calculators. Deterministic, decimal money, ties broken by contract symbol (ordinal).
Works the same for **calls and puts** (bought options in v1).

### 8.1 Inputs
Side (call or put), expiries, **allocated option budget `B`** (optional; only when the user tied an amount to buying
options or set it on the card), stated capital `K₀` (optional, never used as `B`), max loss `L` (optional), expected
move or target price (optional), risk appetite (optional), goal (`trade_profit` | `acquire_underlying`), optional
position limit (OQ-411 config, aggregate per contract).

### 8.2 Data completeness — nothing removed without a reason, nothing invented (owner item 12)

Every contract of the requested side/expiries is in the snapshot with a `DataStatus` and per-measure availability:

| Condition | Treatment |
|---|---|
| Book stale (`IsOrderBookCurrent` false) | Shown with its last book and timestamp; measures from last prices are computed and labeled «دفتر سفارش قدیمی (زمان)»; **not sized and not a leader** (not executable now) |
| No ask (nothing to buy) | Shown; cost/sizing «ناموجود: پیشنهاد فروشی در دفتر نیست»; measures from last trade/close labeled; not a leader |
| No bid | Spread «تعریف‌نشده»; fails the liquidity floor; shown with that reason |
| IV does not converge | IV and IV-based Greeks «ناموجود: نوسان ضمنی همگرا نشد»; Δ and theoretical value computed from the 90-day HV and labeled «بر پایهٔ نوسان تاریخی» (a different, named method, not a substitute value); if HV is also unavailable, Δ is «ناموجود» and the risk level uses the other dimensions only |
| Missing last trade / OI / trade value | That measure «ناموجود»; liquidity judged on the book alone, stated |
| Expired or not yet tradable | Excluded, counted with the reason |

The answer has a compact «قراردادهای کنارگذاشته یا ناقص» line with counts per reason; the card lists them on demand. No
value is filled with a default, an interpolation or a neighbor's figure.

### 8.3 Per-contract measures (existing formulas unless marked new)
- Price basis: best ask; **fill price** for a sized quantity by walking the 5 ask levels (`Fill`).
- Breakeven at expiry incl. trade and exercise fees (168), for calls K + premium·(1+fees), for puts K − premium·(1+fees);
  distance to breakeven in % of today's price and in σ units of the 90-day HV to expiry (new, `z_BE`).
- Intrinsic and time value; moneyness (ITM / ATM ±3% / OTM, 168 bands, side-aware).
- Theoretical BSM value (HV, adjusted closes, OQ-199), IV, difference to theoretical (172), IV/HV.
- Greeks (170); **|Δ| is used everywhere a delta band applies**, so calls (Δ > 0) and puts (Δ < 0) are classified alike.
- Simple leverage = S / premium; effective leverage = |Δ|·S / premium.
- **Effective cost (new)**: time value + fees per share as % of S (what is paid above intrinsic value); for
  `acquire_underlying`, the effective purchase (call) or sale (put) price per share = K ± premium·(1+fees) ± exercise
  fee and tax per share, compared with buying/selling the share today.
- Liquidity: relative spread, depth of the 5 ask levels (contracts), OI, today's trade value, last trade date. **Daily
  volume is never used as fillable quantity.**
- Scenario P&L at expiry (171 `ExpiryProfitLoss`): rial and % of total cost, on the grid and at the user's move.
- Max loss = total cost (bought options).

### 8.4 Risk level — several dimensions, not delta alone (owner item 1)

`RiskAssessment` per contract, level = the highest of its dimension levels (thresholds config, OQ-453):

| Dimension | Low | Medium | High | Very high |
|---|---|---|---|---|
| \|Δ\| | ≥ 0.60 | 0.35–0.60 | 0.10–0.35 | < 0.10 |
| Breakeven distance `z_BE` (σ to expiry) | ≤ 0.25 | 0.25–0.75 | 0.75–1.5 | > 1.5 |
| Time to expiry | > 20 sessions | 10–20 | 5–10 | < 5 |
| Liquidity | passes floor with depth ≥ requested n | passes floor | below floor (spread > 10% or depth < 1) | no ask / stale book |

- Contracts with **|Δ| < 0.10** (far out of the money) are kept in the table and in objective lists where they qualify,
  always tagged «بسیار دور از پول — احتمال بی‌ارزش شدن بالا»; they can lead an objective only when the user's own
  scenario puts them in the money, never by the HV reference alone, and never appear as a conservative or balanced
  option.
- The three answer groups are by risk level: «محافظه‌کارانه‌تر» = Low/Medium, «متعادل» = Medium/High, «تهاجمی» = High/Very
  high (a contract appears in one group: its level's first group). Risk appetite only orders the groups.

### 8.5 Leaders by objective, not one scenario winner (owner items 3, 7)

For each group and expiry, the engine names the leading contract **per objective** among eligible, executable contracts
(current book, ask present, liquidity floor):

| Objective | Measure (lower/higher wins) |
|---|---|
| «کمترین فاصله تا سربه‌سر» | `z_BE` ↓ |
| «کمترین هزینهٔ مؤثر» | effective cost ↓ (for `acquire_underlying`: effective purchase/sale price vs today) |
| «بیشترین بازده در سناریوی شما» | P&L % at the user's move/target ↑ — **only when the user stated a move or target** |
| «ارزان‌تر نسبت به ارزش نظری» | (ask − theoretical)/theoretical ↓, with IV/HV shown |
| «نقدشونده‌ترین» | relative spread ↓, then depth ↑, then trade value ↑ |

- Without a stated move, no contract is ranked by scenario return. The HV ±1σ move to expiry is shown as a **statistical
  reference column** («دامنهٔ آماری، نه پیش‌بینی»), together with the fixed grid −20…+30%, but it does not pick a leader.
- **«مناسب‌تر برای هدف شما»** (owner item 7) is used only when the user stated a goal and at least one quantitative
  criterion (allocated budget, max loss, expected move/target, risk appetite). The fit order is fixed and shown:
  constraints first (within `min(B, L)`, risk level ≤ appetite, executable), then the objective that matches the stated
  goal (trade with a move → scenario return at that move; acquire → effective purchase price; no move → breakeven
  distance). The sentence always carries its criteria and assumptions and the fixed line «این مقایسه بر اساس معیارهای
  شماست؛ توصیهٔ قطعی خرید یا فروش نیست و بازدهی تضمین نمی‌شود». No buy/sell imperative, no guarantee wording; the other
  banned words of OQ-193 stay banned.
- Table: the leaders (deduplicated) + up to 2 alternatives per group per expiry; all other contracts in the expandable
  full list; the chain table as a collapsed supporting section.

### 8.6 Sizing (new `BudgetFill`) and capital (owner items 2, 5)

- **Contracts are analyzed independently of any budget first** (measures, cost of one contract, most the book can
  fill). Sizing runs only against an **allocated** budget.
- Allocated budget `B`: stated as an option budget, or set on the card. A stated capital `K₀` is never used as `B`
  (OQ-449 rev 2). When only `K₀` is known, the answer shows a «سناریوهای فرضی تخصیص» table at 10%, 25%, 50% and 100% of
  `K₀`, headed «فرضی؛ پیشنهاد تخصیص نیست», with 100% labeled «کل سرمایه — فقط برای مقایسه»; the card's allocation field
  starts empty and the user sets it.
- `trade_profit`: largest `n` with Σ(level price × size × n_level)·(1 + trade fee) ≤ min(B, L), limited by book depth and
  position limit. Outputs n, VWAP, total cost, remaining, stop reason (budget | book depth | position limit). When the
  book is the limit: «با عمق فعلی سفارش‌ها فقط n قرارداد قابل خرید است». For calls held to expiry in the money, the
  exercise cash need (below) is shown as a warning against the remaining allocation.
- `acquire_underlying`: **exercise cash is part of the sizing constraint from the start**: largest `n` with
  premium cost(n) + exercise cash(n) ≤ B (or `K₀` when the user's stated goal is acquisition and he gave only capital,
  stated as such), where exercise cash(n) = n × size × K + exercise fee + the settlement taxes/fees of `SettlementTerms`.
  For puts (deliver shares): the share requirement n × size is checked against the stated holding.
- **Settlement validation before any acquisition result** (owner item 5): `SettlementTerms` are built from a versioned,
  owner-approved configuration (exercise fee rates, transfer tax, settlement type per contract where TSETMC provides it,
  exercise window, effective dates, source reference). If any term needed for this contract is missing, expired by date
  or not applicable (e.g. contract not physically settled, outside the exercise window), the acquisition sizing is **not
  presented as executable**: the answer states which term is unverified and shows only the premium-side analysis
  (OQ-457 rev 2).

### 8.7 Recalculation — whole eligible set, ranking redone (owner item 4)

- At answer time the engine stores an `OptionSelectionSnapshot`: **all** contracts of the requested side/expiries with
  their books, statuses, quote, HV/IV inputs, fees and settlement terms (not just the rows shown). Stored server-side
  (new table, compressed JSON, owner/user/message ids, created at, expires after 30 days; daily cleanup job), not in the
  payload (§9.1).
- `POST …/option-selection/recalculate {budget, scenarioPrice | scenarioMove}` reruns the **full engine** on that snapshot:
  eligibility, risk levels, leaders, fit order, sizing — so leaders can change («مناسب‌تر» or an objective leader moving
  to another contract is shown with «تغییر کرد»). Free, rate-limited, inputs only in the body.
- An expired snapshot answers «این پاسخ قدیمی است؛ برای قیمت‌های فعلی دوباره بپرسید» (normal credit).

### 8.8 Performance
A chain of one underlying is ≤ ~200 contracts per expiry; all measures are O(contracts × grid) with grid ≤ 9 points.
Full engine run < 50 ms per expiry, so recalculation over the whole snapshot stays well under 200 ms. No solver needed.

---

## 9. Response model and UX

### 9.1 Payload
New `OptionAnalyticsKind.Selection`, payload `optionSelection` v1 (existing option payload envelope and refresh scope):
`question` (understood parameters, each with source `stated | inherited | assumed`; asked intents with
`executed | not_executed | unsupported`), `headline`, `groups[3]` (risk group → objective leaders with why-lines from
measures, risk dimensions), `fit` (only under §8.5 conditions: contract, criteria, assumptions), `comparisonRows`,
`scenarioGrid` (prices × rows, rial and %, HV reference column), `sizing` (allocated budget or null, hypothetical
allocation rows when only capital is known, n/VWAP/cost/remaining/stop reason, exercise cash and settlement status),
`liquidityNotes`, `excluded` (counts and reasons), `assumptions`, `missingData`, `chainRef`, `asOf`, `fees`,
`snapshotId`, `snapshotExpiresAt`.

### 9.2 Text order (web, mobile, Telegram)
1. Direct answer to the question, with what was assumed and the neutrality line.
2. Groups (محافظه‌کارانه‌تر / متعادل / تهاجمی) with objective leaders and the reason for each; «مناسب‌تر برای هدف شما»
   only under §8.5 conditions.
3. Return/risk table (breakeven and its σ distance, |Δ|, risk level, effective cost, effective leverage, cost of one
   contract, max loss, scenario return).
4. Liquidity and execution limits.
5. Budget analysis: allocated budget sizing, or hypothetical allocation rows; exercise cash and settlement status.
6. Not executed / not supported parts of the question with their parameters; excluded or incomplete contracts.
7. Assumptions and missing data; one optional question chip («چه مبلغی را برای خرید اختیار در نظر دارید؟»).
8. Supporting: «جدول کامل اختیارهای …» (collapsed / button; no extra credit).

### 9.3 Interactivity (web and mobile web; Android uses the web views)
- Allocation field (empty unless stated), scenario slider (underlying price at expiry) and ±% chips.
- Every change calls the recalculation endpoint (§8.7) on the stored snapshot; the whole card (groups, leaders, fit,
  table, sizing) is replaced by the response; changed leaders are marked. 300 ms debounce, last response wins.
- «به‌روزرسانی با قیمت‌های فعلی» re-asks the question (normal credit).

### 9.4 Telegram
Text answer in the same order, the table as aligned lines, scenario grid shortened to 3 points + the HV reference,
hypothetical allocation rows as lines, follow-up suggestions as text («با بودجهٔ ۲۰۰ میلیون تومان حساب کن»، «حالا با فرض
رشد ۱۰ درصدی مقایسه کن»). Each such follow-up recomputes on a fresh snapshot (Telegram has no slider). No gateway change.

---

## 10. Credits (OQ-455 — approved by the owner 2026-12-08)

| Turn | Credits |
|---|---|
| Intent extraction (any outcome) | free |
| Clarification (symbol missing) | free |
| `option_selection` answer with at least one compared contract | 3 |
| Multi-intent turn | the most expensive **executed** step |
| Recalculate (allocation/scenario on the card) | free, rate-limited |
| Existing capabilities reached through the layer | their current price |
| Optional LLM narrative (S4) | decided when S4 comes |

---

## 11. Observability (principle 10)

Per turn, structured log + metrics (no message text in metrics; hashed query as today):
`option_intent.mode` (Off/Shadow/Canary/Primary), `entry` (detector | interpretation_handover | follow_up), `path` (fast_path | llm | deterministic_fallback), `latency_ms`,
`input_tokens`, `output_tokens`, `cached_tokens`, `cost` (from `ModelPrices`), `provider`, `schema_valid`,
`hallucinated_fields`, `primary_intent`, `intent_count`, `final_capabilities`, `fallback_reason`, `clarified`,
`circuit_state`. Admin: a filter on the existing AI conversation log (F164) by `option_intent.path` and a small summary
tab (per day: calls, p50/p95 latency, error rate, fallback rate, cost) — compact tabs per the owner's admin UI rule.

Accuracy:
- Offline golden corpus (≥ 150 Persian option questions: the owner's 10 examples, existing gate tests' wordings,
  paraphrases, multi-intent, follow-up pairs, calls and puts, long questions, and a **domain-detector false-negative
  section** of option questions without option words) with expected intents and parameters; live eval behind an env flag like
  `SAPIO_LIVE_REWRITE_EVAL`. Target: primary-intent accuracy ≥ 95%, parameter exact-match ≥ 90%, zero hallucinated
  values accepted.
- Shadow mode in production first: the LLM runs and is logged next to the deterministic decision; the owner sees the
  disagreement list before Canary.

---

## 12. Cost and latency

- One extra light call only for option-domain messages **with** a complexity signal (simple ones take the fast path).
- Tokens per call ≈ 1.5k in + the message (largely static prefix, cacheable) + ≤ 400 out. Price comes from the configured
  `ModelPrices` row of the routed model; measured in Shadow week, not estimated here.
- Latency budget: LLM p95 ≤ 2.5 s (hard timeout), selection compute < 50 ms, total option turn p95 ≤ 4 s.
- Risk: OpenAI direct from the prod IP fails ~45% with region 403 (Feature 195 thread). Until F195 routes to ArvanCloud,
  the layer would fall back often; recommendation: ship in `Shadow`, move to `Canary` only after F195 is live and the
  shadow error rate < 2%.

---

## 13. Delivery slices (each with its own Gate B task list; one Gate A for the whole design)

Owner rule (2026-12-08): all slices land on `feature/196-option-decision-support`; nothing reaches `develop` or a tag
before a full staging test.

| Slice | Content | Switch |
|---|---|---|
| S1 | Generic Semantic Intent Layer infrastructure (pack registry, envelope schema, evidence rule, value parsers, validator pipeline, context frame, plan model/executor, telemetry, rollout modes, circuit breaker) with **only the options pack**: detector, interpretation handover (§3.3), complexity signal, extractor + schema, options validator rules, deterministic fallback, plan builder for existing capabilities, golden corpus; Shadow mode | `SemanticIntent:Mode` |
| S2 | `option_selection` engine (calls and puts, data-completeness rules, multi-dimension risk, objective leaders, fit, sizing incl. acquisition with exercise cash, settlement validation), snapshot store + full recalculation, payload + web/mobile card, Telegram text, credits | `OptionAnswers:SelectionEnabled` |
| S3 | Covered-call selection (`stance=covered`), exercise-or-sell tool | same switches |
| S4 (optional) | LLM narrative over the payload with number validator (OQ-198), PNG picture for Telegram | `…:NarrativeEnabled` |

---

## 14. Edge cases

1. Expiry month passed or expires today/tomorrow («برج ۹» on 17 Azar with Azar expiry in 2 days) → shown with a
   "few days left" warning; next expiry offered as follow-up chip; no silent switch.
2. Two expiries in the same Jalali month → both, separate groups.
3. Underlying has no options / no calls / no puts → existing 188 A sentence + list link.
4. All books stale (market closed, sync failed) → measures computed on last prices but **nothing sized**, answer says
   when the book was last seen.
5. Budget smaller than one contract (even the cheapest) → say so with the cost of one contract of each profile.
6. Budget larger than all 5 levels can fill → n = depth, "execution limit" note, remaining shown.
7. Position limit configured and reached → n capped, reason stated.
8. Ask present but no bid (one-sided book) → spread undefined → excluded from ranking by liquidity floor, warned.
9. IV does not converge / deep ITM with zero time value → IV-based figures «ناموجود» with the reason; Δ and theoretical
   value from HV, labeled (§8.2); never dropped silently.
10. Contract size differs across contracts of the same underlying (adjusted after capital increase) → per-contract size
    everywhere (168/188 G10 lesson).
11. Amount without unit («با ۵۰۰») → ask unit only if no default rule applies; otherwise assume toman (OQ-437) and say so.
12. «حداکثر تحمل ۵۰ میلیون تومان زیان» with 500M capital → spendable cap 50M; text explains why.
13. Expected move as target price («اگر به ۴۰۰ تومان برسد») → converted with the share price unit check (rial/toman).
14. Negative move with a call («اگر ۱۰٪ افت کند کدام…») → answered (losses) and the put side offered as a chip.
15. Contract symbol of another underlying than the named symbol → validator conflict → ask which.
16. Follow-up after a non-option answer («همین را برای سررسید بعدی») → no option frame → normal pipeline.
17. LLM returns a symbol not in the message (hallucination) → dropped, counted; underlying asked.
18. Very long or multi-paragraph messages → whole text read, chunked if over the model input budget (§6); intents beyond the execution limit kept and listed (§7).
19. English / Finglish wording («best call for ahrom») → same schema; symbol resolver handles transliteration as today.
20. Market data older than the latest session (holiday) → `asOf` shown; no "today" wording.

21. Put chains: |Δ|, breakeven below the strike, effective sale price for `acquire_underlying` (deliver shares) checked
    against the stated holding.
22. Recalculation after the snapshot expired → «این پاسخ قدیمی است…», re-ask charged normally.
23. A budget change on the card moves a leader or the «مناسب‌تر» contract → the card marks the change.
24. A message with more intents than the execution limit → executed sections + «اجرا نشد در این پاسخ» list with chips.
25. Settlement term missing/expired for an acquisition question → premium-side analysis only, the term named.

---

## 15. Regression protection

- Every wording in the current gate test suites (168/170/171/172/188, BUG-128/131 hedge wordings, F189 rewrite tests)
  becomes a routing regression test that runs with the layer **Off, Shadow and Primary** and must reach the same
  capability with the same slot values. Simple questions must not call the LLM (asserted with a counting fake).
- Hedge, covered-call and scenario engines unchanged; selection is a new module that only calls them.
- Architecture tests: Domain `Selection` has no Application/Infrastructure dependency; the extractor port is owned by
  Application.
- Frontend: existing option card tests stay green; new card has vitest + a browser check (like
  `test:option-hedge-answer-browser`), light/dark, 360 px.

---

## 16. Acceptance criteria (draft for Gate B)

- AC-01 The sample question returns an `option_selection` answer for اهرم calls of the Azar expiry(ies) whose first
  paragraph answers the question; the 1 billion toman is treated as capital, never as the option budget: hypothetical
  allocation rows (10/25/50/100%, labeled hypothetical) and an empty allocation field; the chain table appears only as
  supporting information.
- AC-02 All 10 owner examples route as: 1 → 168 table (fast path, no LLM call); 2 → selection (Azar; budget handling
  per OQ-449); 3 → selection with «بیشترین بازده در سناریوی شما» at +15%; 4 → 172 screen limited to خودرو sorted by
  difference to theoretical; 5 → selection with spend cap 50M and 500M stated as capital; 6 → 188 hedge for 200,000
  وبملت; 7 → covered call for 10,000 اهرم (168 view in S2, selection in S3); 8 → exercise-or-sell (S3; before S3 an
  announced "not yet" + contract analysis); 9 → previous analysis on the next listed expiry; 10 → previous analysis with
  +10% as the stated scenario.
- AC-03 **Calls and puts**: the same fixtures run for a call chain and a put chain; |Δ| bands, breakeven direction,
  moneyness, effective cost and scenario P&L are correct for both; a put with Δ = −0.7 is Low on the Δ dimension.
- AC-04 Risk level is the highest of its dimensions; a contract with |Δ| ≥ 0.6 but 3 sessions to expiry is not Low; a
  contract with |Δ| < 0.10 is tagged, is never in the conservative or balanced group, and leads an objective only under
  the user's stated scenario.
- AC-05 Without a stated move, no leader is chosen by scenario return; the HV reference column is shown and labeled.
- AC-06 «مناسب‌تر برای هدف شما» appears only with a stated goal and a quantitative criterion, always with criteria,
  assumptions and the fixed line; no banned word (OQ-193 list) and no guarantee wording in any text.
- AC-07 Sizing goldens from a production chain snapshot (n, VWAP, total cost, remaining, stop reason) match hand
  computations to the rial, incl. mixed contract sizes and a book-limited case; daily volume never limits or extends n.
- AC-08 **Exercise-cash sufficiency**: in `acquire_underlying`, n satisfies premium cost + exercise cash ≤ allocation
  (golden where the premium-only n would be larger); with a missing or expired settlement term, no acquisition sizing is
  shown as executable and the unverified term is named.
- AC-09 **Recalculation**: runs on the snapshot of all contracts, redoes eligibility/risk/leaders/fit/sizing; a fixture
  where a new budget or scenario **changes the leader** shows the change; results equal a fresh engine run on the same
  snapshot; expired snapshot answers as specified.
- AC-10 **Data completeness**: fixtures with a stale book, no ask, no bid, non-converging IV and missing OI show those
  contracts with their reasons and labeled measures; none is silently dropped and no measure is filled with a
  substitute value.
- AC-11 **Long questions**: a 1,500-character multi-paragraph question keeps all its parameters (golden); no truncation
  below the chat input limit.
- AC-12 **Multi-intent without loss**: a question with 5 intents keeps all 5 in the plan and task state; executed steps
  answer, the rest are listed with their parameters and chips; «بقیه را هم انجام بده» runs them. Hedge + another intent
  runs both.
- AC-13 **Domain-detector false negatives**: corpus section of option questions without option words (e.g. «ضهرم۹۰۱۲ رو
  نگه دارم یا بفروشم»، «با ۵۰۰ میلیون روی اهرم برای آذر پوزیشن اهرمی بگیرم») reaches the options pack through the
  detector or the interpretation handover; detector recall and handover rate are reported separately.
- AC-14 LLM failure (timeout, 403, invalid JSON, hallucinated field) never produces the bare chain table for a
  message with a complexity signal; fallback answers or asks for the symbol with the parameters kept.
- AC-15 Golden corpus (≥ 200 questions incl. the sections above): primary intent ≥ 95%, parameters ≥ 90%, 0
  hallucinated values accepted.
- AC-16 Telemetry fields of §11 (incl. `entry`) present for every option-domain turn; admin summary shows them.
- AC-17 All existing option routing tests pass with the layer Off/Shadow/Primary; simple questions make zero
  extraction calls; no new failures outside `specs/test-baseline.md`.
- AC-18 Web (desktop, 360 px mobile) and Telegram renderings checked with fixtures; credits charged per §10.
- AC-19 Full staging test of the feature branch by the owner before any merge into `develop`.

---

## 17. Open questions

Rev 2 reflects the owner's Gate A corrections of 2026-12-08. Items marked "owner decided" are recorded as decided; the
others are proposals for the final Gate A.

| # | Question | Rev 2 proposal / decision | Alternatives |
|---|---|---|---|
| OQ-448 | Neutrality wording. | **Owner decided:** «مناسب‌تر برای هدف شما» allowed with stated quantitative criteria and assumptions (§8.5); no definitive buy/sell advice and no return guarantee; other OQ-193 banned words unchanged. | — |
| OQ-449 | An amount stated as capital. | **Owner decided:** never the option budget; contracts analyzed independently; allocation set interactively. Proposal for display: hypothetical allocation rows at 10/25/50/100% of capital, labeled hypothetical, 100% «فقط برای مقایسه»; card field empty. | No allocation rows at all (only the empty field) |
| OQ-450 | Missing side with «خرید اختیار». | Calls, stated as assumption, put chip offered. | Ask first |
| OQ-451 | No expected move stated. | **Owner decided:** no leader by a hypothetical scenario; objective leaders (§8.5); HV ±1σ as a labeled statistical reference + grid −20…+30%. | — |
| OQ-452 | Expiries when none is named. | All listed expiries ≤ 90 days, grouped, never ranked across expiries. | Nearest only; all expiries |
| OQ-453 | Risk classification. | **Owner decided:** |Δ| for calls and puts, |Δ| < 0.10 handled, not delta alone. Proposal: four dimensions and thresholds of §8.4 (config). | Fewer dimensions (|Δ| + breakeven σ only) |
| OQ-454 | Liquidity floor. | Relative spread ≤ 10%, ≥ 1 contract at a current ask. | Also minimum OI or trade value |
| OQ-455 | Credits. | **Owner approved:** selection 3; extraction and recalculation free; multi-intent = most expensive executed step. | — |
| OQ-456 | Recalculation source. | **Owner decided:** full eligible set, ranking redone. Proposal: server-side snapshot table, compressed, 30-day retention, daily cleanup (§8.7; one migration). | Shorter retention (7 days) |
| OQ-457 | Settlement rules. | **Owner decided:** exercise cash inside acquisition sizing; rules/fees validated before results. Proposal: versioned owner-approved `SettlementTerms` config with source and effective dates; unverified term → no executable acquisition sizing. The values themselves are confirmed with the owner at Gate B. | Read terms from an exchange source automatically (no confirmed source yet) |
| OQ-458 | Model for the extractor. | Same route as interpretation (`gpt-6-luna`, low reasoning) via F195 routes; configurable. | A cheaper model when available |
| OQ-459 | First release scope. | S1 + S2 on the feature branch, staging test, then `develop`; S3 after; strategy comparison to backlog. | Everything in one release |
| OQ-460 | Generic layer vs options-only. | **Owner approved:** generic infrastructure, only the options pack implemented now. | — |
| OQ-461 | Second entry into the options pack. | **Owner decided:** handover from the general interpretation. Proposal: a model-visible `options_domain` handover entry in the interpretation registry + F189 rewrite targets → handover (§3.3). | A domain field added to every interpretation output |
| OQ-462 | Per-turn execution limit. | 3 executed tool steps per turn (config); the rest kept, listed and one tap away; nothing dropped. | 2 steps; no limit (latency risk) |

---

## 18. Risks

- LLM availability from prod (region 403) until F195 is live → Shadow first, deterministic fallback always.
- Over-trust: users may read profiles as advice → fixed neutrality line, objective names, assumptions block (OQ-448).
- Stale books outside trading hours → nothing sized on stale data (edge 4).
- Prompt/schema drift between providers (strict json_schema support on ArvanCloud) → the F195 probe result decides;
  validator is the safety net in any case.
- Scope size (XL) → slices with switches; each slice testable alone.

---

## 19. Target architecture: "Sapio Semantic Intent Layer" — gap, cost, and whether options is the first slice

Added 2026-12-08 on the owner's request (image «پیشنهاد بلندمدت برای معماری ساپیو»: one shared question-understanding
layer with schemas, and domain tools for options, stock analysis, funds, screening, portfolio analysis, risk
management). Goal: **the user never needs to know Sapio's routes or tools to phrase a question.**

### 19.1 What exists today (measured on `develop` 7ef6326)

| Element of the target | Today | Distance |
|---|---|---|
| One shared understanding step | Partly. Feature 141/178 interpretation (LLM, `QueryInterpretation` record: candidates, entity mentions, metrics, period, comparison, presentation, missing/unsupported parts, evidence, confidence band) + validator + DB entity resolution + rollout modes (`Legacy/Shadow/Canary/SemanticPrimary/Rollback`). This is a real foundation. | **Small–medium** |
| Every capability visible to that step | **No.** 43 registered capabilities; **18 are `GateRoutedOnly`** (all 7 option capabilities, funds portfolio/holders/categories, major shareholders and holdings, green-value buyers/ranking, symbol snapshot, valuation gauges, production-sales trend, help). The model cannot choose them. | **Large** — this is the core gap |
| Typed, domain-specific schemas | **No (shared generic slots only).** 28 generic `QuerySlotType`s; domain parameters travel as strings in the `metricSet` slot («kind=hedge;qty=…;budget=…»). Typed specs exist but only *behind* the gates (`OptionHedgeSpec`, `OptionScenarioSpec`, `OptionScreenSpec`, fund requests). | **Medium** — specs exist, need to become the schema contract |
| Domain tools | **Yes, strong.** Deterministic use cases per domain (options 167–172/188, funds 179/180/185/187, shareholders 181/182, valuation 184/190, statements, monthly reports). Matches the "domain tools" boxes for options, stock analysis, funds, screening. | **None** for these four; **large** for portfolio analysis (only option practice portfolio exists) and general risk management (only protective-put hedge) |
| Understanding by rules | 29 `*IntentRules` files (~6,000 lines) and 21 `TryMatch` gates run **before** the model, each with length limits and reject words. They decide most domain answers today. | Gates must become a fast path, not the decider |
| Workaround for unseen capabilities | Feature 189 rewrite: model rewrites the question into one canonical sentence that a gate accepts. Loses parameters by design (§1.3). | Replaced by the layer for every domain that gets a schema |
| Multi-intent | `QueryInterpretation` has a candidate list and `RequestedOperations`, but one capability executes per turn. | **Medium** (plan executor, §7, is generic) |
| Conversation context | Task state per active capability + per-domain regex follow-ups. | **Medium** (typed frame per domain, §7) |
| Monitoring of understanding quality | Canary telemetry for semantic routing; no per-domain accuracy corpus. | **Small–medium** |

In one sentence: **the bottom (tools, data, entity resolution, rollout switches) is ~70–80% there; the middle (one
layer that sees every capability through typed schemas, multi-intent plans) is ~25–35% there**, and the gap is
concentrated in the 18 gate-routed capabilities and the string-encoded parameters.

### 19.2 Target shape inside this repository (evolution, not rewrite)

```
message ─► Semantic Intent Layer (Application, one port IIntentUnderstanding)
             1. deterministic pre-selection of candidate domains (keywords, active task, entity types)  ── cheap
             2. fast path: an exact gate match without complexity signal  ── no LLM call
             3. ONE structured LLM call with the schemas of only the pre-selected domains (union schema)
             4. shared validator: evidence spans, units/numbers parsed by backend, DB entity resolution
             5. domain pack validator + plan builder  ─► Plan(all intents kept; execution limit per turn)
             6. plan executor ─► existing capability executors (domain tools) ─► composer
```

- **Domain pack** = `{ code, detector words, JSON schema fragment + typed record, validator, plan builder, follow-up
  merge, golden corpus }`, registered like capabilities today. The options design (§3–§7) is exactly one pack; the shared
  parts (detector, schema envelope, evidence rule, number/unit/date parsing, validator pipeline, plan executor,
  telemetry, shadow/canary, circuit breaker, fallback) are written generically from the first slice.
- `QueryInterpretation` stays as the "stock analysis" pack's output for the 25 model-visible capabilities (adapter, no
  behavior change), so nothing that works today is re-built.
- Gate rules are kept and reused as (a) the fast path and (b) the deterministic fallback extractor of their pack;
  they stop being the only way in.
- The F189 rewrite is switched off per domain as its pack goes to `Primary`; it stays for domains without a pack.

### 19.3 Phases, effort and risk

Effort is in "slices" of the size this project has been shipping (one Gate A/B + PR of the size of Feature 189 or the
188 hedge-answer change); calendar time depends mostly on review/approval turnaround, so it is not promised here.

| Phase | Content | Size | Main risks |
|---|---|---|---|
| P0 = this feature S1 | Generic layer skeleton + **options pack**, Shadow mode, telemetry, corpus | 2–3 slices (≈ +25% over an options-only layer, for the generic envelope/pack registry) | LLM availability from prod until F195; strict-schema support on ArvanCloud |
| P0′ = this feature S2–S3 | Option selection engine, card, Telegram, covered call, exercise-or-sell | 3–4 slices | Correctness of sizing/settlement (goldens from a prod snapshot) |
| P1 | Packs for the other gate-routed domains: funds (179/180/185/187), shareholders (181/182), valuation buyers/ranking (184/190), hedge typed spec unified with options pack | 1–2 slices per domain, 4 domains | Regressions in heavily-used fund/shareholder wordings (mitigated by Off/Shadow/Primary regression runs) |
| P2 | Stock analysis + screening pack: adapter over the existing interpretation (25 capabilities), multi-intent across domains («P/E اهرم و بهترین کال آذرش»), one prompt budget | 2–3 slices | Prompt size growth → pre-selection must stay strict; latency |
| P3 | New domain tools: portfolio analysis (user holdings, exposure, concentration) and risk management beyond protective put (collar, fund hedging — already in the options plan backlog) | product features, each its own Gate A | Needs a user-holdings model (data entry or import) — biggest product decision |
| P4 | Retire F189 rewrite where all packs are Primary; gates reduced to fast path; cross-domain eval dashboard | 1 slice | — |

LLM cost and latency of the target:
- Today a non-gate question already pays one interpretation call (`gpt-6-luna`, ≤ 1,200 output tokens) and sometimes a
  second (F189 rewrite). The target replaces both with **one** structured call, and simple questions take the fast path
  with **no** call. Expected net token use per answered question: about the same as today or lower; more questions will
  reach the LLM (the gate-routed ones with complexity), which is where the new cost is. Measured in Shadow, not guessed.
- Latency: one call, p95 target ≤ 2.5 s with hard timeout; pre-selection keeps the prompt to 1–3 domain schemas
  (≈ 1.5–3k input tokens, static prefix cacheable). A two-call design (router model then domain model) is rejected: it
  doubles latency for little accuracy gain when deterministic pre-selection is available.
- Reliability: everything depends on the model route. F195 (ArvanCloud route + fallback) is a prerequisite for leaving
  Shadow in any domain.

### 19.4 Recommendation

**Yes — options should be the first slice of the Semantic Intent Layer**, built generic from day one:
1. It has the largest gap between what users ask and what the gates accept (W1–W5), and the richest deterministic tools
   to plan over, so it proves the layer on the hardest domain.
2. All 7 option capabilities are gate-routed; moving them shows the full path (schema → validation → plan → tools →
   fallback) that the other 11 gate-routed capabilities will reuse.
3. The extra cost of making S1 generic (pack registry, shared envelope, shared validator/telemetry) is small (≈ a quarter
   of S1) and avoids a second, options-only infrastructure that would later be migrated (owner's principle 1).

Scope rule (owner item 9): this feature builds the shared infrastructure so that it can take more packs, but implements
**only the options pack**; no other pack, adapter or speculative hook is built until its own Gate A.

What it does **not** need now: a rewrite of the interpretation pipeline, of the capability registry, or of the domain
use cases. Those stay; the layer sits in front of them.

New open question:

| # | Question | Proposal | Alternatives |
|---|---|---|---|
| OQ-460 | Build S1 as the generic Semantic Intent Layer with options as its first pack, or as an options-only layer? | Generic layer + options pack (§19.4); later domains follow phases P1–P4, each with its own Gate A. | Options-only now, generalize later (cheaper now, migration later); or design the full multi-domain layer before any options work (slower, larger Gate A) |

---

## 20. Gate A approval (2026-12-08) and conditions for Gate B

Approved: the generic Semantic Intent Layer with options as the first pack, the light LLM, the separation of
understanding from financial computation, the selection engine, scenario analysis, position sizing, the credit model and
the phased delivery. All other open questions as proposed in rev 2; values and thresholds configurable where possible.
Work happens on `feature/196-option-decision-support`; no merge into `develop` and no tag before a full staging test.

The owner's conditions and how Gate B covers them:

| # | Condition | Gate B design decision |
|---|---|---|
| C1 | Each intent carries its own parameters (underlying, contract, expiry, scenario…); no single shared symbol or scenario | Schema v1: `intents[i].params` holds the intent's own fields; a top-level `shared` block holds values the user stated once, and an intent uses it only through an explicit `inherits_shared` list. The plan executes each step with its own params (different underlyings/expiries/scenarios per step are allowed by the contract; v1 execution needs no new capability for that). |
| C2 | Separate relative risk (vs contracts of the same expiry) from absolute investment risk; near expiry must not put everything in «تهاجمی» | `RiskAssessment` has two outputs. **Relative risk** = position of the contract within its own expiry (percentile of \|Δ\| descending and of `z_BE` ascending, combined) → the three groups are formed per expiry from relative risk, so a near-expiry chain still splits into three groups. **Absolute risk** = the §8.4 level (time to expiry, \|Δ\| < 0.10, liquidity, capital at risk = max loss as % of the allocation/capital) shown as a separate label on each contract and on the expiry («ریسک مطلق این سررسید: بسیار زیاد — ۳ جلسه تا سررسید»). |
| C3 | Break-even, effective cost, exercise cash and scenario P&L for call and put tested independently with the right fee/tax bases | Each formula is its own Domain function with hand-computed goldens per side: trade fee on premium value (buy), exercise fee on strike value, transfer tax on the sale value of shares (put holder sells; call holder buys, tax not on him), per the validated `SettlementTerms` (OQ-457). Tests do not reuse the code under test to compute expectations. |
| C4 | Recalculation on an old snapshot is a simulation on historical data, not an executable analysis; snapshot ownership and endpoint security | Every recalculated result carries `asOf` and `executable`: `executable = false` when the snapshot is older than the latest book sync or 15 minutes (config), then the card shows «شبیه‌سازی بر اساس دادهٔ ساعت X؛ قابل اجرا در بازار فعلی نیست» and sizing is labeled simulated. Endpoint: authenticated user must own the conversation and message (otherwise 404, same shape as not found), the snapshot id is never taken from the client (derived from the message), body bounds validated, rate limit per user, inputs never logged, snapshot rows hold no personal data beyond owner ids. |
| C5 | Separate evaluation metrics | Live eval reports separately: primary intent, each parameter, **amounts**, **currency unit**, **expiry**, **option side**, **financial constraints** (budget/capital/max loss roles), **conversation context** (follow-up pairs), **domain false positives** (non-option questions wrongly taken) and false negatives. |
| C6 | 8-intent cap and model output cap never drop parts silently | Schema has `overflow: {more_intents, truncated_output}`; the validator also detects a length finish reason. On overflow the remaining text is extracted by a second chunk call (or the deterministic extractor when the budget is spent), and any part still unread is named in the answer («این بخش از پرسش خوانده نشد: …»). Tests: 9+ intents, output-cap hit, chunk boundary inside a sentence. |
| C7 | Measure cost/latency of handover and chunked paths separately | Telemetry per turn: `entry`, `llm_calls` count, per-call tokens/latency/cost, `chunks`; admin summary splits by entry path and chunked vs single. |
| C8 | Capital, allocated budget and max loss respected together in every sizing path | One `SpendingLimits` value object = {capital K₀?, allocation B?, max loss L?}; every sizing path checks all present limits at once: `trade_profit`: premium cost ≤ min(B, K₀, L); `acquire_underlying`: premium cost + exercise cash ≤ min(B, K₀) **and** premium cost ≤ L (an unexercised option loses the premium); the binding limit is named. Property tests over random limit combinations. |
| C9 | Thresholds configurable | Δ/σ/session/liquidity thresholds, hypothetical allocation percentages, execution limit, snapshot retention and freshness, timeouts, token caps, rate limits are options with startup validation. |

