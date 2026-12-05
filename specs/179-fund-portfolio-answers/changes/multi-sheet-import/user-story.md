# User Story: Complete Import of Multi-Sheet Fund Portfolio Workbooks (BUG-110)

## Feature Folder   `179-fund-portfolio-answers/changes/multi-sheet-import`
## Layers / Area    backend · database · frontend · FinancialData · Administration
## Priority         P1
## Complexity       L
## Depends On       179-fund-portfolio-answers; changes `portfolio-accuracy` (BUG-107), BUG-109, `unresolved-backfill` — all released (v1.58.0–v1.59.0)
## References       `design-proposal.md` (Gate A approved 2026-12-05); `MonthlyDisclosureWorkbookReader`, `XlsxWorkbookPackage`,
                    `FundDisclosureRowLabel`, `FundInstrumentKindRule`, `ConfirmFundPortfolioImportUseCase`,
                    `ReprocessStoredFundReportsUseCase`, `GetFundPortfolioCardUseCase`, `FundPortfolioTextComposer`,
                    `EfCoreFundPortfolioImportStore`, `FundPortfolioPersistence` (FinancialProviderDbContext),
                    `CodalPortfolioRules`; `src/frontend/src/components/app/fund-portfolio-card.tsx`,
                    `components/admin/fund-portfolio-admin-page.tsx`; `docs/domain-glossary.md`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As Sapio's owner and as a user asking about a fund's portfolio,
I want every holdings sheet of a Codal monthly workbook, including continuation pages, to be imported once and checked
against the workbook's own totals,
so that the fund card and chat answers reflect the whole portfolio, and an incomplete report never goes out unnoticed.

## Business Context

Large funds («ارزش پرداز آریان (تکپاد)») split the equity table over several sheets with carry rows, put a unit row
under the header and report commodity certificates on a sheet of their own. Today such a file is blocked or reduced
to its first sheet (≈ 69% instead of 96% of assets for Tekpad, 20 of 62 positions, no entries or exits).

## Scope

- Reader: all holdings sheets of a role; carry-in / carry-out / labeled and unlabeled totals; unit rows; continuation
  sheets without their own header; completeness checks (carry chain, grand total of value, purchases, sales).
- Commodity-certificate section and mix bucket «گواهی سپرده کالایی», outside equity metrics (OQ-369).
- Completeness mismatch = Error → report «نیازمند بررسی», flagged in admin, note on the card (OQ-368).
- Admin «بازخوانی کامل گزارش‌ها از فایل ذخیره‌شده» (dry-run / apply / CSV) writing superseding revisions (OQ-370).
- Codal letters whose file was blocked by the header-layout error become fetchable again.

## Out Of Scope

- Income sheets («درآمد سرمایه گذاری در سهام1», …) — continuation handling for income quality (→ backlog).
- Fixing source-file errors (e.g. «آکو باتری ایرانیان» quantities); they stay as `ROW_NOT_RECONCILED`.
- Unresolved-symbol work (backfill thread).

## Functional Requirements

1. Every sheet classified as a holdings role (equity, fund units, fixed income, commodity) is read; `EXTRA_EQUITY_SHEET` is removed.
2. `FundDisclosureRowLabel` returns `CarryIn`, `CarryOut`, `Total`, `Placeholder`, `Item`; carry prefixes (with or without «جمع») are tested before «جمع».
3. Carry rows are never lines and do not end a sheet; a `Total` (labeled, or a row without a name carrying numbers in the value columns after at least one item) ends the section on that sheet.
4. A header cell that is only a unit («ریال», «درصد», «میلیون ریال», «تعداد») does not replace the column's label; units other than rial raise an `Error` issue `HOLDINGS_UNIT_NOT_RIAL`.
5. A sheet whose first data row is a `CarryIn` and that has no recognisable header uses the previous sheet's layout of the same role.
6. Completeness per section run: `CARRY_CHAIN_MISMATCH` when a carry-in differs from the running sum (value, purchases, sales); `SECTION_TOTAL_MISMATCH` when the final total differs for month-end value, purchase cost or sale proceeds; tolerance max(1,000 rial, 0.01%); both `Error`. `HOLDINGS_SHEET_NOT_READ` (`Error`) when a holdings-role sheet has unreadable columns and another sheet of the run was read.
7. Commodity section: a sheet whose section title or top texts name «گواهی سپرده کالا»/«گواهی سپرده کالایی» (tested before fixed-income words), or a holdings sheet whose item names are all commodity names; its lines get `Kind = CommodityCertificate`.
8. Card mix gains `CommodityCertificates`; commodity lines are excluded from equity symbol/issuer counts, top-10 concentration and movement counters; the text composer and the web card show «گواهی سپرده کالایی».
9. A report stored with a completeness `Error` shows on the card and in the chat text: «این گزارش با جمع کل فایل کدال نمی‌خواند؛ ارقام ممکن است ناقص باشد.»; the admin funds table flags it.
10. Uploading or fetching a file already stored → `AlreadyImported`, nothing written (unchanged).
11. Rebuild use case: for each active monthly report, re-read the stored workbook; if lines (sheet, row, raw name, quantities, amounts), deposits, total assets or issues differ, dry-run lists it (lines before/after, Σ value before/after, sheets added, new issue codes); apply commits a new revision of the same fund/month superseding the active one, resolving instruments through `FundLineResolution` (saved mappings and manual choices kept), with audit status history «StoredReportRebuilt», then `FundsChanged()`. A second run changes nothing. CSV export of the dry-run.
12. `CodalLetterSkipPolicy`: a letter whose only outcome for a fund was a blocked import is not settled and is fetched again.

## Data / Schema

`FinancialProviderDbContext`, table `FundPortfolioReports`: the unique index `(ProviderName, FileSha256)` becomes unique
only for active rows (`HasFilter("\"IsActive\"")`), so a rebuild revision may reuse the file hash of the revision it
supersedes. `FindReportByFileAsync` returns the active report of a hash, else the latest. Migration
`Change179MultiSheetRebuild`. No new columns: line `Kind` already has `CommodityCertificate`; section is in the payload JSON.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/admin/fund-portfolio-imports/rebuild` | `{ apply: bool }` | reports, changed, per-report rows | admin only, same guard as stored-report reprocess |

## UI

`/admin/fund-portfolio`: section «بازخوانی کامل از فایل ذخیره‌شده» (dry-run, CSV, apply) beside «بازپردازش گزارش‌های
ذخیره‌شده»; funds table badge «جمع نمی‌خواند». Card: mix segment «گواهی سپرده کالایی», completeness note.

## Non-Functional Requirements

Reader limits unchanged (60 sheets, 2,000 rows). Rebuild processes one report per transaction under the existing
advisory lock, honours cancellation, logs counts per report; apply is idempotent.

## Acceptance Criteria

- [ ] AC-01 Tekpad golden: 62 equity lines from «سهام», «سهام1», «سهام2»; no carry or total row stored; Σ month-end value, purchase cost and sale proceeds equal the workbook's grand-total cells (read by the test from the file); no `SECTION_TOTAL_MISMATCH` / `CARRY_CHAIN_MISMATCH`; the only `ROW_NOT_RECONCILED` is «آکو باتری ایرانیان».
- [ ] AC-02 Tekpad deposits: 3 rows, Σ = the sheet's total cell; commodity: 3 lines of kind `CommodityCertificate`, Σ = total cell.
- [ ] AC-03 Tekpad card: 56 held positions, 8 new entries, 6 exits, 2 capital-increase-only holdings, mix equity / commodity / deposits / other = 95.86 / 1.19 / 2.50 / 0.45%, top-10 46.86%, largest purchase سنگ آهن گهرزمین, largest sale صنعتی زر ماکارون — each expected value computed in the test from the workbook's cells.
- [ ] AC-04 Synthetic: one-sheet report unchanged; three-sheet report with carry rows read once; a broken carry chain and a missing row each raise an `Error` and store the report as NeedsReview; unlabeled total recognised; unit row ignored; continuation sheet without header read with the previous layout.
- [ ] AC-05 Same file imported twice → `AlreadyImported`, one report; rebuild applied twice → second run reports 0 changes.
- [ ] AC-06 Rebuild keeps saved mappings and manual symbol choices; superseded revision inactive; card shows the new revision.
- [ ] AC-07 Regression: Ebtekar golden tests (BUG-107), BUG-109 tests, Atlas and Ahrom fixtures pass unchanged.
- [ ] AC-08 Gate C (owner, production): Tekpad re-generated through the real path; table Codal / before / after / pass, row by row and for every measure of design-proposal §1.

## Assumptions

- Codal templates repeat the header on continuation sheets (true for Tekpad); requirement 5 covers the others.
- Amounts are in rial; quantities in the «افزایش سرمایه» column are shares even when the unit row says «ریال» (Tekpad).
- The "before" column of Gate C comes from production as the owner saw it (OQ-371, open; does not block Gate B).
