# BUG-105 — The monthly sales trend route ignores the understood company

Status: Gate A: Approved by Kamran on 2026-12-04 (options A + B; C not in scope)

## Layers / Area
backend · AI (chat routing, monthly activity trend)

## What happened (owner report 2026-12-04)
1. «چارت روند فروش فولاد» → `NoData` / `supported_but_no_rows`, 0 credits, stored text
   «اطلاعات روند فروش ماهانه برای نماد «چارت» در پایگاه داده یافت نشد». Expected: the monthly sales chart of فولاد.
2. «روند فروش نماد شرکت فرابورس را نشون بده» → `entity_ambiguous`, «نام نماد یا شرکت به‌طور قطعی مشخص نشد».
   Expected: the monthly sales chart of فرابورس.

## Reproduced (unit probe on develop 2c25bf9, no network)
| Question | Understanding step (`DeterministicCapabilityInterpreter`) | Route's own parser (`ExtractCompanySymbol`) |
|---|---|---|
| چارت روند فروش فولاد | monthly_activity_trend, company «فولاد» | «چارت» |
| روند فروش نماد شرکت فرابورس را نشون بده | monthly_activity_trend, company «فرابورس» | «شرکت» |
| نمودار روند فروش فولاد (golden case) | monthly_activity_trend, company «فولاد» | «فولاد» |

## Root cause (found in code on develop 2c25bf9)
The question is understood correctly, then the understanding is thrown away.

1. **Understanding step is right.** `DeterministicCapabilityInterpreter` treats «چارت», «نمودار», «روند», «فروش» as
   question vocabulary (`TrendWords`, `NonEntityWords`), so its company mention is «فولاد» and the validated frame
   (`ValidatedQueryFrame`) is `monthly_activity_trend` with a valid `CompanyOrSymbol` slot.
2. **The route ignores the frame's company.** In `FinancialCopilotWorkflowDefinition` (monthly activity trend
   branch, around line 1136) the company is taken as
   `SemanticFrame?.EntityCorrection?.Symbol ?? MonthlyActivityTrendIntentRules.ExtractCompanySymbol(message)`.
   The frame's validated `CompanyOrSymbol` slot is never read. Feature 178's report already notes this route
   "answers before the frame is executed" (deviation 3).
3. **The second, older parser has its own word list.** `MonthlyActivityTrendIntentRules.ExtractCompanySymbol`
   removes the longest trend phrase («روند فروش»), leaving «چارت فولاد», and takes the first token not in its own
   `StopWords`. That list has «نمودار» but not «چارت» (nor «chart», «graph»), so «چارت» wins. The same question with
   «نمودار» works, which is why the golden case «نمودار روند فروش فولاد» passes.
4. The no-data text is not from the LLM: it is the fixed fallback `MonthlyActivityTrendNotFoundText(symbol)`
   (`ComposeMonthlyReportNoData` returns no text for `supported_but_no_rows`), filled with the wrong word.

So this is duplicated knowledge: two extractors with two vocabularies, and the route trusts the weaker one.

## Proposed fix (recommended)
A. **The route uses the understood company.** In the monthly activity trend branch, take the company in this order:
   frame's valid `CompanyOrSymbol` slot → Feature 178 `EntityCorrection.Symbol` → the text extractor (only when
   there is no frame, e.g. V1 or rollback). Same change in the log line that reports `ExtractedCompanySymbol`.
B. **One owner for "this word is never a company".** `MonthlyActivityTrendIntentRules` drops its private stop list
   and filters tokens with `DeterministicCapabilityInterpreter.IsNonEntityWord` (plus its own few conversational
   openers if not already covered), and the single-token length limit rises from 6 to 12 letters (absorbs BUG-054).
   This fixes the frameless callers too (V1, billing selector, follow-up services).
C. **No-data text when the company is unknown.** If the chosen word does not resolve to any company, say so
   (Feature 178's "symbol not found" reply) instead of "no monthly data for «X»". Optional; see question 2.

Not changed: routing precedence, billing (still 0 credits for no data), data retrieval.


## Alternatives considered
- Only add «چارت» to `StopWords`: one-line, but leaves two vocabularies and the next missing word fails the same way.
- Route the framed question fully through `MonthlyActivityTrendCapabilityExecutor`: cleaner long term, but changes
  the chart payload, P/S gauge and follow-up path of this route; larger risk. Backlog candidate.

## Tests (fakes only, no TSETMC/OpenAI)
- Unit: `ExtractCompanySymbol("چارت روند فروش فولاد") == "فولاد"`, «...نماد شرکت فرابورس...» == «فرابورس», «روند فروش ماهانه بازرگام» == «بازرگام»; same for «chart»/«graph» variants and the golden
  «نمودار روند فروش فولاد».
- Workflow/endpoint: framed question with fake resolver + fake trend use case receives symbol «فولاد».
- Golden dataset: add both owner questions.

## Questions for the owner
1. Approve fix A + B (recommended)?
2. Also do C (unknown-company reply on this route, backlog item from Feature 178), or keep it separate?
