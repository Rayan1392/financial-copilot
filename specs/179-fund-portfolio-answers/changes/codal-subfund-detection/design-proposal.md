# BUG-127 — «دریافت از کدال» does not detect sub-funds in multi-attachment portfolio letters

Status: **Approved at Gate A by Kamran on 2026-12-08 (OQ-438–440 as proposed)**
Change folder (after Gate A): `specs/179-fund-portfolio-answers/changes/codal-subfund-detection/`
Layers / Area: backend · database (one-off stop-point reset) · frontend · FinancialData
Reported by the owner 2026-12-08 (v1.68.0+, prod run of 1405/09/17: 12 of 13 «نیازمند بررسی» rows are
«صندوق تشخیص داده نشد — شرح پیوست نماد صندوق را ندارد و اطلاعیه چند فایل دارد.»).

## Root cause (develop 9299e64, `CodalPortfolioRules.cs` → `CodalAttachmentFundResolver`)

1. `NamedSymbol(description)` only knows two shapes, both anchored at the **end** of the text:
   `نماد X` as the last words, or `(X)` as the last parentheses. So
   - «… گستره فيروزه (نماد رسانا) منتهي به 1405.08.30» fails (the date follows the parentheses);
   - «… منتهي به 1405/08/30 - بنکر» fails (dash form unknown);
   - «… آبان ماه 1405 سيگلو» fails (bare last word unknown).
2. When the description names nothing and the letter has more than one workbook, the resolver gives up **before
   downloading**: the file's own text («… فولاد مبارکه(حدید)», «… بخشی کیان (فارما)») is never looked at.
3. Each workbook is resolved alone; nothing checks that two files of one letter did not get the same fund.
4. The run's stop point has already moved past the letters that failed, so even a fixed build would not reopen them
   on a «ماه آخر» run (the walk stops at the previous run's newest letter).

Correction handling itself is fine: `ReplaceExisting = letter.IsCorrection` already replaces the month; the رسانا/چتر/
نمک/مسگون corrections were simply never matched to a fund.

Normalization (step 1 of the report) already mostly exists: `FundSecurityName.Normalize` maps ي/ى→ی, ك→ک, ZWNJ→space,
drops all Unicode *format* characters (U+200E/F, U+202A–E are category Cf) and collapses spaces. Missing: tatweel «ـ»
(U+0640) — it is used as a dash («ـ X») and sometimes inside words. It will be handled in the Codal matcher's key only
(changing the shared `Normalize` touches every import and the chat alias catalog).

## Proposed design

### A. Candidates of a letter
`CodalLetterCandidates` = distinct symbols of
- registered funds whose Codal symbol (or own symbol) is the letter's Codal symbol, with their aliases;
- catalog fund units (ISIN IRT…) that belong to the same umbrella: same company name in the catalog as the umbrella's
  unit, or whose name contains the umbrella's name core (the letter's `CompanyName` without «صندوق سرمایه گذاری»,
  «بخشی», «مبتنی بر …»). **Assumption to check on prod before Gate B:** what TSETMC calls these units (I will read
  رسانا/چتر/نمک/مسگون, رزگلد/نقراتی, لیان/سیان in the prod catalog through the admin instrument search, read-only).

### B. Symbol from the attachment description (order as in the report)
1. `(نماد X)` or `نماد X` anywhere (X = the following word, stops at «)», «-», «منتهی», a digit). Rule kept for the
   old end-anchored «(X)» form (BUG-100 shapes stay as they are).
2. `- X`, `– X`, `ـ X` at the end of the description.
3. A candidate as a **whole word** of the description: word boundaries after normalization (space, punctuation,
   parentheses, dash, start/end), never a substring — «سیان» does not match «لیان», «ثروت» does not match «ثروتم» and
   the reverse. Longest candidate first; a description with two different candidate words gives no symbol (ambiguous).

Rules 1–2 may give a symbol that is not a candidate (e.g. «بنکر»): it is accepted as named (it is explicit), and
registered by step E.

### C. Symbol from the file text (only when B found nothing, or B's symbol is shared by another file of the letter)
The workbook is downloaded (it has to be downloaded for the import anyway, so this adds no request except for files
that end up unresolved). A new Application port `IFundWorkbookTextReader` (Infrastructure: the existing
`WorkbookSheets` reader, so .xlsx and .xls both work) returns sheet names + all text cells (= sharedStrings for .xlsx).
In that text, find candidates written as `(X)` or `نماد X` (whole word). Only candidates count, because workbooks are
full of parentheses («(ریال)», «(سهامی عام)»). A file may find several (e.g. a sub-fund report that also names the umbrella).

### D. One file ↔ one symbol per letter
All unsettled workbooks of the letter are resolved together, then assigned by elimination:
- a symbol found in exactly one file, where that file has no other *exclusive* symbol, is assigned to it; repeat
  until nothing changes (so A{رزگلد}, B{رزگلد, نقراتی} → B=نقراتی, then A=رزگلد);
- what is left stays «نیازمند بررسی» with an exact message, e.g.
  «۳ پیوست؛ نمادهای یافت‌شده: فارما (پیوست ۱)، یوتیلیتی (پیوست ۲)؛ نامشخص: پیوست ۳» or
  «نماد «سیمان» در ۲ پیوست پیدا شد».
- A symbol taken by a workbook settled in an earlier run of the same letter is not given to another file.
- **Single-workbook letters keep today's path unchanged** (description `نماد X`/`(X)` at the end, else the letter's
  symbol) — regression guard for دریا, رخش, سلام and the rest.

### E. Unknown symbol → register automatically
Unchanged mechanism (`FundImportCodalFund` + `RegisteredAsync`): linked to the catalog unit when exactly one free unit
has the symbol, else an unlisted fund; its «نماد کدال» = the letter's Codal symbol (already set today when it differs
from its own symbol). بنکر becomes a fund with Codal symbol پتروصبا.

### F. Corrections
Unchanged: a correction letter imports with `ReplaceExisting`, the month's report is replaced (new revision).

### G. Reopening the letters already missed
One-off EF migration that deletes the stored Codal stop point (`CodalStopPoint`), so the first all-funds run after the
deploy walks the whole window again. The skip policy keeps it cheap: letters whose funds already have the period send
no request; only the letters with unmatched workbooks are reopened. (Alternative: an admin button «بازخوانی کامل
بازه»; more UI for a one-time need.)

### H. Manual choice for «نیازمند بررسی» rows (admin)
- API: `POST /api/admin/fund-portfolio-codal/items/{itemId}/assign` `{ fundId }` — only for an unsettled
  FundNotDetected / FundNotRegistered row. Downloads that one attachment again (one request, the source's timeout and
  block handling), previews and confirms it for the chosen fund (`ReplaceExisting` = the letter is a correction),
  and updates the row: outcome Imported/Replaced/MonthExists/ImportRefused, message «ثبت دستی توسط ادمین».
  Audited with the admin's id as actor and correlation `codal-assign:{itemId}`.
- UI: in the run's result table, a «انتخاب صندوق» button on those rows → a searchable fund picker (the page already
  loads the fund list) → «ثبت». Errors shown in the row.

### Not changed
List walk, skip policy, throttling/breaker (BUG-104), single-fund runs, the preview/confirm import itself.

## Tests
- Fixtures: the real attachment descriptions of الف/ب/ج/د and the real workbooks (downloaded once from Codal on the
  owner's computer, spaced requests), stored under `tests/.../Fixtures/CodalSubFunds/`.
- Unit: description rules (الف, ب, ج incl. Arabic «ي»), content rule (د: رزگلد/نقراتی, تابش/نقرفام, فارما/یوتیلیتی/
  سیمان, لیان/سیان), elimination, exact review message; negatives سیان↔لیان, ثروت↔ثروتم both ways; tatweel/RLM/ZWNJ.
- Runner tests with a fake source: correction of رسانا letter → four Replaced; پتروصبا letter → پتروصبا Imported +
  بنکر registered with Codal symbol پتروصبا; two files same symbol → both review.
- Regression: single-workbook letters (دریا, رخش, سلام) resolve as before.
- Assign use case + endpoint test; frontend picker test.

## Acceptance (owner, after deploy)
«دریافت از کدال» → «همهٔ صندوق‌ها» + «ماه آخر»: Aban corrections of رسانا, چتر, نمک, مسگون Replaced; پتروصبا and
بنکر, رزگلد and نقراتی each with its own file; no «صندوق تشخیص داده نشد» left for these letters. If a letter still
cannot be matched, the row carries the exact message and the manual choice.

## Open questions (proposed numbers)
- **OQ-438** Umbrella candidates from the catalog: by same catalog company / name core (proposed), or only registered
  funds + explicit names in the description (narrower: سیگلو/سیان are found only if already in Sapio).
- **OQ-439** Reopening missed letters: one-off stop-point reset migration (proposed), or an admin «بازخوانی کامل بازه» button.
- **OQ-440** Manual choice: existing funds only (proposed), or also «نماد جدید» typed by the admin (registers it).
