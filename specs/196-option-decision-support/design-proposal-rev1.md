# Feature 196 — Option Investment Decision Support + LLM Option Intent Understanding

| | |
|---|---|
| **Status** | **Gate A approved by Kamran on 2026-12-08 (card «تأیید Gate A با پیشنهادها»; OQ-448–OQ-460 as proposed).** Gate B not approved. |
| Feature folder | `specs/196-option-decision-support/` (provisional number; 194 and 195 are taken) |
| Layers / Area | backend, frontend, telegram-gateway (text only) · AI, cross-cutting (Options) |
| Priority / Complexity | P1 · XL (delivered in slices, section 13) |
| Depends on | 167, 168, 169, 170, 171, 172, 178, 188, 189; 195 (provider routes) for reliable LLM availability |
| Base | `develop` at `7ef6326` (v1.86.0), read 2026-12-08 |
| Open questions | OQ-448 … OQ-460 (provisional; renumber at merge if another thread takes them) |

The owner's request has two parts: (A) turn the option answers into a decision-support assistant for questions such as
«با سرمایه یک میلیارد تومان، برای خرید اختیار معامله در سهم اهرم با سررسید برج ۹، کدام قرارداد رو پیشنهاد میدی؟», and
(B) a lightweight LLM option-intent layer so that complex, multi-goal option questions are understood instead of being
reduced to "symbol + option word → chain table". This proposal covers both as one feature, because (B) is what makes
(A) reachable and (A) is the first big consumer of (B).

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
message ──► (1) OptionDomainDetector (deterministic, cheap)
              │ not option domain ──► today's pipeline (unchanged)
              ▼
           (2) Simple-question fast path: existing gates (168/170/171/172/188) match
               AND no ComplexitySignal ──► today's route (unchanged)
              │ otherwise
              ▼
           (3) OptionIntentExtractor (light LLM, structured JSON, 2.5 s timeout)
              │ fails / times out / invalid / low confidence
              │      └──► (3f) deterministic extractor (reused token parsers) ──► same plan path, flagged
              ▼
           (4) OptionIntentValidator (schema + domain + evidence spans + DB resolution)
              ▼
           (5) OptionPlanBuilder ──► OptionPlan { ordered steps, ≤ 3 }  (pure, Application layer)
              ▼
           (6) OptionPlanExecutor: calls existing use cases + new ContractSelection use case
              ▼
           (7) Deterministic composer (payload + Persian text); optional LLM narrative (phase 3, OQ-198 rules)
```

Placement and reuse (no parallel infrastructure):
- (1)(2)(3) live **inside the existing dialogue gate** in front of the option gates, behind the switch
  `OptionAnswers:IntentUnderstanding:Mode` = `Off | Shadow | Canary | Primary` (same rollout vocabulary as
  `SemanticRoutingMode`; canary cohorts reuse `rolloutCoordinator`).
- (3) uses the existing `IAiModelClient` structured-output path (same one the interpretation and rewrite use), so
  Feature 195's `AI_MODEL_ROUTE_PROVIDER` (ArvanCloud) and its fallback apply automatically. Model key configurable,
  default the interpretation model (`gpt-6-luna`, reasoning low). No new HTTP client.
- (5)(6) produce ordinary `OptionAnalyticsRequest`s for existing capabilities, plus one new capability
  `option_selection` (kind `Selection`). The workflow, billing hooks, task state, payload/card pipeline and Telegram
  renderer are the existing ones.
- Feature 189 rewrite stays for non-option questions. For option-domain messages the rewrite is **not** used when (3)
  produced a valid plan (it is the cause of W2).

Layering (Clean Architecture / DDD):
- Domain `Financial/Options/Selection/`: `ContractCandidate`, `SelectionCriteria` (value objects), `BudgetFill`,
  `ContractSelector` (pure ranking), `ExerciseCash`. No I/O.
- Application: `OptionIntent` contracts + validator + plan builder (pure), `ContractSelectionUseCase` (reads chain
  via `IOptionChainReader` / market snapshot ports, calls Domain), `IOptionIntentExtractor` port.
- Infrastructure: `LlmOptionIntentExtractor` (adapter over `IAiModelClient`), prompt file, telemetry sink.
- The LLM never computes money, never chooses a contract and never writes numbers into the answer.

### 3.1 OptionDomainDetector (step 1)

Deterministic: true when the message has an option word («اختیار»، «آپشن»، «کال»، «پوت»، «کاورد»), a contract-like
token (`IsContractLike`), an option-only term («سررسید» + «اعمال»/«قرارداد»، «پوشش ریسک»، «هج»، «سربه‌سر»، «دلتا»…),
or the active task is an option capability and the message is a follow-up (≤ 12 tokens or starts with «حالا/همین/برای
سررسید بعدی/اگر»).

### 3.2 ComplexitySignal (step 2)

Any of: a money amount («میلیارد»، «میلیون»، «تومان»، «ریال»), a percentage, goal / decision words («کدام»، «پیشنهاد»،
«مناسب»، «بهترین»، «بخرم»، «بفروشم»، «اعمال کنم»), risk words («ریسک‌پذیری»، «حداکثر زیان»، «تحمل»), expected-move words
(«رشد»، «افت»، «اگر … برسد»), two or more option capabilities' words, length > 100, or a follow-up that changes a
parameter. With a signal the LLM path runs even when a gate matches. **Without a signal and with a gate match** the
gate answers as today (principle 2: «اختیارهای خرید اهرم را نشان بده» stays deterministic and costs no LLM call).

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
  "intents": [                                   // 1..3, ordered by what the user asked first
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
- Size: prompt ≈ 1.3–1.8k tokens (mostly cacheable static prefix), output ≈ 150–300 tokens, max 600, reasoning low.

---

## 6. Validation, ambiguity and fallback

Validator (deterministic, Application):
1. Schema valid, enums known, ≤ 3 intents, exactly one primary.
2. Evidence spans present in the message/previous frame.
3. Parse spans: amounts (unit required; «تومان» default only when the parser already defaults, as in OQ-437,
   flagged as assumption), percentages, share counts, expiry (Jalali month name or number, «برج ۹», date, «بعدی»).
4. **DB resolution**: underlying via the existing symbol resolver (typos → existing "did you mean"); contract symbol
   must be a listed, unexpired contract; expiry month must match listed expiries of that underlying (several in the
   month → all of them, labeled; none → say so and offer the listed expiries); side must exist for that underlying.
5. Consistency checks: `max_loss ≤ total_capital`, budget > 0, shares > 0, expected move within ±90%, «اختیار فروش»
   with `goal=protect_holding` → hedge, write-side calls with a holding → covered call.
6. Confidence: accept when schema-valid, primary intent known, and every value used by the plan passed 2–4. The
   model's `confidence` < 0.5 only lowers to "conditional answer + one question", never to the table.

Ambiguity policy (owner: answer first, ask second):
- Missing underlying → the only blocking case: ask for the symbol, keep every other parameter in the task state
  (BUG-131 pattern). Free.
- Missing expiry → evaluate every listed expiry ≤ 90 days (OQ-452), grouped per expiry, never ranked across expiries
  (same rule as 188).
- Missing budget → per-contract figures (cost of 1 contract, max contracts the 5-level book allows) and the budget
  slider; the text says «با بودجهٔ مشخص، تعداد و هزینه را دقیق حساب می‌کنم».
- Amount with role `total_capital`/`unknown` → OQ-449.
- Missing direction with `call` buy → direction `up` implied and stated as assumption; with no side and no direction →
  both sides' summaries? No: ask one question in the answer and show the call side as the conditional answer (calls are
  what «خرید اختیار» means in common usage), flagged.
- Missing expected move → reference grid (OQ-451).

Fallback (principle 9 — never silently degrade to the general table):

| Failure | Behavior |
|---|---|
| LLM timeout (2.5 s), provider error, 403, invalid JSON, schema violation | Deterministic extractor (3f): reuses the hedge/168/171 token parsers to read symbol, side, money, %, expiry; builds the same plan with intents inferred from ComplexitySignal words («کدام/مناسب/پیشنهاد» → selection; «اگر … رشد» → scenario). Answer carries «برخی جزئیات پرسش را با اطمینان کامل نخواندم» and the understood parameters as editable chips. |
| Extractor also cannot find the underlying | Ask for the symbol (free), parameters kept |
| Plan step fails (no data / stale book) | That section says why; other sections still answer; never replaced by the chain table |
| Unsupported intent (`strategy_compare`) | One honest sentence + the nearest supported answer (e.g. the selection for the call side) |
| Switch `Off` | Exactly today's behavior |

Circuit breaker: after N consecutive LLM failures in M minutes the layer goes deterministic-only for a cool-down
(Release It!), reported in telemetry. No retries inside the turn (one attempt; F195 provider fallback is the only
second call and only for transport errors).

---

## 7. Plan building and tool composition

`OptionPlanBuilder` maps the validated intent set to ordered steps (pure function, table-driven, unit tested):

| Intents | Steps |
|---|---|
| selection (+ sizing) | `option_selection` |
| selection + scenario («اگر ۱۵٪ رشد کند کدام بیشترین بازده») | `option_selection` with the user's scenario as the ranking scenario |
| scenario + named contract | 171 |
| valuation_compare with underlying | 172 screen limited to the underlying, sort by `Difference` |
| hedge (any extra intents ignored but listed in "also asked") | 188 B with `OptionHedgeSpec` from the frame |
| covered_call + shares | 168 covered-call view (slice 1–2); `option_selection stance=covered` (slice 3) |
| chain_view + complexity | `option_selection` first, chain table as supporting section (collapsed) |
| exercise_or_sell | slice 3 tool; until then a clear "not yet" + contract analysis |

Multi-intent: at most 3 steps per turn, executed sequentially in one response with one payload that holds sections;
billing = the most expensive step (OQ-455), not the sum. Steps beyond 3 → «این بخش را جداگانه بپرسید» chip.

Conversation context: the task state keeps a compact `OptionDecisionFrame` (underlying, side, expiry(s), budget and
its role, max loss, expected move, risk, goal, last capability, answer id). Follow-ups:
- «همین تحلیل را برای سررسید بعدی انجام بده» → `expiry.relative = next` → next listed expiry after the frame's.
- «حالا با فرض رشد ۱۰ درصدی مقایسه کن» → `expected_move` replaced, everything else inherited.
- Existing short follow-ups («دلتاش»، «در سررسید؟»، hedge follow-ups) keep their regex path first.
Merge is deterministic: explicit new values replace, `inherited` keeps, nothing else changes.

---

## 8. Contract selection and sizing engine (`option_selection`)

Pure Domain code over a snapshot (chain + 5-level books + underlying quote + HV/IV + fees + risk-free rate), reusing
168/169/170/171 calculators. Deterministic, decimal money, ties broken by contract symbol (ordinal).

### 8.1 Inputs
Side (call or put buy in v1), expiries, budget `B` (optional), max loss `L` (optional), expected move or target price
(optional), risk appetite (optional), goal (`trade_profit` | `acquire_underlying`), optional position limit (OQ-411
config, aggregate per contract).

### 8.2 Eligibility (hard filters; excluded contracts are counted and explained, never silently dropped)
- Unexpired, listed, at least one ask level, **book current** (`IsOrderBookCurrent`); stale books are shown as
  "not tradable now", never selectable (same rule as 188).
- Days to expiry ≥ 1 trading session.
- Spendable cap `C = min(B, L)` when given (for a bought option the maximum loss is the total paid incl. fees, so a max
  loss caps spending; stated in the answer).

### 8.3 Per-contract measures (all existing formulas unless marked new)
- Price basis: best ask; **fill price** for the sized quantity by walking the 5 ask levels (`Fill`).
- Breakeven at expiry incl. trade and exercise fees (168); distance to breakeven in % of today's price.
- Intrinsic and time value; moneyness band (ITM / ATM ±3% / OTM, 168 bands).
- Theoretical BSM value (HV, adjusted closes, OQ-199), IV, difference to theoretical (172), IV/HV.
- Greeks (170) when IV converges; otherwise flagged.
- Simple leverage = S / premium; effective leverage (omega) = Δ·S / premium (172 sort key).
- Liquidity: relative spread, depth of the 5 ask levels (contracts), OI, today's trade value, last trade date. **Daily
  volume is never used as fillable quantity** (owner requirement); only the book is.
- **Sizing (new, `BudgetFill`)**: largest `n` with Σ(level price × size × n_level)·(1+trade fee) ≤ C, limited by
  book depth and position limit; outputs n, VWAP entry, total cost, remaining capital, and the reason n stopped
  (budget | book depth | position limit). If the book cannot fill even what the budget allows, the answer says
  «با عمق فعلی سفارش‌ها فقط n قرارداد قابل خرید است» explicitly.
- **Exercise cash (new, `ExerciseCash`)**: for calls, n × size × K + exercise fee (+ transfer tax on the other side as
  168 states); shown as «وجه لازم برای اعمال فیزیکی» with remaining capital vs this need. Settlement rules beyond
  this are listed as assumptions (OQ-457).
- **Scenario P&L at expiry (171 `ExpiryProfitLoss`)** for position n: rial and % of total cost, on the scenario grid.
- Max loss = total cost (bought options).

### 8.4 Ranking — by objective, per profile, never one "best"
Three profiles are always computed; the user's risk appetite only decides which one is shown first.

| Profile (label) | Candidate band | Order inside the band (first wins) |
|---|---|---|
| محافظه‌کارانه‌تر | Δ ≥ 0.60 (in the money) | smallest breakeven distance → higher scenario return → lower relative spread |
| متعادل | 0.35 ≤ Δ < 0.60 (around the money) | highest return in the ranking scenario → smaller breakeven distance → lower spread |
| تهاجمی | 0.10 ≤ Δ < 0.35 (out of the money) | highest return in the ranking scenario with n ≥ 1 → higher effective leverage → lower spread |

- Δ bands are config (OQ-453); without a valid Δ the band falls back to moneyness.
- **Ranking scenario**: the user's expected move/target if given; otherwise the reference move (OQ-451). Results are
  also shown for the whole grid, so the ranking scenario is never the only view.
- Liquidity floor before ranking (config, OQ-454): relative spread ≤ 10% and ask depth ≥ 1 contract; contracts below the
  floor can appear only in the full table with a warning.
- `goal = acquire_underlying`: order by effective purchase price per share (strike + premium + fees, 168 "buy via call")
  vs buying today, exercise cash shown first; profiles keep the same Δ bands.
- Within each profile at most 1 headline contract + 2 alternatives in the table; total table ≤ 9 rows; full chain as a
  collapsed supporting section.
- Names follow OQ-410 style: «کمترین فاصله تا سربه‌سر»، «بیشترین بازده در سناریوی رشد ۱۵٪»، «بیشترین اهرم مؤثر با
  نقدشوندگی کافی». Neutrality wording → OQ-448.

### 8.5 Performance
A chain of one underlying is ≤ ~200 contracts per expiry; all measures are O(contracts × grid) with grid ≤ 9 points:
well under 20 ms. No solver needed. Snapshot read is the existing chain query.

---

## 9. Response model and UX

### 9.1 Payload
New `OptionAnalyticsKind.Selection`, payload `optionSelection` v1 (the existing option payload envelope and refresh
scope `option-answer-refresh-scope` are reused):
`question` (understood parameters, each with source `stated | inherited | assumed`), `headline` (one-sentence answer),
`profiles[3]` (contract, why-lines from measures, n, entry VWAP, total cost, remaining, exercise cash, breakeven,
max loss, return at ranking scenario), `comparisonRows` (≤ 9), `scenarioGrid` (prices × rows, rial and %),
`liquidityNotes`, `budgetAnalysis`, `assumptions`, `missingData`, `excluded` (counts by reason), `chainRef` (for the
supporting table), `asOf` (book time, quote session), `fees`, `snapshotId`.

### 9.2 Text order (web, mobile, Telegram)
1. Direct answer: «برای خرید اختیار خرید اهرم با سررسید آذر و بودجهٔ ۱ میلیارد تومان، این سه قرارداد بر اساس معیارهای
   شما مقایسه شده‌اند: …» (+ one line of what was assumed).
2. Three profiles with the reason for each.
3. Return/risk table (breakeven, Δ, effective leverage, n, cost, max loss, return at scenario).
4. Liquidity and execution limits.
5. Budget analysis (count, VWAP, total cost, remaining, exercise cash).
6. Assumptions and missing data; one optional question chip («چه مقدار از این سرمایه برای اختیار است؟»).
7. Supporting: «جدول کامل اختیارهای خرید اهرم» (collapsed / button; no extra credit).

### 9.3 Interactivity (web and mobile web; Android uses the web views)
- Budget field and scenario slider (underlying price at expiry, also ±% chips) on the card.
- Recalculation is **server-side** (one owner of the formulas): `POST /api/v1/options/selection/recalculate` with
  `{answerId, budget, scenarioPrice}`; it recomputes against the **answer's stored snapshot** (the ≤ 9 rows and their
  books are in the payload's snapshot), so the numbers stay consistent with the text. Free, rate-limited (e.g. 30/min
  per user), inputs in the body only (188 rule: no inputs in URL/logs). «به‌روزرسانی با قیمت‌های فعلی» re-asks the
  question (normal credit). OQ-456.
- Debounce 300 ms; last-response-wins; offline/slow → keep last result with "در حال محاسبه".

### 9.4 Telegram
Text answer in the same order, the table as aligned lines (existing option text composer style), scenario grid
shortened to 3 points, follow-up suggestions as text («حالا با فرض رشد ۱۰ درصدی مقایسه کن»). No interactivity.
A PNG card like 191/PR 72 is a later change (backlog). No gateway code change expected (API-side text only).

---

## 10. Credits (OQ-455)

| Turn | Proposal |
|---|---|
| Option-domain LLM extraction alone (any outcome) | free — cost absorbed (one light call) |
| Clarification (symbol missing) | free |
| `option_selection` answer with at least one sized/compared contract | 3 credits (same as hedge; it is the heaviest option answer) |
| Multi-intent turn | price of the most expensive step |
| Recalculate (slider/budget) | free, rate-limited |
| Existing capabilities reached through the new layer | their current price |
| Optional LLM narrative (phase 3) | +1 credit, or included — owner decides when that phase comes |

---

## 11. Observability (principle 10)

Per turn, structured log + metrics (no message text in metrics; hashed query as today):
`option_intent.mode` (Off/Shadow/Canary/Primary), `path` (fast_path | llm | deterministic_fallback), `latency_ms`,
`input_tokens`, `output_tokens`, `cached_tokens`, `cost` (from `ModelPrices`), `provider`, `schema_valid`,
`hallucinated_fields`, `primary_intent`, `intent_count`, `final_capabilities`, `fallback_reason`, `clarified`,
`circuit_state`. Admin: a filter on the existing AI conversation log (F164) by `option_intent.path` and a small summary
tab (per day: calls, p50/p95 latency, error rate, fallback rate, cost) — compact tabs per the owner's admin UI rule.

Accuracy:
- Offline golden corpus (≥ 150 Persian option questions: the owner's 10 examples, existing gate tests' wordings,
  paraphrases, multi-intent, follow-up pairs) with expected intents and parameters; live eval behind an env flag like
  `SAPIO_LIVE_REWRITE_EVAL`. Target: primary-intent accuracy ≥ 95%, parameter exact-match ≥ 90%, zero hallucinated
  values accepted.
- Shadow mode in production first: the LLM runs and is logged next to the deterministic decision; the owner sees the
  disagreement list before Canary.

---

## 12. Cost and latency

- One extra light call only for option-domain messages **with** a complexity signal (simple ones take the fast path).
- Tokens per call ≈ 1.5k in (largely static prefix, cacheable) + ≤ 300 out. Price comes from the configured
  `ModelPrices` row of the routed model; measured in Shadow week, not estimated here.
- Latency budget: LLM p95 ≤ 2.5 s (hard timeout), selection compute < 50 ms, total option turn p95 ≤ 4 s.
- Risk: OpenAI direct from the prod IP fails ~45% with region 403 (Feature 195 thread). Until F195 routes to ArvanCloud,
  the layer would fall back often; recommendation: ship in `Shadow`, move to `Canary` only after F195 is live and the
  shadow error rate < 2%.

---

## 13. Delivery slices (each with its own Gate B task list; one Gate A for the whole design)

| Slice | Content | Switch |
|---|---|---|
| S1 | Generic Semantic Intent Layer skeleton (pack registry, shared envelope/validator/telemetry, §19) with the options pack: domain detector, complexity signal, LLM extractor + schema + validator + deterministic fallback, plan builder for existing capabilities, telemetry, golden corpus; Shadow mode | `IntentUnderstanding:Mode=Shadow` |
| S2 | `option_selection` engine (calls/puts buy), sizing, exercise cash, scenario grid, payload + web/mobile card with recalc endpoint, Telegram text, credits | `OptionAnswers:SelectionEnabled` |
| S3 | Covered-call selection (`stance=covered`), exercise-or-sell tool, follow-up frame for all option answers | same switches |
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
9. IV does not converge / deep ITM with zero time value → Greeks marked unavailable; band by moneyness.
10. Contract size differs across contracts of the same underlying (adjusted after capital increase) → per-contract size
    everywhere (168/188 G10 lesson).
11. Amount without unit («با ۵۰۰») → ask unit only if no default rule applies; otherwise assume toman (OQ-437) and say so.
12. «حداکثر تحمل ۵۰ میلیون تومان زیان» with 500M capital → spendable cap 50M; text explains why.
13. Expected move as target price («اگر به ۴۰۰ تومان برسد») → converted with the share price unit check (rial/toman).
14. Negative move with a call («اگر ۱۰٪ افت کند کدام…») → answered (losses) and the put side offered as a chip.
15. Contract symbol of another underlying than the named symbol → validator conflict → ask which.
16. Follow-up after a non-option answer («همین را برای سررسید بعدی») → no option frame → normal pipeline.
17. LLM returns a symbol not in the message (hallucination) → dropped, counted; underlying asked.
18. Very long or multi-paragraph messages → truncated to 600 chars for the prompt; intents beyond 3 deferred.
19. English / Finglish wording («best call for ahrom») → same schema; symbol resolver handles transliteration as today.
20. Market data older than the latest session (holiday) → `asOf` shown; no "today" wording.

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
  paragraph answers the question; the chain table appears only as supporting information.
- AC-02 All 10 owner examples route as: 1 → 168 table (fast path, no LLM call); 2 → selection (budget, Azar);
  3 → selection ranked at +15% scenario; 4 → 172 screen limited to خودرو sorted by difference to theoretical;
  5 → selection with spend cap 50M and capital 500M stated as capital; 6 → 188 hedge for 200,000 وبملت;
  7 → covered call for 10,000 اهرم (168 view in S2, selection in S3); 8 → exercise-or-sell (S3; before S3 an honest
  "not yet" + contract analysis); 9 → previous analysis on the next listed expiry; 10 → previous analysis re-ranked at
  +10%.
- AC-03 The answer never treats total capital as option budget unless stated (OQ-449 behavior), and says what it assumed.
- AC-04 Contract count, VWAP, total cost, remaining capital and exercise cash match golden fixtures computed by hand
  from a production chain snapshot (incl. fees and 5-level walk); daily volume never limits or extends n.
- AC-05 When the book cannot fill the budget, the limit and its reason are stated.
- AC-06 Scenario grid P&L (rial and %) matches the 171 calculator for every row; slider/budget recalculation returns
  the same numbers as a fresh computation on the same snapshot.
- AC-07 No banned word (OQ-193 list) in any selection text; profile labels name their objective.
- AC-08 LLM failure (timeout, 403, invalid JSON, hallucinated field) never produces the bare chain table for a
  message with a complexity signal; fallback answers or asks for the symbol with the parameters kept.
- AC-09 Golden corpus: primary intent ≥ 95%, parameters ≥ 90%, 0 hallucinated values accepted.
- AC-10 Telemetry fields of section 11 present for every option-domain turn; admin summary shows them.
- AC-11 All existing option routing tests pass with the layer Off/Shadow/Primary; no new failures outside
  `specs/test-baseline.md`.
- AC-12 Web (desktop, 360 px mobile) and Telegram renderings checked with fixtures; credits charged per section 10.

---

## 17. Open questions (owner decides)

| # | Question | Proposal | Alternatives |
|---|---|---|---|
| OQ-448 | Neutrality: the user asks «کدام را پیشنهاد می‌دهی». | Keep OQ-193; answer «این سه قرارداد با معیارهای شما جور درمی‌آیند» with objective-named profiles; one fixed line «ساپیو توصیهٔ خرید نمی‌دهد؛ مقایسه بر اساس معیارهای شماست». | Allow «مناسب‌تر برای هدف شما» wording; or numbers only with no profiles |
| OQ-449 | An amount stated as «سرمایه» (not an option budget). | Answer conditionally on the full amount labeled «اگر کل این مبلغ را صرف خرید اختیار کنید», show the budget field prominently, and ask one question chip about the option share. Max loss = whole amount is highlighted. | Compute at 10%/25%/50% allocations (reads as advice); or ask first, answer after (owner said avoid) |
| OQ-450 | Missing side when the user says only «خرید اختیار». | Calls (common usage), stated as assumption, put chip offered. | Ask first; show both sides |
| OQ-451 | Ranking scenario when no expected move is stated. | ±1 standard deviation of the 90-day HV to expiry, labeled as a statistical reference, not a forecast; plus a fixed grid −20…+30%. | Fixed grid only, rank at +10%; rank by breakeven distance only |
| OQ-452 | Expiries considered when none is named. | All listed expiries ≤ 90 days, grouped, never ranked across expiries. | Nearest only; all expiries |
| OQ-453 | Profile Δ bands. | ≥ 0.60 / 0.35–0.60 / 0.10–0.35, config. | Moneyness bands only |
| OQ-454 | Liquidity floor. | Relative spread ≤ 10%, ≥ 1 contract at the ask, current book. | Also minimum OI or trade value |
| OQ-455 | Credits. | Section 10 (selection 3, LLM extraction free, recalc free, multi-intent = max). | 2 credits; extraction charged 0.5 |
| OQ-456 | Recalculation source. | Server endpoint on the answer's stored snapshot, free, rate-limited. | Client-side formula module (duplicates formulas); recompute on live data (numbers drift from text) |
| OQ-457 | Physical settlement rules in the answer. | Show exercise cash and fees from 168 rates; list exchange rules we do not model (auto-exercise, cash-settlement fallback, penalties) as assumptions until a source is confirmed. | Model them now (needs a confirmed rule source) |
| OQ-458 | Model for the light extractor. | Same route as interpretation (`gpt-6-luna`, low reasoning) via F195 routes; configurable model key. | A cheaper/smaller model when available on the route |
| OQ-459 | Scope of the first release. | S1 (Shadow) + S2 together, S3 after; strategy comparison to backlog. | Everything in one release |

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
             5. domain pack validator + plan builder  ─► Plan(steps ≤ 3)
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

What it does **not** need now: a rewrite of the interpretation pipeline, of the capability registry, or of the domain
use cases. Those stay; the layer sits in front of them.

New open question:

| # | Question | Proposal | Alternatives |
|---|---|---|---|
| OQ-460 | Build S1 as the generic Semantic Intent Layer with options as its first pack, or as an options-only layer? | Generic layer + options pack (§19.4); later domains follow phases P1–P4, each with its own Gate A. | Options-only now, generalize later (cheaper now, migration later); or design the full multi-domain layer before any options work (slower, larger Gate A) |
