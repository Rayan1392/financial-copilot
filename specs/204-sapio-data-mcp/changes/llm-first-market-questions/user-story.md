# User Story: Free-form market and Codal questions go to the model planner first

## Feature Folder

`204-sapio-data-mcp/changes/llm-first-market-questions`

## Layers / Area

Layers: backend
Area: AI · Scanner · FinancialData · Billing

## Priority

P0

## Complexity

L

## Depends On

204 phase 4 (chat screener, released v1.119.0)

## References

- `design-proposal.md` (this folder, Gate A approved 2026-12-18)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/ConversationTaskStateContracts.cs` (dialogue gate: fixed rules → `HybridCapabilityInterpreter` → frame/disposition)
- `src/backend/FinancialCopilot.Application/AI/Orchestration/MarketScreenPhrasing.cs`, `DeterministicCapabilityInterpreter.cs` (word lists that decide today)
- `src/backend/FinancialCopilot.Application/Scanner/LlmScannerQueryParser.cs` (F116 regex fast path, model parser, alias resolution of user terms)
- `src/backend/FinancialCopilot.Application/Scanner/LlmSymbolLookupParser.cs`, `MetricClarificationText.cs`
- `src/backend/FinancialCopilot.Application/AI/Orchestration/AiDialogueOutcomePolicy.cs` (generic clarification text)
- `src/backend/FinancialCopilot.Domain/Financial/MarketFilters/FilterExpressionParser.cs` (`Parse`, `ParseValue`)
- `src/backend/FinancialCopilot.Application/DataTools/MarketExpressionRunner.cs`, `MarketExpressionPromptGuide.cs`
- `tests/fixtures/chat-screener-eval/questions.json`, admin `api/v1/admin/chat-screener/eval`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user, I want to ask about market or Codal data in my own words, so that I get the answer without having to
guess the exact wording Sapio was built for.

## Scope

- List questions (screens) and value questions (figures of 1–3 named symbols) over end-of-day market data, `ta.*`
  values and the executable Codal metrics (monthly sales and its growth, P/E, P/S and any other metric the scanner can
  execute on prod).
- Web, Telegram and Bale.

## Out Of Scope

Patterns/divergences, order-book queues, intraday data, free-text analysis, options, fund portfolios/holders,
shareholders, statements (they keep their cards; the planner may suggest them).

## Functional Requirements

1. FR-1 Planner contract v2. One structured model call returns:
   - `kind`: `list`, `value` or `not_data`
   - `symbols` (as written)
   - `universe`, `asOf`, `priceBasis`
   - `marketExpression` (list) or `valueExpressions` (value; each with a Persian label)
   - `metrics`: conditions or values given by **metric code** from an executable-metric list sent in the prompt (code,
     Persian name, unit, periods), not by the user's words
   - `clarification`: the exact missing item, or null
   Number words («دو برابر», «نصف», «یک‌سوم») are read by the model. The alias resolver only checks codes.
2. FR-2 Routing (switch `ChatScreener:PlannerFirst`, env `CHAT_SCREENER_PLANNER_FIRST`, default off). After the fixed
   rules and the general interpretation, the planner runs when:
   - the turn is not answering a pending question; and
   - the chosen capability is `stock_screening` or `symbol_metric_lookup`, **or** there is no capability, **or** the
     outcome would be the generic clarification or the generic unsupported reply.
   `not_data` keeps the original outcome. Dedicated cards whose own rule fully matched are untouched.
3. FR-3 Fast paths hand off. The F116 sales-growth rule, `MarketScreenPhrasing` and the F199 technical-screen rules
   still answer what they fully read. A half match (e.g. «دو برابری» with no digit, or «فروش» in the excluded words)
   goes to the planner, not to a clarification or another capability.
4. FR-4 Value mode. Each value expression is parsed with `FilterExpressionParser.ParseValue` and evaluated on the
   symbol's series (same reader, basis and adjustment rules as screens). Codal values are read through the scanner's
   metric reader. «n روز اخیر» includes the latest trading day (prompt rule:
   `(x + sum(x, n-1)) / n`; OQ-631). The answer is a small table per symbol plus one Persian sentence, the window
   dates and the source line. Money is shown as billion toman and rials.
5. FR-5 Clarification. The planner's own `clarification` is shown as is, in Persian, free. The generic «اطلاعات بیشتری
   بنویسید» is not used for turns the planner saw.
6. FR-6 Billing. List: unchanged (2, with a Codal condition 3, per page of ten). Value: 1 credit per symbol with data,
   at most 3 symbols, free when there is no data (OQ-630).
7. FR-7 Observability. Each planner call logs kind, validity, repair used, latency and the fallback reason to the
   conversation log `executionFacts`, so the admin log shows why a turn went where it went.
8. FR-8 Eval. The eval set grows to ~150 questions: the existing 46, the owner's examples, and up to 100 real prod
   questions from the last 14 days that ended in clarification/unsupported/not-recognized (admin logs; owner account
   and bots excluded). The live eval reports reach and validity. The switch goes on only after the owner sees the
   report (OQ-633).

## Data / Schema

No migration. Eval fixture file grows.

## Acceptance Criteria

- [ ] AC-1 «نمادهایی که رشد فروش دو برابری نسبت به ماه قبل داشتند» → list of symbols whose monthly sales are ≥ 2×
      the previous month.
- [ ] AC-2 «ارزش معاملات اخابر؟» → the latest traded value of اخابر; 1 credit.
- [ ] AC-3 «میانگین حجم معاملات 30 روز اخیر اخابر چقدر بوده؟» → average volume over the newest 30 trading days
      including the latest, with dates.
- [ ] AC-4 Cards keep their routes: «فولاد», «تحلیل تکنیکال فولاد», «سهامداران عمده فولاد», «پرتفوی اهرم», «اختیار خرید اخابر».
- [ ] AC-5 Switch off → today's behaviour for all eval questions.
- [ ] AC-6 Live eval on ~150 questions: reach ≥ 90%, valid plans ≥ 95%, p95 latency reported.
- [ ] AC-7 A planner clarification costs 0 credits and names the missing item.

## Assumptions

- gpt-6-luna stays the planner model; one repair call at most.
- The metric list sent to the planner contains only metrics that execute on prod (checked against stored data).

## Open Questions

OQ-630..633 in `specs/open-questions.md`.
