# Tasks: Accept Fund Workbooks With External Links

Status: Gate A: Approved by Kamran on 2026-12-03 (BUG-096; «این باگ را برطرف کن» with the full design and task list in one message). Gate B: Approved by Kamran on 2026-12-03 (same message)

## Feature Folder

`179-fund-portfolio-answers/changes/external-links`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `Depends On` done (179 released in v1.48.0).
- [x] Read `user-story.md` and the code listed under References.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Package guard (Infrastructure)

- [x] 1.1 `XlsxWorkbookPackage.GuardArchive`: no longer rejects parts under `xl/externalLinks/`; still rejects `vbaProject`, the macro-enabled content type, `embeddings/` and `activeX/`, with the message "Macros, embedded objects and ActiveX controls are not accepted."
- [x] 1.2 `XlsxWorkbookPackage.HasExternalLinks(archive)` (and `ExternalLinksIgnored` on the opened package): true when the package has parts under `xl/externalLinks/`. The package bytes are not changed.

### 2. Monthly reader (Infrastructure)

- [x] 2.1 `MonthlyDisclosureWorkbookReader`: when the package has external links, adds an Info issue `EXTERNAL_LINKS_IGNORED` to the disclosure's issues; cell values stay the cached values from the sheet XML.

### 3. Preview checks (Application)

- [x] 3.1 `FundImportSummary.Checks`: an info check `EXTERNAL_LINKS` with «لینک‌های خارجی فایل نادیده گرفته شد؛ مقادیر ذخیره‌شده خوانده شد.» (`FundDisclosureIssueCodes.ExternalLinksIgnoredMessage`) when the Info issue is present. The issue is stored with the report's other extraction issues at confirm.

### 4. Records

- [x] 4.1 BUG-096 in `specs/bugs.md`; requirement 1 of `specs/179-fund-portfolio-answers/user-story.md` points to this change.
- [x] 4.2 `CHANGELOG.md` line under `[Unreleased]` → `### Fixed`.

## Tests

- [x] Unit: `tests/FinancialCopilot.UnitTests/FundWorkbookExternalLinks096Tests.cs` — a workbook with external links is accepted and its linked cells read their cached values (AC-01); `vbaProject`, `embeddings/`, `activeX/` and the macro-enabled content type are rejected (AC-02); the preview checks include the `EXTERNAL_LINKS` info check (AC-03).
- [x] Existing Feature 179 tests kept unchanged as the regression for the other checks (AC-04).

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`. Tests not run in this session at the owner's request.
- [x] No frontend change (the preview already renders info checks).
- [x] No schema change, no migration, no switch.
- [~] AC-01 – AC-04 covered by tests (results pending, see above); AC-05 by the owner after release.
