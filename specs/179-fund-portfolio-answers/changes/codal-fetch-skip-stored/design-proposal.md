# Design proposal: fetch from Codal's portfolio-report list and skip what is already stored

Status: Gate A: Approved by Kamran on 2026-12-04 (revision 2; open question answered (a): register unknown funds automatically)

## Feature Folder   `179-fund-portfolio-answers/changes/codal-fetch-skip-stored`
## Layers / Area    backend|frontend · FinancialData
## Priority         P1
## Complexity       L
## Depends On       179 `changes/codal-fetch`, `changes/codal-fetch-schedule`, `changes/codal-fetch-resilience` (BUG-104), `changes/funds-table-redesign` (all in v1.54.0)
## References       `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/CodalFetch/` (`CodalFetchRunner`, `ICodalFundDisclosureSource`, `ICodalFetchStore`), `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/CodalFundDisclosureClient.cs`, `.../MonthlyImport/MonthlyPortfolioImportUseCases.cs` (`FundImportConfirmRequest.NewFund`), `docs/fund-portfolio-source-policy.md`

## The request (owner, 2026-12-04)

1. Every run starts from the beginning. It should first see what is already received for each period and not search or
   download it again, so Codal's rate limit is not hit.
2. Clarification: new data must come **from Codal itself**, not from the list of funds already in Sapio. Codal's
   portfolio-report list (`ReportList.aspx?…&LetterType=8…`) lists only fund portfolio reports, newest first. For each
   item (e.g. «صورت وضعیت پورتفوی … منتهی به ۱۴۰۵/۰۹/۰۶», عقیق سهام): if that fund and period is already stored, do not
   download it; a correction («اصلاحیه») is fetched again and stored; anything not stored yet is downloaded and imported.

## How this differs from what is implemented (v1.54.0)

| | Today | Requested |
|---|---|---|
| Where letters come from | One search per **registered** fund's Codal symbol (`v2/q?Symbol=…&LetterType=-1`), ≈66 searches per run | Codal's **market-wide** portfolio list (`v2/q?LetterType=8`), newest first |
| Funds covered | Only funds already registered in Sapio (OQ answer 1a: unknown sub-funds are listed, not registered) | Every fund that publishes on Codal |
| "Already received" check | Only before the **download**, by attachment id; the search and every attachments page are always requested | Before **any** request for the letter, by fund + period end |
| Corrections | Replace the stored month | Same (fetched again and stored) |

So the current design differs on the source, the scope and the moment of the check. This revision replaces it for runs
over all funds.

## Discovery (verified 2026-12-04, one request from the owner's browser)

`GET https://search.codal.ir/api/search/v2/q?LetterType=8&PageNumber=1&Audited=true&NotAudited=true&Childs=true&Mains=true&Consolidatable=true&NotConsolidatable=true&Publisher=false&CompanyState=-1&ReportingType=-1&Category=-1&CompanyType=-1&AuditorRef=-1&IsNotAudited=false`
answers the same DTO as our per-symbol search (`IsAttacker=false`): `Total=42,365`, `Page=2,119` pages, **20 letters per
page**, newest first. All 20 titles on page 1 were «صورت وضعیت پورتفوی …» (incl. «(اصلاحیه)»), each with `Symbol`,
`CompanyName`, `TracingNo`, `PublishDateTime`, `AttachmentUrl`. Page 1 covered about one day (1405/09/10 17:37 →
1405/09/11 15:30). Period ends are fund-specific dates (۱۴۰۵/۰۹/۰۶, ۱۴۰۵/۰۹/۰۷, ۱۴۰۵/۰۸/۳۰), so "period" means the exact
period end in the title, not the calendar month. The attachments page and download are unchanged.

## Proposed design

### 1. Source: the market-wide list

New port method `ICodalFundDisclosureSource.ListPortfolioLettersAsync(page, ct)` → one page of `CodalPortfolioLetter`
(same parsing, same title rule, same pace/throttle/breaker as today). The runner walks pages newest first and stops at
the first letter that is older than the **stop point** (below) or the run's window (`MonthsBack`, by publish date, as
today).

**Stop point (high-water mark).** Every run remembers the newest `PublishDateTime` it walked past with nothing left to
retry. The next run stops paging there, so a daily run reads only the new pages (≈1–3), not a whole month (≈40–60). A
run that had failed items (BUG-104) keeps the mark at the oldest failed letter, so the next run walks back to it and
retries. Stored on the run row (`HighWaterPublishedAt`, one migration).

### 2. The check before any request (pure rule `CodalLetterSkipPolicy`, unit-tested)

For each letter, from the list row alone (no request):

- **Fund**: the registered fund(s) whose Codal symbol is the letter's `Symbol` (same `EffectiveCodalSymbol` as today).
- **Not a correction** and every such fund already has an **active** report with that **period end date**
  → skip: no attachments page, no download. Row outcome `AlreadyStored`.
- **Correction**: skip only if this letter (`TracingNo`) was already handled by an earlier run (a settled row); otherwise
  attachments → download → import with `ReplaceExisting` (stored as a new revision; the old one is superseded, as today).
- **Umbrella letter** (one letter, one workbook per sub-fund, e.g. `رویین`): skipped when the letter was already handled
  for every registered fund under the symbol, or all of them have the period; otherwise opened, and workbooks already
  settled are not downloaded (existing per-attachment skip).
- **Unknown fund** (no registered fund has that Codal symbol): see the open question.

One query per page loads what is needed: active `(FundId, PeriodEndDate)` for the funds on the page, and settled
`(TracingNo, FundId)`.

### 3. One fund («صندوق» filter set to one fund)

Keeps the current per-symbol search (one request instead of paging the whole market), with the same skip rule.

### 4. Failed items (BUG-104)

Unchanged: failures are not settled and have no stored report, so they are retried; the stop point (§1) makes sure the
next run walks back far enough.

### 5. Admin UI

- Results table: `AlreadyStored` letters are folded into one line («N گزارش از قبل دریافت شده بود»); status line shows
  pages read, letters, files, skipped.
- Funds table: a fund whose report for the run's period was already stored shows «از قبل دریافت شده».
- Text under «دریافت از کدال» updated: it reads Codal's portfolio-report list.

## Open question for the owner

**Funds that publish on Codal but are not in Sapio** (most of the list: Sapio has 66 funds, Codal has many more).
Before, the answer was "do not register automatically" (OQ 1a).

- **(a) Register automatically** from the letter (Codal symbol, company name) and import — the database follows Codal.
  The first run meets hundreds of new funds: it is bounded by the existing cap (300 files) and time budget, so filling
  one month takes a few daily runs.
- **(b) Only registered funds**: letters of other funds are skipped with no request (just counted, «صندوق ثبت‌نشده»).
  The list still drives the fetch; adding a fund stays a deliberate admin act.

## Expected effect

- A run where everything is stored: only the new list pages (usually 1–3 requests), no attachments page, no download.
  Today: ≈66 searches + one attachments page per letter.
- Each new report costs exactly: its share of a list page + 1 attachments page + 1 download per workbook.

## Alternatives considered

- Keep the per-symbol search and only skip stored periods (revision 1 of this proposal): rejected by the owner's
  clarification (source must be Codal's list, not the registered funds).
- Walk the whole window every run without a stop point: simpler, but ≈40–60 list requests per daily run.

## Risks

- Codal may change `LetterType=8` or its paging: parsing failures are visible (BUG-104 handling), the per-fund run still
  works.
- A letter whose `Symbol` differs from the registered fund's Codal symbol is seen as an unknown fund (same matching rule
  as today; fix by setting «نماد کدال» on the fund page).
- (a) only: automatically registered funds have the Codal company name; the admin may edit their identity later.

## Plan (for Gate B, after Gate A)

1. Application: `ListPortfolioLettersAsync` on the port; `CodalLetterSkipPolicy`; runner for all-funds runs (paging,
   stop point, skip, import, auto-register if (a) via `FundImportNewFund`); `AlreadyStored` outcome; store queries
   (active periods, settled letter-funds, stop point).
2. Infrastructure: list request in `CodalFundDisclosureClient` (JSON, same pace/throttle); EF queries; migration for the
   run's stop point.
3. Frontend: folded summary row, «از قبل دریافت شده», counts, help text.
4. Tests (fakes, no codal.ir): stored period → no attachments/download call; correction → fetched once, then skipped;
   umbrella partly stored → opened, settled workbooks not downloaded; stop point → paging stops, walks back after a
   failure; unknown fund per (a)/(b); one-fund run uses per-symbol search. Recorded, sanitised `LetterType=8` fixture.
5. Docs: `tasks.md`, `CHANGELOG.md` `[Unreleased]` (Persian), `docs/fund-portfolio-source-policy.md`.
6. Verify: `dotnet build -c Release`, unit + architecture tests, admin Vitest. PR to `develop`.

## Acceptance criteria

- AC-01: An all-funds run reads Codal's portfolio-report list (`LetterType=8`) newest first, not one search per fund.
- AC-02: A letter whose fund already has an active report for that period end is skipped with no request to Codal.
- AC-03: A correction is fetched and stored once (new revision); a later run does not fetch it again.
- AC-04: A letter not stored is downloaded and imported; items that failed in an earlier run are retried.
- AC-05: A run with nothing new reads only the list pages newer than the previous run's stop point.
- AC-06: Unknown funds are handled per the owner's answer ((a) registered and imported / (b) counted and skipped).
