# BUG-120 — «گزارش عملکرد ماهانه فباهنر» reads «ماهانه فباهنر» as the symbol

Status: Gate A: Approved by Kamran on 2026-12-07 · Gate B: Approved by Kamran on 2026-12-07 (options A + B + C)

## Layers / Area
backend · AI (chat routing: quarterly report table vs monthly activity trend)

## What happened (owner report 2026-12-07, v1.68.1)
Web chat «گزارش عملکرد ماهانه فباهنر» → «نماد «ماهانهفباهنر» را در فهرست نمادها پیدا نکردم», twice, 0 credits.
Expected: the monthly activity (monthly sales) answer for فباهنر, the same as «روند فروش ماهانه فباهنر».

## Reproduced (unit probe on develop 16b1ac0, `DeterministicCapabilityInterpreter` with the V2 scope)
| Question | Capability | Company mention | Quarterly table? | Trend route? |
|---|---|---|---|---|
| گزارش عملکرد ماهانه فباهنر | financial_statement_table 0.99 | «ماهانه فباهنر» | yes | no |
| گزارش فعالیت ماهانه فباهنر | none | «فعالیت», «فباهنر» | no | no |
| عملکرد ماهانه فباهنر | none | «عملکرد», «فباهنر» | no | no |
| روند فروش ماهانه فباهنر | monthly_activity_trend 0.97 | «فباهنر» | no | yes |

## Root cause
1. «گزارش عملکرد» is one of `FinancialStatementTableIntentRules.QuarterlyReportAliases` (the Feature 144 quarterly
   income-statement table). `LooksLikeQuarterlyReportTableQuery` accepts it without checking that the question asks
   for a *monthly* report, so the message is taken as the quarterly table with 0.99.
2. The quarterly company hint is the text left after removing report words. «ماهانه» is not one of its stop words,
   so the hint is «ماهانه فباهنر». The interpreter uses that hint as the only company mention, the resolver
   normalizes it to «ماهانهفباهنر», finds nothing, and Feature 178 replies "symbol not found" with that word.
3. «گزارش فعالیت ماهانه» / «عملکرد ماهانه» (the Codal name of the monthly report) are not monthly-trend wordings in
   the web chat at all (Telegram's `TelegramMonthlyReportRecognizer` already knows «فعالیت ماهانه»), and «عملکرد»,
   «فعالیت» are not in the shared non-entity vocabulary, so they would become company mentions too.

## Proposed fix
A. **Monthly wording is the monthly activity trend.** Add «گزارش عملکرد ماهانه», «گزارش فعالیت ماهانه»,
   «عملکرد ماهانه», «فعالیت ماهانه» to `MonthlyActivityTrendIntentRules.SupportedTrendPhrases`, and the first two as
   Persian aliases of `monthly_activity_trend` in `InitialConversationalCapabilityCatalog` (registry evidence 0.97).
   The answer is the existing monthly sales chart, same as «روند فروش ماهانه X» (no new data, no new billing rule).
B. **The quarterly table does not take a monthly question.** `LooksLikeQuarterlyReportTableQuery` returns false when
   the text has the word «ماهانه» / «monthly» and no quarter cue («فصلی», «فصل», «quarter…»). «۱۲ ماهه», «۶ ماهه»
   are a different word («ماهه») and keep their current behavior.
C. **One vocabulary.** Add «عملکرد», «فعالیت» to `DeterministicCapabilityInterpreter.NonEntityWords` (shared with the
   trend route since BUG-105), and «ماهانه» to the quarterly hint `StopWords`, so a report word never becomes a symbol.

Not changed: «گزارش عملکرد فباهنر», «گزارش عملکرد فصلی فباهنر» and «عملکرد مالی فصلی X» stay the quarterly table.

### Alternative (not recommended)
Only C: «گزارش عملکرد ماهانه فباهنر» would then open the *quarterly* income table of فباهنر, which is not what
"monthly" asks for.

## Risks
- A real symbol spelled «عملکرد» or «فعالیت»: none in the catalog to my knowledge; the resolver would still see the
  other tokens. To be checked against the symbol catalog in tests' fixtures.
- Fund questions with «گزارش ماهانه صندوق X» are not touched (bare «گزارش ماهانه» is not added).

## Plan (Gate B)
1. Rules A, B, C above (three files in `Application/AI/Orchestration`).
2. Unit tests (`Bug120MonthlyPerformanceReportTests`): for the four wordings above with فباهنر, the interpreter's top
   capability is `monthly_activity_trend`, the only company mention is «فباهنر», `LooksLikeV2QuarterlyReportTableQuery`
   is false, `ExtractCompanySymbol` is «فباهنر»; «گزارش عملکرد فصلی فباهنر» and «گزارش عملکرد فباهنر» stay quarterly.
3. Golden case in `SemanticDialogueGovernance` for «گزارش عملکرد ماهانه فباهنر».
4. Touched suites, then full `dotnet test -c Release` once, compared with clean develop.
5. `specs/bugs.md` BUG-120 row, Persian CHANGELOG line under [Unreleased], PR to develop and merge (pre-approved).
