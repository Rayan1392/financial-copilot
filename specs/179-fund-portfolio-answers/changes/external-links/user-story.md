# User Story: Accept Fund Workbooks With External Links

## Feature Folder

`179-fund-portfolio-answers/changes/external-links`

## Layers / Area

Layers: backend
Area: FinancialData · Administration

## Priority

P1

## Complexity

S

## Depends On

179-fund-portfolio-answers (released in v1.48.0).

## References

- `specs/179-fund-portfolio-answers/user-story.md` — requirement 1 «Accepted file» (changed by this change), the preview checks of requirement 7.
- `specs/bugs.md` — BUG-096.
- Code: `XlsxWorkbookPackage` (`GuardArchive`, `HasExternalLinks`), `MonthlyDisclosureWorkbookReader` (Feature 179 monthly reader), `XlsxFundPortfolioWorkbookParser` (older v1 parser, shares `GuardArchive`) in `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/`; `FundImportSummary.Checks` (`MonthlyPortfolioImportUseCases.cs`) and `FundDisclosureIssueCodes` (`FundMonthlyDisclosureContracts.cs`) in `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/MonthlyImport/`.
- Office Open XML package layout: external workbook links are stored under `xl/externalLinks/`; macros under `xl/vbaProject.bin` with the macro-enabled content type (`.xlsm`); embedded objects under `xl/embeddings/`; ActiveX controls under `xl/activeX/`.
- Tests: `tests/FinancialCopilot.UnitTests/FundWorkbookExternalLinks096Tests.cs` (new), the existing Feature 179 tests (`FundMonthlyDisclosureReader179Tests`, `FundPortfolioImportUseCases179Tests`, `FundPortfolioRules179Tests`).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin of the fund portfolios,
I want to upload a fund's monthly portfolio file from Codal even when it has links to other Excel files,
so that I do not have to clean the file in Excel before every import.

## Business Context

The owner reported on 2026-12-03 that uploading a monthly portfolio workbook on «پرتفوی صندوق‌ها» (`/admin/fund-portfolio`) is refused with "Macros, embedded objects, and external links are not accepted." when the file has external links (formulas such as `='[1]Sheet1'!A1`). Most Codal fund portfolio files have them. The owner gave the design and asked for the fix in the same message («این باگ را برطرف کن», with the task list), which approves Gate A and Gate B on 2026-12-03. The owner allowed simply loosening the check when a test proves that the reader opens such a file and reads its cached values.

## Discovery (2026-12-03)

1. `XlsxWorkbookPackage.GuardArchive` rejected any package entry under `xl/externalLinks/`, together with macros and embedded objects. The guard is shared by the Feature 179 monthly reader and the older v1 parser, so both refused such files.
2. The reader reads only the cell values cached in the sheet XML (`<v>`); it never recalculates formulas and never opens the parts under `xl/externalLinks/`. A linked formula's cached value is the value Excel showed when the file was saved, which is what the admin sees in the file.
3. Ignoring the links needs no change to the package: the stored workbook bytes stay the same, so the SHA-256 duplicate detection («قبلاً ثبت شده») is unchanged.
4. Pictures and drawings were accepted before and stay accepted.

## Scope

- Accept `.xlsx` fund workbooks that contain external links, in the monthly reader and in the older v1 parser (shared guard).
- Keep rejecting macros, embedded objects and ActiveX controls.
- Tell the admin in the preview that the links were ignored.

## Out Of Scope

- Stripping the links from the stored file, or following them to the linked workbooks.
- Recalculating formulas.
- Any frontend change: the preview already renders info checks.
- Schema change, migration or switch.

## Functional Requirements

1. **External links.** A package with parts under `xl/externalLinks/` is no longer rejected. The reader reads the cached cell values and does not open the link parts. The stored workbook bytes are not changed.
2. **Still rejected.** A package with a VBA project (`vbaProject`), the macro-enabled workbook content type (`.xlsm`), embedded objects (`embeddings/`) or ActiveX controls (`activeX/`) is rejected with "Macros, embedded objects and ActiveX controls are not accepted."
3. **Preview note.** When the file has external links, the monthly reader raises an Info issue `EXTERNAL_LINKS_IGNORED`, and the preview shows an info check `EXTERNAL_LINKS` (not an error, not a warning): «لینک‌های خارجی فایل نادیده گرفته شد؛ مقادیر ذخیره‌شده خوانده شد.»
4. **Stored issue.** The Info issue is stored with the report's other extraction issues, so the report's issue count in the admin table includes it.
5. **Other checks.** Every other check of the parser (zip, row and column limits, size, cover, sections, totals, previous month) is unchanged.

## Acceptance Criteria

- [ ] AC-01: A workbook with external links is accepted, and the values read for linked cells equal their cached values.
- [ ] AC-02: A workbook with a VBA project or the macro-enabled content type (`.xlsm`), with embedded objects, or with ActiveX controls is still rejected.
- [ ] AC-03: The preview of a workbook with external links shows the info check «لینک‌های خارجی فایل نادیده گرفته شد؛ مقادیر ذخیره‌شده خوانده شد.»
- [ ] AC-04: The other parser checks are unchanged (the existing Feature 179 tests).
- [ ] AC-05: On production the owner uploads a Codal fund workbook with external links and confirms it (owner's check).

AC-01 to AC-04 are covered by the tests listed in `tasks.md`; they stay unchecked until those tests have run (not run in this session at the owner's request; see `tasks.md`, Definition Of Done).

## Assumptions

- A cached value is present for every linked cell Codal files carry, because Excel saves it with the formula. A linked cell without a cached value is read as missing, like any other empty cell; no new behavior is added for it.
- The older v1 parser shares the guard and therefore also accepts external links; it adds no preview note, since it has no preview checks.
