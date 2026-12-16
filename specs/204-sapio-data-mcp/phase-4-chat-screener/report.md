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

### Live eval on prod (v1.118.0, 2026-12-16 08:20 UTC, Browser 1)

- Ran questions q01–q40 and finished 39 of them. The run stopped before q40 because each question can need 2 calls and the limit is 40.
- 39 model calls in total; no repair was needed.
- **Valid expression for 37 of 38 questions that expect one (97.4 %, AC-3 bar is 90 %).**
- 29 expressions are textually identical to the gold. Every other valid one is equivalent:

| Question | Model's expression |
|---|---|
| q16 | `count(close_pct > 2, 2) == 2` |
| q17 | `high == close` |
| q18 | `(high-low)/yclose*100 > 5` |
| q20 | `close > close[20]*1.2` |
| q24 | `ta.sma200_distance_pct > 0` |
| q28 | `close > max(high,250)`; the window excludes today, so this means a new high |
| q29 | `volume >= max(volume,60)` |
| q31 | `abs(last-close)/close*100 > 5` |

- Combined questions are correct:
  - q35: PE_TTM plus the expression;
  - q36: PE_TTM plus the expression;
  - q37: monthly sales growth YoY plus `close_pct > 0` (change sales-growth-with-expression works);
  - q38: PS_TTM plus the expression.
- Universe: q06 «صندوق‌ها» became `etfs`; every other question became `shares`. Price basis was always adjusted.
- Parse latency: p50 3.3 s, p95 5.5 s (one call each).

Wrong or weak readings:
- **q26** «انحراف معیار درصد تغییر ۲۰ روز». The model asked which «درصد تغییر» (close_pct or last_pct) is meant. That is acceptable, because the language marks the word as ambiguous.
- **q39** «صف خرید». The model proposed no condition, and the parse failed with «Scanner plan must contain at least one condition or require clarification». Chat behaves the same way today with the switch off, so this is not a regression. It should still become a clear «not supported» answer.

Routing:
- 7 of the 39 phrasings do not match the deterministic market-screen rule and are left to the semantic router: q07 (the owner's golden; no list word), q10 «گپ», q21 «ریزش», q26, q33, q37 and q39.
- 6 go to the F199 fixed technical rules first, by design: q13, q22, q23, q24, q36 and q38.

Follow-up (routing PR):
- `MarketScreenPhrasing` gains the list word «صندوق‌های» and the market terms «گپ», «ریزش», «روز منفی», «روز مثبت», «مثبت بسته», «منفی بسته», «درصد تغییر» and «انحراف معیار».
- Every eval phrasing now reaches the screener or the F199 rules, except these:
  - q07 has no list word;
  - q37 is monthly sales and q39 is about order queues;
  - q40 uses «قیمت» alone, which is ambiguous;
  - q41 is a P/E-only list.
- The live outputs are stored as `recorded` in the fixture.
