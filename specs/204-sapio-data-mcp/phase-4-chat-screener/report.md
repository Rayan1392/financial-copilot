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
