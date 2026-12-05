# Design Proposal: Complete Import of Multi-Sheet Fund Portfolio Workbooks

Status: Gate A: Approved by Kamran on 2026-12-05 (decision card «تأیید با پیشنهادها»: OQ-368–OQ-370 as recommended)

## Feature Folder   `179-fund-portfolio-answers/changes/multi-sheet-import`
## Layers / Area    backend · frontend · FinancialData · Administration
## Priority         P1 (Data Completeness)
## Complexity       L
## Depends On       179-fund-portfolio-answers; changes `portfolio-accuracy` (BUG-107, v1.58.0), BUG-109 (v1.58.3),
                    `unresolved-backfill` (v1.59.0) — same reader, resolver and reprocess
## References       `MonthlyDisclosureWorkbookReader.cs`, `XlsxWorkbookPackage.cs` (Infrastructure);
                    `FundDisclosureRowLabel.cs`, `FundMonthlyPortfolioRules.cs` (Domain);
                    `ConfirmFundPortfolioImportUseCase`, `ReprocessStoredFundReportsUseCase`, `GetFundPortfolioCardUseCase`,
                    `FundPortfolioTextComposer` (Application); `EfCoreFundPortfolioImportStore`; `CodalPortfolioRules`;
                    `src/frontend/src/components/app/fund-portfolio-card.tsx`; golden file
                    `/mnt/project-files/multisheet-import/tekpad-1405-08.xlsx` (owner upload 2026-12-05)

## Request (owner, 2026-12-05)

Sapio's output for «ارزش پرداز آریان (تکپاد)», Aban 1405, does not match the official Codal workbook. The workbook has
three equity sheets («سهام», «سهام1», «سهام2»); the owner suspects only the first is read. Find the root cause, import
every continuation sheet for every fund without double counting the carry rows, keep BUG-107 rules, reconcile item sums
with the workbook's totals and warn on mismatch, add «گواهی سپرده کالایی» to the asset mix, repair history, and prove it
with the Tekpad golden file (Ebtekar as regression). Gates A → B → C.

## 1. What the golden file contains (all numbers read from the workbook)

Sheets: «روکش», «سهام» (rows 10–29, then «جمع نقل به صفحه بعد»), «سهام1» («جمع نقل از صفحه قبل», rows 10–29, «جمع نقل
به صفحه بعد»), «سهام2» («جمع نقل از صفحه قبل», rows 10–31, then an **unlabeled** grand-total row 32 = `SUM(Y9:Y31)`
including the carried-in row), «سپرده بانکی», «گواهی سپرده کالا» (title «3-1- سرمایه‌گذاری در گواهی سپرده کالایی»,
3 lines, unlabeled total), and income sheets (some also continued, e.g. «درآمد سرمایه گذاری در سهام1»).
Every holdings sheet has a **unit row** («ریال» / «درصد») between the column labels and the first data row.

| Measure (equity, all three sheets) | Workbook | First sheet only |
|---|---|---|
| Lines (positions) | **62** (20 + 20 + 22) | 20 |
| Held at month end / at start | **56 / 54** | 20 / 20 |
| Symbols = issuers at month end (no rights lines in this file) | **56 / 56** | 20 / 20 |
| Σ month-end value (= grand total Y32) | **38,181,143,828,538** rial (3,818.11 B toman) | 27,426,248,220,029 |
| Σ purchase cost (= M32) | **7,349,808,205,261** (734.98 B toman) | 4,290,422,191,995 |
| Σ sale proceeds (= Q32) | **4,681,219,808,672** (468.12 B toman) | 1,873,601,310,873 |
| Σ start value / start cost / end cost | 34,493,706,675,173 / 25,405,654,023,702 / 28,883,544,318,855 | — |
| Σ «افزایش سرمایه» quantity | 103,143,346 (صنعتی مینو 36,790,000; ویتانا 66,000,000; رهیاب پیام گستران 353,346) | 36,790,000 |
| Equity weight of total assets | **95.858%** | 68.857% |
| Total assets (value ÷ weight) | 39,830,772,551,456 rial (3,983.08 B toman) | same |
| Top-10 weight (instrument = issuer) | 46.86% (all ten are on «سهام») | 46.86% |
| New entries / exits | **8 / 6** | 0 / 0 |
| Increases / decreases / unchanged | 17 / 17 / 12, plus 2 capital-increase-only (مینو, رهیاب) | — |
| Closed in-month round trips (start = end = 0) | 0 | 0 |
| Largest purchase / sale | سنگ آهن گهرزمین 1,383.40 B rial / صنعتی زر ماکارون 698.56 B rial | same |
| Row reconciliation | all reconcile except «آکو باتری ایرانیان» (start 69,362,410 + buy 11,378,287 − sell 5,878,287 ≠ end 5,500,000; the file itself, start value 0) | — |
| Mix: equity / commodity certificates / deposits / other | **95.858% / 1.188% / 2.500% / 0.454%** | — |

Commodity sheet: «گواهی سپرده پیوسته شمش طلای +995», «… مس کاتد», «… شمش نقره 999.9»; Σ value 473,322,268,660 rial.
Deposits: 3 rows, Σ 995,653,678,345 rial (2.500%).

## 2. What today's reader (develop = v1.59.0) does with this file — run, not assumed

The file was read with `MonthlyDisclosureWorkbookReader` on develop 106de55:

```
sheets: روکش=Derivatives, سهام=Equity, سهام1=Equity, سهام2=Equity, سپرده بانکی=Deposits, گواهی سپرده کالا=Other, …
lines=0  deposits=0  blocked=True
Blocking HOLDINGS_HEADER_LAYOUT  ستون‌های شیت «سهام» شناخته نشد …
Warning  EXTRA_EQUITY_SHEET       شیت «سهام1» هم سهام دارد و خوانده نشد …
Warning  EXTRA_EQUITY_SHEET       شیت «سهام2» هم سهام دارد و خوانده نشد …
Error    DEPOSIT_HEADER_LAYOUT    ستون‌های «مبلغ» … در شیت «سپرده بانکی» پیدا نشد
```

With the unit row removed (test copy), the same reader returns exactly the first-sheet column above: 20 lines,
27,426,248,220,029 rial, 68.86%, the two `EXTRA_EQUITY_SHEET` warnings, no total mismatch (the carry-out row equals the
first sheet's sum), and the commodity sheet ignored. That is the owner's hypothesis, confirmed.

So the **current** production code cannot store this file at all. The Sapio output the owner compared must have come
from an earlier stored revision or a differently laid-out copy; Gate C will take the "before" column from production
(OQ-371).

## 3. Root causes

| # | Symptom | Layer | Root cause |
|---|---|---|---|
| RC1 | «سهام1», «سهام2» not imported | Ingestion | `Read` counts equity sheets and skips every one after the first (`++equitySheets > 1` → `EXTRA_EQUITY_SHEET`, severity Warning). Deliberate one-sheet assumption from Feature 179; the warning does not stop storing or publishing. |
| RC2 | (latent) a continuation sheet would stop at its first row | Ingestion / Domain rule | `FundDisclosureRowLabel.Classify` tests «جمع…» before the carry prefixes, so «جمع نقل از صفحه قبل» / «جمع نقل به صفحه بعد» are `Total`; `ReadHoldings` breaks at the first `Total`. A continuation sheet whose first row is the carried-in total would yield 0 lines. |
| RC3 | Whole file blocked (equity and deposits) | Ingestion | `HeaderLayout` labels each column with its **lowest** header text; the unit row «ریال»/«درصد» overwrites «خالص ارزش فروش», «بهای تمام شده», «مبلغ», «درصد به کل دارایی ها». No month-end value column → `HOLDINGS_HEADER_LAYOUT` (Blocking); no «مبلغ» → `DEPOSIT_HEADER_LAYOUT`. |
| RC4 | Grand total never checked | Ingestion | The final total row has no label; rows without a name are skipped. Totals are compared per sheet, for month-end value only, with a Warning. Purchases and sales are never reconciled. |
| RC5 | Commodity certificates missing from the mix | Ingestion + Business logic | `Classify` knows equity, fund units, fixed income, deposits; «سرمایه‌گذاری در گواهی سپرده کالایی» matches none → `Other`, not read. `FundPortfolioMix` has no commodity bucket: commodity lines found inside an equity sheet fall into «سایر». Ebtekar's (empty, hidden) commodity sheet even carries a copied fixed-income title, so title-only classification would mis-file it. |
| RC6 | Incomplete report published silently | Application | Only `Error`/`Blocking` change status (`NeedsReview`/not stored); the card reads any active report regardless of `NeedsReview`. |
| RC7 | History cannot be repaired by re-importing | Application | Re-importing the same file returns `AlreadyImported` (file hash); the stored-report reprocess (BUG-107) only corrects derived fields of existing lines and never adds lines. |

## 4. Proposed design

### 4.1 Reader: sections that span sheets (RC1, RC2, RC4)

- Read **every** sheet whose role is a holdings role; remove `EXTRA_EQUITY_SHEET`. Consecutive sheets of the same role
  form one *section run*; each sheet keeps its own layout (Codal templates repeat the header). A sheet without its own
  header whose first data row is a carried-in total takes the previous sheet's layout of that role (generic, not
  tied to sheet names or counts).
- `FundDisclosureRowLabel` (Domain) gets explicit kinds, carry prefixes tested **before** «جمع»:
  `CarryIn` («جمع نقل از صفحه قبل», «نقل از صفحه قبل», «انتقال از صفحه قبل»), `CarryOut` («جمع نقل به صفحه بعد», …),
  `Total` («جمع», «جمع کل», «جمع نهایی»). Carry rows are never lines and do not end the sheet; `Total` ends the run.
- An **unlabeled total row** (no name, numbers in the value columns, after the last item) is recognised as `Total`.
- Lines keep `SheetIndex` + `SourceRow`, so identity across sheets stays unique and the BUG-107 reprocess key still works.

### 4.2 Header labels ignore unit rows (RC3)

A header text that is only a unit («ریال», «درصد», «میلیون ریال») is not a label; each
column keeps its lowest **non-unit** text. Applies to holdings and deposits. A unit «میلیون ریال» is recorded so
amounts can be scaled (only rial is seen today; any other unit → `Error` issue, not a silent scale).

### 4.3 Completeness check (RC4, RC6)

Per section run, the reader computes Σ items and compares them with the workbook's own figures:

1. the chain: each `CarryIn` = previous sheet's `CarryOut` = running Σ;
2. the run's final `Total` for month-end value, purchase cost, sale proceeds (and start value / costs where present);
3. deposits and commodity sections the same way.

Tolerance: max(1,000 rial, 0.01%) as today. A difference raises `SECTION_TOTAL_MISMATCH` / `CARRY_CHAIN_MISMATCH`
with the sheet, cell and both numbers. A holdings-looking sheet that was not read raises `HOLDINGS_SHEET_NOT_READ`.
Severity: **Error** (report stored as «نیازمند بررسی», admin list flags it, card shows «این گزارش با جمع کل فایل کدال
نمی‌خواند»), see OQ-368. Row-level quantity checks (`ROW_NOT_RECONCILED`) and the BUG-107 corporate-action split stay
as they are.

### 4.4 Commodity certificates (RC5)

- New section `CommodityCertificates`: a sheet whose title or section title says «گواهی سپرده کالا…» / «گواهی سپرده
  کالایی» (checked before the fixed-income words), or whose lines are all commodity names (`شمش`, `گواهی سپرده`, `سکه`)
  — so a template with a copied fixed-income title is still filed correctly. Lines get `Kind = CommodityCertificate`
  (existing enum value; no migration expected for the line table).
- `FundPortfolioMix` gets `CommodityCertificates`; card, text composer and frontend show «گواهی سپرده کالایی».
- Commodity lines are **not** equity: excluded from symbol/issuer counts, concentration and equity movements, listed in
  their own small block (OQ-369).

### 4.5 Re-import and history (RC7)

- Same file again: still `AlreadyImported`, no duplicate (unchanged, tested).
- New admin action «بازخوانی کامل گزارش‌ها از فایل ذخیره‌شده» (dry-run → apply), next to the BUG-107 reprocess on
  `/admin/fund-portfolio`. It re-reads each active monthly report's stored workbook; when today's read differs in its
  line set (sheet, row, name, quantities), deposits or totals, **apply** writes a new revision of the same fund/month
  that supersedes the active one (existing `CommitImportAsync` path, same file hash allowed for a rebuild only), keeps
  saved symbol mappings and manual choices (resolved again through `FundLineResolution`), and writes an audit row.
  A second run finds nothing. Dry-run output: per report — lines before/after, Σ value before/after, sheets added,
  new issues; CSV like the backfill.
- Funds whose Codal file was **never stored** because RC3 blocked it: the run lists Codal fetch items that ended
  «ReportBlocked» with the header-layout code; «دریافت از کدال» retries them (verify in Gate B that
  `CodalLetterSkipPolicy` does not treat a blocked letter as settled; if it does, mark them unsettled).
- Caches: apply calls `IFundPortfolioChangeNotifier.FundsChanged()` (card, holders and chat caches already listen);
  Gate B checks every cache keyed by report id.

Before deploy, the owner can size the damage in production with:

```sql
SELECT r."FundId", r."PeriodEndJalali", count(*) FROM "FundPortfolioExtractionIssues" i
JOIN "FundPortfolioReports" r ON r."Id" = i."ReportId"
WHERE i."IssueCode" = 'EXTRA_EQUITY_SHEET' AND r."IsActive" GROUP BY 1, 2;
```

(table and column names to be checked in Gate B; the dry-run is the authoritative list.)

## 5. Tests and acceptance

- Golden Tekpad (fixture `tekpad-1405-08.xlsx`): the test reads the expected numbers from the workbook's own total and
  carry cells through the raw package (no constant in production code): 62 lines, 56 held, Σ value/purchases/sales =
  grand-total row, commodity 3 lines, deposits 3 rows, no `SECTION_TOTAL_MISMATCH`, one `ROW_NOT_RECONCILED`
  (آکو باتری), card mix 95.858 / 1.188 / 2.500 / 0.454, entries 8, exits 6.
- Synthetic: single sheet; three sheets with carry rows; carry chain broken → `CARRY_CHAIN_MISMATCH`; a missing item →
  `SECTION_TOTAL_MISMATCH` (Error, NeedsReview); unlabeled total; unit row; continuation sheet without header.
- Re-import: same file → `AlreadyImported`; rebuild twice → second run no change.
- Regression: Ebtekar (46 lines, BUG-107 assertions), Atlas, Ahrom fixtures unchanged.
- Gate C: re-generate Tekpad from production and give a table: Codal / Sapio before / Sapio after / pass, row by row
  (62 + 3 + 3) and for every measure in §1.

## 6. Alternatives considered

- *Read sheets by name («سهام», «سهام1», …)*: rejected — names vary («سهام ادامه», « سهام»), content is the stable signal.
- *Merge sheets before parsing*: rejected — loses sheet/row provenance used by reprocess, review and audit.
- *Fix history by deleting and re-fetching from Codal*: rejected as default — destructive, depends on Codal being up;
  the stored workbook is already in the database.

## 7. Open questions (proposed OQ-368 – OQ-371)

- **OQ-368** Completeness mismatch: store as «نیازمند بررسی» with a visible note on the card (recommended), or block the import.
- **OQ-369** Commodity certificates: own mix bucket and outside equity counts/concentration (recommended), or counted with equity.
- **OQ-370** History: new revision via dry-run → apply «بازخوانی کامل» (recommended), or only fix new imports.
- **OQ-371** "Before" column: which Sapio output was compared (screenshot / chat answer), since today's code blocks this file.
