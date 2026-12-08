# Tasks: Detect umbrella sub-funds in multi-attachment Codal portfolio letters (BUG-127)

Status: Gate A: Approved by Kamran on 2026-12-08 — Gate B: Approved by Kamran on 2026-12-08 (card)

## Feature Folder

`179-fund-portfolio-answers/changes/codal-subfund-detection`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On changes are released (v1.55.0, v1.61.0, v1.68.0).
- [x] Read `user-story.md` and the design proposal.
- [x] No open question blocks this change (OQ-434–436 answered at Gate A).

## Implementation Tasks

### 1. Fixtures
- [x] T1 Real Codal letters (رسانا, پتروصبا, زرفام, رزگلد, تابان تمدن, فارما کیان, لیان): attachments page, workbooks, manifest under `Fixtures/FundPortfolio/codal-bug127/`.

### 2. Domain/Application rules (pure, `CodalPortfolioRules.cs` → split `CodalSubFundRules.cs`)
- [x] T2 `CodalSymbolKey` (normalize + tatweel + no spaces) and `CodalWords` (word split incl. tatweel as dash).
- [x] T3 `CodalDescriptionSymbol`: «نماد X» anywhere, trailing dash, whole-word candidate (FR-2).
- [x] T4 `CodalWorkbookTextSymbols`: candidates in «(X)» / «نماد X» in sheet names and text cells (FR-3).
- [x] T5 `CodalLetterAssignment`: elimination, taken symbols, review messages (FR-4/5).
- [x] T6 Keep the single-workbook path byte-for-byte (FR-7).

### 3. Ports and adapters
- [x] T7 `IFundSecurityCatalog.GetUmbrellaUnitsAsync(codalSymbol)`: fund units with the same name core as the unit of that symbol (cached index; digit-ending symbols excluded).
- [x] T8 `IFundWorkbookTextReader` + Infrastructure implementation over `WorkbookSheets` (.xlsx/.xls), bounded (first 200 rows per sheet, 1 MB of text).

### 4. Runner
- [x] T9 `CodalFetchRunner.LetterAsync`: multi-workbook letters resolved together — description, download where needed (kept for the import, no second download), text, assignment, then import per file; registration/correction unchanged.
- [x] T10 Migration `Change179CodalSubfundStopPointReset` (data only: stop point columns to NULL; Down is a no-op).

### 5. Manual choice
- [x] T11 Store: get item, update item outcome; use case `AssignCodalItemUseCase` (FR-9), audit log line.
- [x] T12 Controller endpoint + problem codes.
- [x] T13 Frontend: client call, «انتخاب صندوق» picker in the results table, codal-outcomes label for «ثبت دستی».

### 6. Docs
- [x] T14 bugs.md status, specs/README index, CHANGELOG [Unreleased] Persian line, docs for the fund portfolio source policy if it lists the resolver rules.

## Tests
- [x] U1 Description rules on the real descriptions (الف, ب, ج incl. «ي»), tatweel/RLM/ZWNJ variants.
- [x] U2 Negatives سیان/لیان, ثروت/ثروتم both ways.
- [x] U3 Text rule on the real workbooks (د), and the elimination case A{X} B{X,Y}.
- [x] U4 Runner with a fake source over the fixtures: AC-01…AC-06; single-workbook regression (دریا, رخش, سلام) AC-07.
- [x] U5 Assign use case + controller test (AC-08); EF store test for the item update (PostgreSQL integration where present).
- [x] F1 Vitest: picker shown only on review rows, posts fundId, shows result.

## Definition Of Done
- [ ] `dotnet test -c Release` green outside `specs/test-baseline.md`; `has-pending-model-changes` clean.
- [ ] Frontend lint/test/build green; typecheck no new errors.
- [ ] AC-01…AC-08 checked; AC-09 after deploy by the owner.
- [ ] CHANGELOG [Unreleased] line; bugs.md updated.

## Deviations (recorded at implementation)

- T7: the port is `ICodalFundUnitCatalog.GetFundUnitsAsync` (all fund units, cached); the umbrella rule itself is pure
  (`CodalUmbrella.Candidates`): units whose name tokens equal those of the letter's unit, Codal symbol, company name or
  registered funds' units (tokens: digits, punctuation and generic fund words dropped, trailing «ی» dropped — covers
  «آشنا»/«آشنای1» and «کالای»/«کالایی»).
- T9: a sub-fund matched in an umbrella letter gets the letter's Codal symbol as its «نماد کدال» (as new registrations already
  did), so the skip policy counts it among the letter's funds and «کالایی تابان تمدن» is not reopened on every run.
- U5: the EF item update is covered by the use-case tests with the fake store; no PostgreSQL integration test was added.
