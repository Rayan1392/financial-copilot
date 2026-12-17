# User Story: Automatic DPS (approved cash dividend per share) from Codal

## Feature Folder

`216-codal-dividend-per-share` (provisional number; renumber at merge if taken)

## Layers / Area

Layers: backend | database | frontend
Area: FinancialData | Administration

## Priority

P1

## Complexity

L (four phases, each its own PR)

## Depends On

179 `changes/codal-fetch`, `changes/codal-fetch-resilience` (BUG-104), `changes/codal-fetch-skip-stored`; BUG-133 catch-up (same Codal client)

## References

- `specs/216-codal-dividend-per-share/design-proposal.md` (approved at Gate A, 2026-12-17)
- `src/backend/FinancialCopilot.Infrastructure/Financial/FundPortfolio/Codal/CodalFundDisclosureClient.cs`, `CodalFundPortfolioOptions.cs`
- `src/backend/FinancialCopilot.Application/FinancialData/FundPortfolio/CodalFetch/` (`CodalJalali`, run/lease/stop-point pattern)
- `src/backend/FinancialCopilot.Application/FinancialData/MonthlyReportCatchUp/` (market-wide list pattern)
- `src/backend/FinancialCopilot.Infrastructure/Financial/Ingestion/CompanyResolverService.cs` (`ResolveAsync`), `PersianSymbolNormalizer`
- `src/backend/FinancialCopilot.Worker/ImeBackfillWorker.cs` (resumable backfill pattern)
- `docs/domain-glossary.md` (price adjustment event), `docs/fund-portfolio-source-policy.md`
- Data model: `FinancialIngestionDbContext` (`Companies`, `NoavaranEligibleCompanies`, `TradingInstruments`)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As Sapio's administrator,
I want the approved cash dividend per share of every company in our symbol table fetched from Codal automatically,
stored with its source, reviewable and editable in the admin panel,
so that the symbol card and the chat can answer dividend questions from our own database.

## Business Context

Dividend per share (DPS) is one of the most asked numbers for a share and is not stored anywhere in Sapio today. Codal
publishes it in the «تصمیمات مجمع عمومی عادی سالیانه» (ن-۵۲) letter of each company.

## Scope

- Phase 1: one shared Codal gateway (single client, priority gate), ن-۵۲ list and letter reading, form parser, number
  parser, tests with real Codal HTML.
- Phase 2: storage (letters with correction history, company dividends), daily job, sanity check, review states.
- Phase 3: admin page `/admin/data/dividends` (tabs: status, backfill, review queue, stored dividends, coverage),
  resumable backfill, manual edit, symbol aliases.
- Phase 4: symbol card section, chat answer, data tool (separate Gate B after OQ-629).

## Out Of Scope

- Payment schedule (ن-۱۳), non-annual meetings, DPS adjustment for capital increases.
- Codal's paid web service (OQ-624: not now).
- A cross-process (API + Worker) Codal pace (OQ-625: per-process gate accepted).

## Functional Requirements

1. Letters come from Codal's market-wide list `LetterType=20` by publish-date window, newest first; never one search
   per symbol per run. A single-symbol fetch exists only as an admin repair action.
2. A letter already stored (same TracingNo) makes no request. A letter whose symbol is not in our table makes no detail
   request.
3. Re-running never creates duplicates; a newer correction («اصلاحیه») replaces the stored value; older letters stay as
   history.
4. A manual admin edit is never overwritten by a job; a newer Codal letter for that row opens a review item.
5. A letter without the DPS row is «نیازمند بررسی», never zero.
6. Persian and Arabic digits, thousands separators (`,` `،` `٬`), decimal mark (`٫` `.`), parentheses (negative) and
   dashes (empty) are read correctly.
7. DPS and EPS are stored in rials; capital and total dividend in million rials; every record carries the Codal link
   and tracing number.
8. Sanity check at par 1,000 rials: `DPS × capital ÷ 1000 ≈ total dividend` within 0.5% or 1 million rials (OQ-626);
   a mismatch is stored and opens a review item.
9. A subsidiary's letter published under the parent's symbol is never stored as the parent's DPS.
10. Symbols are matched with `PersianSymbolNormalizer` (ي/ك) and the ambiguity-aware resolver; renamed or Codal-specific
    symbols through admin-editable aliases. Ambiguous or unknown → review.
11. All DPS Codal traffic runs in the Worker through the shared gateway at low priority; fund portfolio and catch-up
    requests go first; a Codal block pauses DPS work (30 min, doubling to 4 h).
12. When ≥ 30% of ≥ 10 letters in a run cannot be parsed, the run fails with «ساختار کدال تغییر کرده است» and the
    daily job stops writing until an admin resumes it.
13. Daily run at 20:00 Tehran over the last 7 days; in configured assembly-season months twice (14:00, 20:00) over the
    last 14 days.
14. Backfill over five fiscal years by default (OQ-628), one window per Jalali month, resumable after a stop or crash.

## Data / Schema

Migration `Feature216CodalDividends` in `FinancialIngestionDbContext` (additive): `CodalDividendLetters`,
`CompanyDividends`, `CodalDividendRuns`, `CodalDividendRunWindows`, `CodalSymbolAliases`. Columns and keys: design
proposal §2.5 and §3. Raw letter body kept for review rows, others for 90 days (OQ-627).

## API (if any)

Phase 3, admin only, `api/v1/admin/dividends`:

| Method | Route | Notes |
|---|---|---|
| POST | `runs` | «دریافت اکنون» (queues a run; 409 when one is active) |
| GET | `runs/latest`, `runs/{id}` | status and counters |
| POST/GET | `backfill`, `backfill/{id}` | start with fiscal-year range; progress by window |
| POST | `backfill/{id}/stop`, `backfill/{id}/resume` | |
| GET | `review` | filters: reason, symbol, fiscal year, state; paged |
| POST | `review/{letterId}/accept`, `dismiss`, `map-symbol`, `reparse` | |
| GET/PUT | `dividends`, `dividends/{id}` | list with filters; manual edit with reason; `revert` to Codal |
| GET | `coverage` | companies without DPS for their latest fiscal year |
| POST | `symbol-fetch` | one symbol (repair) |

## AI Query Path (if any)

Phase 4 only (V2 path, reads `CompanyDividends`; no Codal call at request time). Separate Gate B.

## UI (if any)

Phase 3: `/admin/data/dividends`, tabbed (وضعیت، بازیابی سابقه، صف بررسی، سودهای ثبت‌شده، پوشش), compact tables with
filters and drawers (owner's admin UI rule).

## Non-Functional Requirements

- Every Codal request: 20 s timeout, retries only on timeout/5xx (max 2), 2 s shared pace, verification page →
  cool-down, 403/429/IsAttacker → block (no retry). CAPTCHAs are never solved.
- Switches `CodalDividends:Enabled`, `CodalDividends:BackfillEnabled`, off by default.
- Logs: run id, window, page, tracing number, outcome; never the letter body. Metric for parse failures.
- Runs hold a lease; an abandoned run is resumable.

## Acceptance Criteria

Phase 1
- [ ] AC-1 Only one Codal `HttpClient` type is registered; fund portfolio and catch-up tests pass unchanged.
- [ ] AC-2 With a Low and a High request waiting, the High one is sent first; the 2 s pace holds for both.
- [ ] AC-3 The شپدیس 1405/06/31 fixture parses to DPS 1,400, EPS 1,468, capital 233,572,772, total 327,001,881 and
      passes the sanity check.
- [ ] AC-4 A fixture without the DPS row parses to `DpsRowMissing`; an unknown layout to `FormUnrecognized`.
- [ ] AC-5 The number table (digits, separators, ٫, parentheses, dash) parses as specified.
- [ ] AC-6 The ن-۵۲ title parser returns the fiscal year end and the correction flag for all fixture titles.

Phase 2
- [ ] AC-7 Running the same window twice stores no new row.
- [ ] AC-8 A correction published later replaces the value; the older letter stays in history; an older letter
      arriving after a newer one does not replace it.
- [ ] AC-9 A manual value is not changed by a run; a review item is opened instead.
- [ ] AC-10 Missing DPS row, mismatch, ambiguous symbol and subsidiary letters land in review and not in
      `CompanyDividends` (mismatch: stored and in review).
- [ ] AC-11 With the switch on in production, a daily run stores the week's letters; the next run adds nothing.

Phase 3
- [ ] AC-12 The owner starts a one-month backfill, stops it and resumes it; it continues at the right window and page.
- [ ] AC-13 Review queue actions (accept, manual value, map symbol, dismiss, re-parse) work and are audited.
- [ ] AC-14 Coverage lists companies without DPS for their latest fiscal year, with filters.
- [ ] AC-15 A fund portfolio run started during a backfill keeps its normal speed (DPS waits).

## Assumptions

- `Total`/`Page` from Codal are reliable enough to size runs; the backfill estimate is replaced with the measured
  `Total` (OQ-622).
- The current ن-۵۲ form carries `DividendPerShare` in a row and the value in an element whose id ends with `_Span1`
  (owner's browser check, 2026-12-17). Older layouts are confirmed only from fixtures (OQ-622).
- `Childs=true` stays in the list query (OQ-623); the company-name check guards against subsidiary letters.
