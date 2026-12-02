# User Story: market share count as the comparable EPS basis

## Feature Folder

`144-quarterly-financial-reports-table/changes/market-share-count-eps-basis`

## Layers / Area

Layers: backend | frontend | ops
Area: FinancialData

## Priority

P2

## Complexity

M

## Depends On

144; 177 slice 1 (`TradingInstruments.TotalShares`).

Implementation needs 177 committed. Turning this change's switch on needs `TsetmcMarketWatch:TotalSharesEnabled` on and 177 AC-10
confirmed. 177 AC-09 (price comparison) is not needed.

## References

- `specs/144-quarterly-financial-reports-table/changes/market-share-count-eps-basis/design-proposal.md` (approved at Gate A)
- `specs/144-quarterly-financial-reports-table/spec.md`, `design.md`, `banking/spec.md` (shared newest-quarter share basis)
- `specs/177-tsetmc-market-watch-feed/user-story.md` (requirement 7, share count)
- `docs/domain-glossary.md`: «Total shares», «Registered capital (سرمایه ثبتی)»
- Data model: `FinancialIngestionDbContext`; `Companies` (`InstrumentCode`, `SymbolIsin`), `TradingInstruments`
  (`InstrumentCode`, `InstrumentIsin`, `TotalShares`, `TotalSharesObservedAt`)
- Code: `QuarterlyFinancialReportsQueryUseCase`, `QuarterlyFinancialReportsNormalizer`, `RenderQuarterly`
  (`FinancialStatementTableServices.cs`), `quarterly-financial-table.tsx`
- Related: OQ-283 (open), OQ-284 and OQ-285 (answered)
- `quarterly-financial-table-image.ts`, `quarterly-report-mobile.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user reading the quarterly report,
I want EPS to be calculated on the company's current share count when the latest statement still shows an older, smaller one,
so that EPS is not overstated after a capital increase.

## Business Context

The report puts every quarter's EPS on the share count of the newest statement (item 153). The statement can lag a capital
increase. A newest statement without a usable item 153 leaves every EPS cell empty.

## Scope

- Share basis rule of design section 3, behind a switch that is off by default.
- Reader of the stored market share count for the resolved company.
- A note stating the basis, the capital and the statement's own share count, in the text answer, the web and mobile table and the
  shared table picture.
- Configuration of the nominal value per share.
- A read-only coverage query for the owner.

## Out Of Scope

- CyclicalWaves chat mode; money rows; weighted-average shares; a capital row; capital history.
- P/E, market capitalization (OQ-100), other reports.
- Detecting an approved but unregistered capital increase from announcements.
- A note in the symbol snapshot.

## Functional Requirements

1. `market` = `floor(TotalShares / 1000)` thousand shares. `statement` = the verified item 153 of the newest selected report.
2. The market value is the shared basis when the switch is on, the request has no `EndingPeriod`, `market` ≥ 1, the newest selected
   period has a report, and either `statement` is missing, unverified or not positive, or `market` > `statement`.
3. In every other case the output is identical to today's.
4. When the market basis is used, every column's row 153 shows it and every column's EPS is
   `standalone net profit × 1000 / market`, rounded to a whole Rial away from zero. EPS numerator validations still apply per column.
5. The reader takes the resolved company's `InstrumentCode` and `SymbolIsin` and selects `TradingInstruments` rows with that
   instrument code (and that ISIN when both sides have one). No code, no match, no value, or two different values give no result.
6. The reader waits at most 2 seconds. A timeout or error gives no result and a warning; the report is produced on the statement basis.
7. The evidence of EPS and share cells records the market basis (method, basis type, reconciliation, normalization policy), the market
   share count, its observation time and the capital. Statement values stay in the raw fields.
8. When the market basis is used, the result carries one Persian note starting with «مبنای EPS مقایسه‌ای:», for example:
   «مبنای EPS مقایسه‌ای: تعداد سهام بازار (TSETMC) ۶۰٬۰۰۰٬۰۰۰ هزار سهم، معادل سرمایهٔ ۶۰٬۰۰۰٬۰۰۰ میلیون ریال با ارزش اسمی
   ۱٬۰۰۰ ریال برای هر سهم. گزارش آخر: ۴۷٬۶۱۶٬۳۴۳ هزار سهم.» When the statement has no usable count, the last sentence is
   «گزارش آخر تعداد سهام معتبر ندارد.»
9. Capital (million IRR) = `market × 1000 × nominal value / 1,000,000`. The nominal value affects nothing else.
10. The text answer shows the note, and its per-quarter basis lines name the market share count instead of the reference report's.
11. The web and mobile table show the note as an always visible line under the table, not inside the collapsed notes, and the shared
    table picture draws it in full (OQ-285). This holds for answers rendered from the typed result and from the answer text.
12. One information log line each time the market basis is applied: symbol, statement value, market value, observation time.
13. Settings: `QuarterlyFinancialReports:MarketShareBasis:Enabled` (default `false`),
    `QuarterlyFinancialReports:ShareNominalValueRials` (default `1000`; a value of zero or less stops start-up). With the switch off
    no read is made.

## Data / Schema

Read only. No table, column, index or migration.

## API (if any)

No new route. The quarterly result gains optional fields (`shareBasisNoteFa`; market fields in `comparableEvidence`). Existing
fields keep their meaning, except that `shareBasisThousand` can now come from the market.

## AI Query Path (if any)

No new capability, route or tool. Existing V2 routes that use the quarterly use case receive the new basis.

## UI (if any)

`quarterly-financial-table.tsx` (web), the mobile answer, which shares the model, and the shared picture. Persian digits as in other notes.

## Non-Functional Requirements

One extra bounded read per report, only with the switch on. No write. No secret. Cancellation by the caller still propagates.

## Acceptance Criteria

- [x] AC-01: with the switch off, existing Feature 144 tests pass unchanged and no share count is read.
- [x] AC-02: a larger market value becomes the basis of every column; money rows are unchanged; for the Feature 144 fixture the
  FY1404 Q4 EPS is 79 on a market value of 60,000,000 (99 on the statement's 47,616,343).
- [x] AC-03: an equal or smaller market value, an `EndingPeriod`, a missing value or `market` < 1 give today's output.
- [~] AC-04: a newest report without a usable item 153 is calculated on the market value; a newest period without a report stays
  unavailable.
- [x] AC-05: the main instrument is chosen and a rights instrument ignored; no match and disagreeing rows give no result; a failing
  or slow read keeps the statement basis and the report is still returned.
- [x] AC-06: the note and capital text are as in requirements 8 and 9; there is no note on the statement basis; changing the nominal
  value changes the capital only.
- [x] AC-07: the note is visible without expanding anything in the text answer, the web and mobile table (general and banking) and
  the shared picture, once; a report without it looks and draws as today.
- [x] AC-08: start-up fails for a nominal value of zero or less.
- [x] AC-09 (owner, production): the coverage query reports how many companies have a share count and lists those where the market
  value would apply. Run on 2026-12-02: the market count applies to 72 companies; the largest ratios شصفها 51, سصفها 21.3,
  رپويا 14, تپسي 8.1, درپاد 6.
- [ ] AC-10 (owner, production, switch on): three companies read correctly, among them one with a recent capital increase. On
  2026-12-02 the owner confirmed that the stored share counts of the five companies above equal the source's page; the quarterly
  report itself is not yet checked.

## Assumptions

- The nominal value is 1000 IRR for every company in this report (owner).
- A smaller TSETMC count means TSETMC lags; a capital decrease waits for the next statement (OQ-284).
- OQ-283: the time TSETMC changes the count is unknown; an approved but unregistered increase may not be covered.
- `TotalSharesObservedAt` is when the present value was first seen, not the last read.
