# User Story: Detect umbrella sub-funds in multi-attachment Codal portfolio letters (BUG-127)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-subfund-detection`

## Layers / Area

Layers: backend | database | frontend
Area: FinancialData · Administration

## Priority

P1

## Complexity

M

## Depends On

179-fund-portfolio-answers/changes/codal-fetch-skip-stored, 179-fund-portfolio-answers/changes/unlisted-funds, 179-fund-portfolio-answers/changes/nonequity-workbooks (all released)

## References

- `specs/179-fund-portfolio-answers/changes/codal-subfund-detection/design-proposal.md` (Gate A approved by Kamran 2026-12-08, OQ-438–440 as proposed)
- `specs/bugs.md` BUG-127
- Code: `CodalPortfolioRules.cs` (`CodalAttachmentFundResolver`), `CodalFetchUseCases.cs` (`CodalFetchRunner.LetterAsync/ImportAsync`), `EfCoreFundSecurityCatalog`, `WorkbookSheets`, `EfCoreCodalFetchStore`, `FundPortfolioCodalFetchController`, `codal-fetch-panel.tsx`
- Fixtures: `tests/FinancialCopilot.UnitTests/Fixtures/FundPortfolio/codal-bug127/` (real Codal letters, downloaded 2026-12-08) and `…/codal-1405-08/` (دریا, رخش, سلام, پتروصبا, زرفام)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the Sapio data admin,
I want «دریافت از کدال» to give each workbook of an umbrella fund's portfolio letter to its own sub-fund,
so that sub-fund reports and their corrections are stored without manual uploads.

## Business Context

Umbrella («بخشی» / multi-commodity) funds publish one Codal letter with one workbook per sub-fund. The 1405/09/17 run left
12 of 13 review rows as «صندوق تشخیص داده نشد»; corrections (رسانا, رزگلد) were not applied, and the funds' cards show
stale or missing months.

## Scope

- Matching keys: Persian/Arabic letters, ZWNJ, direction marks and spaces (existing `FundSecurityName.Normalize`) plus tatweel.
- Candidates of a letter: registered funds under the letter's Codal symbol (and aliases) + catalog fund units with the
  same umbrella name core (catalog name without digits/punctuation; e.g. «صندوق س. بخشی گستره فیروزه1…4»).
- Description rules: «(نماد X)»/«نماد X» anywhere; «- X»/«– X»/«ـ X» at the end; a candidate as a whole word.
- File-text rule when the description gives none (or a shared one): sheet names + text cells, candidates written «(X)» or «نماد X».
- One file ↔ one symbol per letter (elimination); otherwise review with an exact message.
- Unknown named symbol registered automatically with «نماد کدال» = letter's Codal symbol (existing path).
- Corrections replace the month (existing path).
- One-off reset of the Codal stop point (migration) so the next all-funds run reopens the missed letters.
- Admin manual choice of the fund for a review row (API + result-table picker).

## Out Of Scope

- Single-workbook letters (behaviour unchanged).
- Typing a new symbol in the manual choice (OQ-440 answered: existing funds only).
- Reader changes to the workbooks themselves.

## Functional Requirements

1. FR-1 Keys: tatweel «ـ» is ignored inside words and read as a dash between words; all other normalization as today.
2. FR-2 Description: rules in the order «نماد X» → trailing dash → whole-word candidate; a whole-word rule never matches a
   substring («سیان»≠«لیان», «ثروت»≠«ثروتم», both directions); two different candidate words → no symbol.
3. FR-3 File text: only for workbooks without a description symbol or whose symbol is also found for another workbook of
   the letter; only candidates count.
4. FR-4 Assignment: elimination per letter; a symbol already settled for this letter in an earlier run is not reused.
5. FR-5 Review message: «N پیوست؛ نمادهای یافت‌شده: X (پیوست i)، …؛ نامشخص: پیوست j، …» or «نماد «X» در N پیوست پیدا شد».
6. FR-6 Registration and corrections as today (`FundImportCodalFund`, `ReplaceExisting = IsCorrection`).
7. FR-7 Single-workbook letters: unchanged path.
8. FR-8 Migration clears the stored stop point once.
9. FR-9 `POST api/v1/admin/fund-portfolio-codal/items/{itemId}/assign {fundId}`: only an unsettled FundNotDetected /
   FundNotRegistered item; one download; preview + confirm for that fund; the item row gets the outcome and
   «ثبت دستی توسط ادمین»; 404 unknown item/fund, 409 settled item or running conflict, 502/503 Codal failure (row unchanged).
10. FR-10 UI: «انتخاب صندوق» on those rows, searchable fund list, «ثبت», result/error in the row.

## Data / Schema

`FundPortfolioCodalFetchRuns.StopPointPublishedKey/StopPointCoversFromMonth` set to NULL by a data-only migration
(`Change179CodalSubfundStopPointReset`). No schema change. Item rows updated in place by the assign use case.

## Acceptance Criteria

- [ ] AC-01 Fixture الف (رسانا correction): four workbooks → رسانا, چتر, نمک, مسگون, outcome Replaced (runner test).
- [ ] AC-02 Fixture ب (پتروصبا): پتروصبا Imported; بنکر registered, Codal symbol پتروصبا.
- [ ] AC-03 Fixture ج (زرفام): زرفام and سیگلو (Arabic «ي») resolved.
- [ ] AC-04 Fixture د: رزگلد/نقراتی, تابش/نقرفام, فارما کیان/یوتیلیتی/سیمان, لیان/سیان resolved from the file text.
- [ ] AC-05 Negatives: سیان↔لیان, ثروت↔ثروتم never match each other.
- [ ] AC-06 Ambiguity: two files with the same symbol → both review, exact message.
- [ ] AC-07 Regression: دریا, رخش, سلام single-workbook letters resolve exactly as before.
- [ ] AC-08 Assign endpoint imports a review row for the chosen fund; settled rows refused.
- [ ] AC-09 Production (owner, after deploy): «همهٔ صندوق‌ها» + «ماه آخر» stores the Aban corrections of رسانا/چتر/نمک/مسگون,
      پتروصبا+بنکر and رزگلد+نقراتی each from its own file; no «صندوق تشخیص داده نشد» left for these letters.

## Assumptions

- Catalog names of sub-funds share a name core differing only by digits (checked read-only on prod 2026-12-08:
  گستره فیروزه1–4, انديشه صبا1/2-بخشي, كالاي آشنا/آشناي1, كالاي آرمان آتي/آتي1, كالاي تابان تمدن/تمدن1, بخشي كيان1–3,
  كالاي ديباي معيار/معيار1).
- Symbols ending in a digit (رسانا2, نمك4 — other unit classes) are not candidates.
