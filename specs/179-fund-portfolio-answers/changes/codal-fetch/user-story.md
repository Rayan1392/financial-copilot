# User Story: Fetch Fund Portfolio Reports from Codal

## Feature Folder

`179-fund-portfolio-answers/changes/codal-fetch`

## Layers / Area

Layers: backend · database · frontend · ops
Area: FinancialData · Administration

## Priority

P1

## Complexity

L

## Depends On

179-fund-portfolio-answers (released in v1.48.0); `179-fund-portfolio-answers/changes/fund-selection-by-symbol` (BUG-101, PR #8).

## References

- `design-proposal.md` in this folder: verified Codal endpoints and the multi-attachment (umbrella fund) finding.
- `docs/fund-portfolio-source-policy.md`: a Codal adapter needs verified source details.
- Code: `MonthlyPortfolioImportUseCases.cs` (preview, confirm), `EfCoreFundPortfolioImportStore`, `MajorShareholdersSyncWorker` (run/lease pattern).

## Story

As a data admin, I press «دریافت از کدال» on `/admin/fund-portfolio`. The server fetches the registered funds' monthly
portfolio workbooks from Codal and stores each one for its own fund, so I no longer download and upload them by hand.

## Requirements

1. **Start.** `POST /api/v1/admin/fund-portfolio-codal/runs` with `monthsBack` (1 to `MaxMonthsBack`, default 1) and an optional `fundId`. It queues a run (202). While a run is queued or running, it returns that run (200). With `CodalFundPortfolio:Enabled` off it returns 503 `CODAL_FETCH_DISABLED`.
2. **Letters.** For each distinct Codal symbol of the funds in scope (the fund's «نماد کدال», else its symbol), the worker reads the JSON search newest first. It stops at letters published before the range or after `MaxSearchPages`. A letter is a portfolio letter when its title has «صورت وضعیت» and «پورتفو/پرتفو» with «منتهی به yyyy/mm/dd». «اصلاحیه» marks a correction. Letters are handled oldest first.
3. **Fund of a workbook.** The order is: the symbol in the attachment description («نماد X» or «(X)» at the end); else, for a letter with one workbook, the letter's Codal symbol or the only fund under that Codal symbol. A symbol that no fund has gives «صندوق ثبت نشده». No symbol in a letter with several workbooks gives «صندوق تشخیص داده نشد». The report name is never used.
4. **Import.** The workbook goes through the existing preview and confirm for that fund, with no symbol choices (OQ 2a: unresolved names stay for the review page). The actor is the admin who started the run.
5. **Idempotency.** An attachment (TracingNo + attachment id) with a settled outcome (Imported, Replaced, AlreadyImported, MonthExists, ImportRefused) is not processed again. The same file gets «تکراری». If the fund already has the month, the attachment is skipped («ماه موجود») unless the letter is a correction, which replaces the month (new revision).
6. **Limits.** Codal is paced at one request per second (configurable), each request times out at 20 s, and timeouts or 5xx are retried at most 2 times with jittered backoff. «IsAttacker», 403 or 429 stop the run at once. A run stops after `MaxAttachmentsPerRun` files or `RunBudgetMinutes`, and the next run continues from there. Downloads must be `PK` zip files of at most 10 MB.
7. **One run at a time.** A filtered unique index allows one queued or running run. The worker claims it with a lease that it renews per letter, and a run whose lease runs out is marked abandoned.
8. **Results.** The page shows the latest run's status and counts, the reason when it stopped, and one row per workbook: fund, Codal symbol, month, outcome with message, unresolved names, and a link to the Codal letter. It polls every 3 s while the run is active and reloads the funds table when the run stored something.
9. **Codal symbol.** The fund page gets a «نماد کدال» field (`PUT …/funds/{id}/codal-symbol`, at most 40 characters, blank clears it).

## Out of Scope

- The monthly schedule (stage 3, a separate change).
- Registering funds automatically (OQ 1a).
- Non-portfolio letters.

## Acceptance Criteria

- AC-01: An umbrella letter with three workbooks stores each registered sub-fund's workbook for that sub-fund and lists an unregistered one as «صندوق ثبت نشده» (unit test).
- AC-02: A second run downloads and imports nothing new (unit test).
- AC-03: A stored month is skipped; a correction replaces it (unit test).
- AC-04: «IsAttacker» stops the run as failed with the reason; the attachment cap stops it and the next run continues (unit tests).
- AC-05: The search, attachments-page and file-name parsers read the verified shapes and refuse XML or bot pages (unit tests).
- AC-06: The panel starts a run with the chosen range and fund, polls it, and shows each outcome; the Codal symbol editor saves and clears (Vitest).
- AC-07 (owner, after release, with `CodalFundPortfolio__Enabled=true` on the server): «دریافت از کدال» for the last month stores the funds' Aban 1405 reports; the سورنا sub-funds go to their own funds after their «نماد کدال» is set to «رویین».

## Assumptions

- The production server reaches `search.codal.ir` and `www.codal.ir` (checked by the owner on 2026-12-04 for the search).
- Codal's attachments page keeps the `dgAttachmentList` table. If it changes, the run fails visibly and the manual upload still works.
