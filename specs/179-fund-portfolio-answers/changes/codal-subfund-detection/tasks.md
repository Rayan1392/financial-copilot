# Tasks: Detect umbrella sub-funds in multi-attachment Codal portfolio letters (BUG-127)

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`179-fund-portfolio-answers/changes/codal-subfund-detection`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On changes are released (v1.55.0, v1.61.0, v1.68.0).
- [x] Read `user-story.md` and the design proposal.
- [x] No open question blocks this change (OQ-434–436 answered at Gate A).

## Implementation Tasks

### 1. Fixtures
- [ ] T1 Real Codal letters (رسانا, پتروصبا, زرفام, رزگلد, تابان تمدن, فارما کیان, لیان): attachments page, workbooks, manifest under `Fixtures/FundPortfolio/codal-bug127/`.

### 2. Domain/Application rules (pure, `CodalPortfolioRules.cs` → split `CodalSubFundRules.cs`)
- [ ] T2 `CodalSymbolKey` (normalize + tatweel + no spaces) and `CodalWords` (word split incl. tatweel as dash).
- [ ] T3 `CodalDescriptionSymbol`: «نماد X» anywhere, trailing dash, whole-word candidate (FR-2).
- [ ] T4 `CodalWorkbookTextSymbols`: candidates in «(X)» / «نماد X» in sheet names and text cells (FR-3).
- [ ] T5 `CodalLetterAssignment`: elimination, taken symbols, review messages (FR-4/5).
- [ ] T6 Keep the single-workbook path byte-for-byte (FR-7).

### 3. Ports and adapters
- [ ] T7 `IFundSecurityCatalog.GetUmbrellaUnitsAsync(codalSymbol)`: fund units with the same name core as the unit of that symbol (cached index; digit-ending symbols excluded).
- [ ] T8 `IFundWorkbookTextReader` + Infrastructure implementation over `WorkbookSheets` (.xlsx/.xls), bounded (first 200 rows per sheet, 1 MB of text).

### 4. Runner
- [ ] T9 `CodalFetchRunner.LetterAsync`: multi-workbook letters resolved together — description, download where needed (kept for the import, no second download), text, assignment, then import per file; registration/correction unchanged.
- [ ] T10 Migration `Change179CodalSubfundStopPointReset` (data only: stop point columns to NULL; Down is a no-op).

### 5. Manual choice
- [ ] T11 Store: get item, update item outcome; use case `AssignCodalItemUseCase` (FR-9), audit log line.
- [ ] T12 Controller endpoint + problem codes.
- [ ] T13 Frontend: client call, «انتخاب صندوق» picker in the results table, codal-outcomes label for «ثبت دستی».

### 6. Docs
- [ ] T14 bugs.md status, specs/README index, CHANGELOG [Unreleased] Persian line, docs for the fund portfolio source policy if it lists the resolver rules.

## Tests
- [ ] U1 Description rules on the real descriptions (الف, ب, ج incl. «ي»), tatweel/RLM/ZWNJ variants.
- [ ] U2 Negatives سیان/لیان, ثروت/ثروتم both ways.
- [ ] U3 Text rule on the real workbooks (د), and the elimination case A{X} B{X,Y}.
- [ ] U4 Runner with a fake source over the fixtures: AC-01…AC-06; single-workbook regression (دریا, رخش, سلام) AC-07.
- [ ] U5 Assign use case + controller test (AC-08); EF store test for the item update (PostgreSQL integration where present).
- [ ] F1 Vitest: picker shown only on review rows, posts fundId, shows result.

## Definition Of Done
- [ ] `dotnet test -c Release` green outside `specs/test-baseline.md`; `has-pending-model-changes` clean.
- [ ] Frontend lint/test/build green; typecheck no new errors.
- [ ] AC-01…AC-08 checked; AC-09 after deploy by the owner.
- [ ] CHANGELOG [Unreleased] line; bugs.md updated.
