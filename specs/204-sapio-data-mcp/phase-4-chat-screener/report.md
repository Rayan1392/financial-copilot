# Feature 204 Phase 4 — Report

## Task 0: routing probe (2026-12-15, offline, no model calls)

Ten screen phrasings through `DeterministicCapabilityInterpreter` (registry aliases + keyword rules) and F199
`TechnicalScreenIntentRules.TryMatch`. The semantic (LLM) router decides the rest in prod; the live check of five
phrasings on prod chat waits for the owner's OK.

| Phrasing | Deterministic candidate | F199 technical screen |
|---|---|---|
| سهم‌هایی که حجم امروزشان بیش از دو برابر میانگین ۲۰ روزه است | — | no |
| نمادهایی که سقف ۲۰ روزه را شکسته‌اند | — | no |
| سهام با ارزش معاملات بالای ۵۰۰ میلیارد ریال | stock_screening 0.9 | no |
| کدام سهم‌ها سه روز پیاپی مثبت بوده‌اند؟ | — | no |
| لیست سهم‌هایی که امروز بیش از ۴ درصد رشد کرده‌اند | — | no |
| فیلتر حجم مشکوک | stock_screening 0.9 | no |
| سهم‌هایی که RSI از زیر ۳۰ برگشته | — | yes |
| سهام با پی به ای زیر ۸ که سقف ۲۰ روزه را شکسته‌اند | stock_screening 0.9 | no |
| صندوق‌هایی که ارزش معاملاتشان سه برابر میانگین ۵ روز قبل است | — | no |
| سهم‌های بالای میانگین ۲۰۰ روزه | — | yes |

Reading: only the words «سهام», «فیلتر», «شرط» send a question to `stock_screening` without the model; «سهم‌هایی»,
«نمادهایی», «کدام سهم‌ها», «لیست سهم‌هایی», «صندوق‌هایی» do not. Slice B task 7 adds these list words as
`stock_screening` aliases, ordered after the F199 fixed rules (which keep RSI and moving-average phrasings).

## Slice A (PR 1)

- `ChatScreener:ExpressionsEnabled` (compose `CHAT_SCREENER_EXPRESSIONS_ENABLED`, default false), `RepairAttempts` 1,
  `LiveEvalLimit` 40.
- Prompt guide generated from `describe_filter_language` (`MarketExpressionPromptGuide`); a test fails when a field,
  function or universe has no guide line.
- `LlmScannerQueryParser`: optional `marketExpression` (object or bare string) when the switch is on; validated by
  `ScannerExpressionConditions.Validate`; one repair call with the error; then a Persian clarification item.
- As-of words: «امروز»/today → latest day; «دیروز»/yesterday → the day before the request (the resolver takes the trading
  day on or before it); a written Jalali or Gregorian date as written. Universe codes shares/etfs/all_traded; raw basis
  only when asked.
- Plan cache key carries `PlanCacheTag` (`base` or `expr-v{FilterLanguage.Version}`).

## Slice B (PR 2: tasks 7–9)

- Routing: `MarketScreenPhrasing` (list word + market-data term, without option/fund-trade/holder/sales words) adds
  `stock_screening` 0.96 in `DeterministicCapabilityInterpreter`, only with the switch on. F199 fixed technical rules run
  earlier and keep their phrasings. The six offline-probe phrasings that missed now reach the screener. The semantic
  (model) router is unchanged; the live check waits for the switch to be on.
- Answer: the screener's count sentence gets `MarketScreenTextComposer.Interpretation` lines (expression, day, price
  basis, universe, fundamental conditions, not-judged counts by reason); it never lists symbols. A still-invalid
  expression is asked in Persian with its reason and choices. API: `scannerPlan.expressions`, row
  `expressionExplanations`; web shows the values under each symbol.
- Credits (OQ-513): `MarketScreenAnswered` 2, `MarketScreenCombinedAnswered` 3, empty list and clarification free;
  the hold is raised before the parse for a question routed by its market wording.

## Task 10: ready filters (PR 212)

Five `MX_*` filters in the 094 catalog (execution kind `MarketExpression`), listed only with the switch on. The
volume chip is titled «حجم بیش از دو برابر میانگین ۲۰ روز», because «حجم مشکوک» and «حجم غیرعادی» already belong
to the insight filter VOLUME_ANOMALY.

## Slice C (PR 3: tasks 11–12)

### Eval set

44 Persian questions in `tests/fixtures/chat-screener-eval/questions.json`:
- 38 expect an expression: bar fields, windows, lags, count, abs, ta.*, rials and tomans, and funds;
- 4 are combined with a fundamental metric (P/E, P/S, monthly sales growth);
- 3 expect no expression: «صف خرید» (not in the language), an ambiguous «قیمت», and P/E only.

### Offline replay (model answers = gold)

Every gold expression validates. With the model scripted to return the gold, 40 of 41 expected expressions come back
unchanged (97.6 %).

Wrong reading that does not depend on the model:
- **q37** «سهم‌هایی با رشد فروش ماهانه بالای ۵۰ درصد که امروز مثبت بسته‌اند». The Feature 116 sales-growth fast
  path builds the plan without the model, so the market condition is dropped and the answer lists every share with
  sales growth above 50 %.
- Fixed by change `sales-growth-with-expression` (owner chose the full combination, 2026-12-16): with the switch on
  and a market word in the question, the fast path makes one model call for the market part and the sales-growth list
  is filtered by it. q37 is no longer a known miss.

### Live eval (after release)

Run from an admin browser session on `https://api.sapioai.ir`:

```js
const token = sessionStorage.getItem("financial_copilot_access_token");
const set = await (await fetch("https://raw.githubusercontent.com/Rayan1392/financial-copilot/develop/tests/fixtures/chat-screener-eval/questions.json")).json();
const questions = set.questions.slice(0, 40).map(q => ({ id: q.id, question: q.question, gold: q.gold }));
await fetch("https://api.sapioai.ir/api/v1/admin/chat-screener/eval", { method: "POST",
  headers: { "Content-Type": "application/json", Authorization: `Bearer ${token}` }, body: JSON.stringify({ questions }) });
// then, until running is false:
await (await fetch("https://api.sapioai.ir/api/v1/admin/chat-screener/eval", { headers: { Authorization: `Bearer ${token}` } })).json();
```

If raw.githubusercontent.com is private or blocked from that browser, paste the JSON instead. Results go here, and
the model outputs go into `recorded`.
