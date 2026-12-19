# Design Proposal: Semantic front door: one LLM reading decides what every question means

Status: Gate A: Approved by Kamran on 2026-12-18 (card «تأیید Gate A»: design with the proposed answers to OQ-A…OQ-H, §11); amendments D-1 (§3.2) and D-2 (§3.1) approved by Kamran on 2026-12-18 with phase 0 Gate B

| Field | Value |
|---|---|
| Feature folder | `217-semantic-front-door` |
| Layers / Area | backend · AI, Conversations, Scanner, cross-cutting |
| Priority | P0 |
| Complexity | XL (phased) |
| Depends On | 196 (Semantic Intent Layer infrastructure), 204 (Market Filter Expression), 178/189 (interpretation, rewrite: to be replaced) |
| Supersedes | `204-sapio-data-mcp/changes/symbol-trading-stats`, `204-sapio-data-mcp/changes/llm-first-market-questions` (both rejected by the owner on 2026-12-18) |

## 1. Problem

Sapio answers well only when the user types a wording someone foresaw. On 2026-12-18 the owner asked on prod:

| Question | Reply | Why |
|---|---|---|
| «نمادهایی که رشد فروش دو برابری نسبت به ماه قبل داشتند» | «برای پاسخ دقیق، لطفاً اطلاعات بیشتری … بنویسید» | The sales-growth fast path needs a digit before «برابر» (regex `\d+`); the remaining path ends in the generic clarification. |
| «ارزش معاملات اخابر؟» | «معیار «ارزش معاملات» را نمی‌شناسم» | `symbol_lookup` knows only the metric alias catalog; trading data lives in the F204 engine, reachable only from list questions. |
| «میانگین حجم معاملات 30 روز اخیر اخابر» | same | same |

The 2026-12-10 answer-gaps analysis found the same at scale: 31% of 2,056 real turns not fully answered, 36% of new
users' first questions failed.

### Root cause (code, develop 46954ea)

1. **Routing is decided by code written in advance, before any model reads the question.** The dialogue gate
   (`ConversationTaskStateContracts.PrepareAsync`) runs a chain of about 65 `??` / `await Try…` branches and 15
   `*IntentRules` files (word lists, regexes) before the model. The model reads the question only when no rule took it.
2. **The model does not see most of what Sapio can do.** 28 of 47 capabilities are `GateRoutedOnly`, hidden from
   the interpretation prompt (`registry.GetEnabled()`): they can be reached only by their fixed rule.
3. **Capabilities parse again with their own rules.** After routing, each capability re-reads the text with its own
   regexes or alias catalog (F116 sales growth regex, metric alias resolver, option fillers). A correct route can
   still fail there.
4. **The Semantic Intent Layer (F196) is itself behind if/else.** It has the right shape (one structured reading,
   validator, plan, domain packs), but only the options pack exists. A pack is entered only when its keyword
   *detector* (`IntentDetection`) fires, or by handover after the old interpretation.
5. **Failures end in a generic reply.** Rewrite (F178/F189) tries to fix a miss by squeezing the question into a
   wording a fixed rule knows. That is one more layer of the same approach.

Every fix so far, including the two proposals rejected today, added one more branch to this chain.

## 2. Goal

Every user message is read **once, by the model, first**. The reading is a typed **intent** (what the user wants,
with which parameters). Deterministic code then checks and executes it. No word list or regex decides the route.
Fixed rules survive only as **validators** of a parameter the model produced (does this symbol exist, is this
number in range). They never decide what the user asked.

Non-goals: changing what each answer shows, its price, or its data; free-form analysis text (the paid «تحلیل» stays as is).

## 3. Architecture

```
message (+ conversation state)
  → [Structured bypass]  suggestion button (SuggestedActionId) · bare symbol(s) only · answer to a pending question for one slot
  → [Front door]  one structured LLM call → IntentEnvelope v2
  → [Validate]  per-intent parameter validation; entity resolution; ≤1 repair call
  → [Plan]  steps (Execute / NeedsInput / Unsupported / NotExecutedLimit), as in F196
  → [Execute]  existing capability executors, given typed parameters (no re-parsing of text)
  → answer (unchanged cards) · or one precise question · or an honest "not supported, closest is …"
```

### 3.1 Intent catalog: one owner, its own registry (amended by D-2, OQ-645, 2026-12-18)

The **Intent Catalog** is its own registry in Application. An intent is what the user wants, not the class that
answers it. Each intent has a code `domain.action` (lower snake, unique, never reused, immutable once shipped), a
short description, typed parameters, two or three examples, the capability codes that execute it (**many-to-many**)
and its executability (`Executable`, `Planned`, `NotPlanned`). Example: `market.screen`, `market.value`,
`company.monthly_sales`, `company.statement`, `funds.holders`, `shareholders.major`, `options.select`, `help.guide`.
The prompt's intent list and the schema are generated from the catalog: intents whose capabilities are disabled or
retired are left out unless they are `Planned`/`NotPlanned` (then they are read and reported as not executable),
and nothing is hidden. `GateRoutedOnly` disappears.

Parameter types are closed and validated in code: `symbol` (as written; resolved later), `fund`, `holder`,
`period` (Jalali month/quarter/year, relative words), `metric` (a code from the **executable metric catalog**, not the
user's words), `number` (the model reads «دو برابر», «نیم درصد», «۵ میلیارد تومان»), `expression` (F204 Market
Filter Expression), `enum` values.

### 3.2 FrontDoorEnvelope (amended by D-1, OQ-644, 2026-12-18)

A new, independently versioned `FrontDoorEnvelope` reuses F196's primitives (`IntentField`, `IntentFieldStatus`);
F196's `IntentEnvelope`, its schema builder and the options pack stay unchanged. Fields: `schemaVersion`,
`intents[]` (id, type, typed params with evidence, `dependsOn[]`, references to an earlier intent's result, missing
items per intent), `subjects[]`, `isFollowUp` + `followUpChanges`, `unsupportedParts` (nothing is dropped
silently), `clarification` (null, or **one named missing item** with its own question), `language`. Multi-intent
per turn stays (execution limit 3, F196 OQ-462); the reading keeps up to 6 intents.

### 3.3 Conversation state

The model gets the active task (capability, slots, last answer's compact frame) and the pending question, if any.
It decides whether the message is a follow-up («همین را برای فولاد», «۲۰۰ درصد چی؟»). This replaces the follow-up
rules spread across the gate.

### 3.4 Validation, repair and clarification

- Code validates every parameter: symbol resolution (existing entity resolver, typo handling), metric code
  exists and executes, expression parses (F204 validator), period exists in data.
- On a fixable error: at most one repair call with the error text (F204 pattern).
- A clarification is shown only when the model or the validator names the missing item. The generic «اطلاعات
  بیشتری بنویسید» is removed. A clarification never costs credits.

### 3.5 Structured bypass (no model)

Only inputs that are not language skip the model: a tapped suggestion (`SuggestedActionId`) and the answer to a
pending one-slot question when it resolves exactly (a symbol). Everything else goes through the front door,
**including a message made only of symbols** (OQ-G): deciding that «فولاد» or «خودرو» is "only a symbol" is itself a
fixed rule. Phase 0 measures the latency of bare-symbol messages; if it is too high, the owner decides again with the
numbers.

### 3.6 Model, cost, latency

- Model: the interpretation route (gpt-6-luna), Claude Haiku via the existing fallback route.
- Prompt: intent catalog (~47 intents) plus filter language plus context, about 6–8K tokens. It is a stable
  prefix, so the provider's prompt cache applies. Output ≤ 1,200 tokens.
- Estimate (to be measured in phase 0): about $0.001 per turn, p50 2–3 s, p95 ≤ 6 s. Prod volume is about 150
  turns/day, so about $0.15/day.
- Alternative if one call is too slow or inaccurate: two-step reading (domain, then that domain's intents). The
  measurement decides, not a guess.

### 3.7 Model unavailable

While old routes exist (phases 1–2): fall back to today's pipeline. After phase 3: bare symbol, buttons and
pending answers still work. Any other message gets «درک پرسش الان در دسترس نیست؛ چند لحظهٔ دیگر بپرسید»
(OQ-B).

## 4. What gets deleted (phase 3)

The routing branches of the dialogue gate, the 15 `*IntentRules` files as routers (their validators stay),
`MarketScreenPhrasing`, the F116 regex fast path, `GateRoutedOnly`, the F178/F189 rewrite and the hybrid
interpreter, and the F196 per-pack detectors. Capabilities receive typed parameters instead of re-reading text.
Each deletion happens only after its domain has been Primary on prod and passed the eval.

## 5. Migration (safe, measured, reversible)

| Phase | What | Exit criterion |
|---|---|---|
| 0 | Intent catalog for all capabilities. Front door in **Offline** mode. Corpus: ~500 real prod questions (admin logs, 30 days, owner and bots excluded) with today's route and outcome, plus the 46 screener eval questions and the owner's examples. Gold intents labelled. Offline replay report. | Owner reviews report: accuracy per domain vs today's pipeline. |
| 1 | **Shadow** on 100% of prod turns: the front door reads every turn and logs the intent next to today's route. The user still gets today's answer. Admin tab «درک پرسش» shows disagreements. | 7 days of data; disagreement review. |
| 2 | **Primary per domain**, in order: market data (`market.screen`, new `market.value`) → company data (monthly sales, statements, IME) → funds & shareholders → options (F196 pack moves behind the front door) → help/guide. Switch per domain: `SemanticFrontDoor:Domains:<name>=Off|Shadow|Primary`. | Per domain: reach ≥ 90% and wrong-route ≤ 3% on its corpus slice, and no regression on today's correctly answered questions. |
| 3 | Delete the old routing for each Primary domain (§4). | Build, tests, eval green; owner OK. |

Each phase is its own Gate B plan.

## 6. Measuring success

- **Reach**: share of real questions that get a real answer or one precise clarification (not generic, not wrong route).
- **Wrong route**: answered, but not what was asked (labelled in corpus).
- **Regression**: today-correct questions that the front door answers worse.
- Latency p50/p95, cost per turn, repair rate, model-unavailable rate.
- Baseline: today's pipeline on the same corpus, measured in phase 0 (expected about 64–69% reach from the
  answer-gaps analysis).

## 7. Observability

Every turn logs: entry (bypass / front door / fallback), envelope, validation errors, repair, plan, route, latency
and cost into `executionFacts` and the existing `SemanticIntentTurnLog`. The F196 admin tab is generalized to all
domains, with filters by domain, outcome and disagreement. Tabs, not one long page.

## 8. Billing

Unchanged: the reading is free. Capability prices stay as they are. The new `market.value` intent: 1 credit per
symbol with data, max 3, free when there is no data (OQ-C).

## 9. Risks

| Risk | Mitigation |
|---|---|
| Model misreads a question that a fixed rule answers today | Shadow + regression metric. Domain stays Shadow until no regression. |
| Latency added to every turn (+2–3 s) | Prompt cache; bypass for structured inputs; two-step fallback design if p95 > 6 s. |
| Provider/tunnel outage affects all questions | Fallback route (Haiku); old pipeline until phase 3; clear "temporarily" reply after. |
| Prompt grows with each capability | Catalog generated from registry with a size budget test; two-step design ready. |
| Hidden behaviour in deleted rules | Rules kept as validators; corpus includes every rule's example phrasings. |

## 10. Alternatives considered

1. **Keep adding words and rules** (today): rejected by the owner, no end.
2. **Planner-first only for market/Codal** (rejected proposal of 2026-12-18): still needs rules to decide *when* the planner runs.
3. **Extend the hybrid interpreter**: it picks a capability but not typed parameters, so capabilities re-parse text. It was designed as a fallback after rules.
4. **Embedding/classifier router**: cheaper, but cannot extract parameters or handle multi-intent and follow-ups. It would need rules again.

## 11. Open questions (answered at Gate A, 2026-12-18: all as proposed)

Recorded in `specs/open-questions.md` as OQ-634…OQ-641.

- **OQ-A** (OQ-634) Shadow on 100% of turns in phase 1: **yes** (about $0.15/day).
- **OQ-B** (OQ-635) After phase 3, model unavailable: **"temporarily unavailable" reply**; no minimal old route.
- **OQ-C** (OQ-636) `market.value` credits: **1 per symbol with data, max 3, free without data**.
- **OQ-D** (OQ-637) Corpus labelling: **the agent labels ~500 questions; the owner checks 50 random questions plus
  every disagreement** between the front door's reading, today's route and the gold label (so the gold does not
  drift towards the model's own reading).
- **OQ-E** (OQ-638) Domain order in phase 2: **market data first**.
- **OQ-F** (OQ-639) Corpus collection: the owner's admin session in Claude in Chrome (profile «Browser 1»; the
  desktop app's built-in browser is not signed in), **read-only GETs, at most 60 requests per minute**.
- **OQ-G** (OQ-640) A message made only of symbols: **goes through the front door** (§3.5); phase 0 reports its
  latency.
- **OQ-H** (OQ-641) Live model calls of the offline replay: **the agent prepares the run, the owner starts it** (or
  allows the agent explicitly in the thread). Tests never call a live model.
