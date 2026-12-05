# User Story: Accurate Instrument Identity and Position Movements in Fund Portfolio Reports

## Feature Folder

`179-fund-portfolio-answers/changes/portfolio-accuracy` (BUG-107)

## Layers / Area

Layers: backend | database (data correction, no schema change) | frontend
Area: FinancialData · AI · Administration

## Priority

P1

## Complexity

L

## Depends On

179-fund-portfolio-answers; changes `security-name-matching` (BUG-092), `unresolved-names` (BUG-095),
`unresolved-backfill` (branch `claude/project-thread-0rz19m`: `FundSecurityNameRules.Clean`, `FundSecurityResolver`).

## References

- [design-proposal.md](design-proposal.md) (approved at Gate A, 2026-12-05; OQ-362–OQ-367)
- Golden dataset: official workbook «پرتو ابتکار هدف», month ending 1405/08/30 (Codal), committed as test fixture
- Domain: `src/backend/FinancialCopilot.Domain/Financial/FundPortfolio/FundMonthlyPortfolioRules.cs`, `FundEquityDomain.cs`
- Application: `MonthlyImport/FundSecurityMatchIndex.cs`, `GetFundPortfolioCardUseCase.cs` (`FundPortfolioCardBuilder`),
  `FundPortfolioCardContracts.cs`, `FundPortfolioTextComposer.cs`, `FundMonthlyDisclosureContracts.cs`
- Infrastructure: `MonthlyDisclosure/MonthlyDisclosureWorkbookReader.cs`, `EfCoreFundPortfolioImportStore.cs`,
  `EfCoreFundPortfolioCardStore.cs`; `FinancialProviderDbContext` (`FundEquityPeriodActivities`,
  `FundEquityPositionSnapshots`, `FundPortfolioWorkbookFiles`, `FundPortfolioOperationAudits`)
- Frontend: `lib/format/fund-portfolio.ts`, `lib/chat/fund-portfolio.ts`, `components/app/fund-portfolio-card.tsx`,
  `components/app/fund-portfolio-changes.tsx`, `components/admin/fund-portfolio-admin-page.tsx`
- OQ-309 (amount wording), OQ-310 (zero-cost purchase = capital increase; partly paid link)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user asking about a fund's monthly portfolio (web, Telegram, API),
I want each instrument, each quantity change and each trade reported as the fund's official report states it,
so that I can trust and audit what the fund manager actually did.

## Business Context

A line-by-line reconciliation of the Ebtekar Aban 1405 card against the official workbook found merged instruments,
corporate actions shown as buying, hidden round trips, wrong concentration and «۰» values. The card is the only
fund-portfolio answer in every channel, so the fix belongs in the backend computation that all channels read.

## Scope

- Rights vs share identity in import, card and stored history; issuer-level grouping only where explicitly named.
- Capital-increase column ingestion; movement decomposition (trade / corporate action / transfer / unexplained).
- In-period round trips («معاملات بسته‌شده طی دوره»).
- Instrument-level and issuer-level concentration.
- Identifier transfer (retired symbol) only on evidence.
- Adaptive amounts and «کمتر از ۰٫۱٪» in card and text; «سهام و حق تقدم» label.
- Reprocess of stored reports (dry-run, apply, audit, idempotent).

## Out Of Scope

- The 100-series analytics (features 105–108) that read the same tables; they are not on the chat path (→ backlog).
- Catalog changes (adding missing rights rows); fuzzy matching.
- Rewriting the text of chat messages already sent.

## Functional Requirements

1. **Kinds.** A name with a rights marker (`FundSecurityNameRules.Clean(name).IsRights`: «ح.», «حق تقدم», «(تقدم)»,
   «(حق تقدم)») is `PreemptiveRight`.
2. **Identity.** Live import and reprocess resolve names with `FundSecurityResolver`: a rights line maps only to the
   rights row (base symbol + «ح»); a retired-symbol line is never matched by name. Unmatched lines stay separate under
   their own name and kind (OQ-363). The base-name fallback never applies to these names.
3. **Grouping.** The card groups lines by instrument and kind; lines of different kinds are never added together; such a
   collision is a Data-Quality item.
4. **Capital increase.** The reader reads a column labelled «افزایش سرمایه» (also «سهام جایزه», «تجزیه») as
   `CapitalIncreaseQuantity`; reconciliation is begin + capital increase + purchased − sold = end. A zero-cost purchase
   stays a capital increase (OQ-310). Stored in `FundEquityPeriodActivities.KnownCorporateActionAdjustment`.
5. **Movement.** `FundPositionMovement` gives end state (`NewEntry`, `FullExit`, `Increase`, `Decrease`, `Unchanged`,
   `ClosedWithinPeriod`, `NotHeld`), a set of events (`Purchase`, `Sale`, `CapitalIncrease`, `IdentifierTransferIn`,
   `IdentifierTransferOut`, `UnexplainedDifference`), a cause (`Trading`, `CorporateAction`, `Mixed`, `Transfer`,
   `Unknown`), `TotalChangePercent`, `TradeChangePercent` and `UnexplainedQuantity`. A non-zero unexplained quantity
   gives cause `Unknown` and a Data-Quality item; no cause is invented.
6. **Round trips.** Lines with begin = end = 0 and any trade form `ClosedWithinPeriod {count, purchases, sales, items}`;
   they are not open positions; they stay in the month totals and in top purchases/sales; their net flow is labelled
   «خالص جریان معاملاتی», never profit.
7. **Concentration.** `InstrumentConcentration` and `IssuerConcentration` {count, topTenWeight}; weights are fractions
   of the report's total assets. Issuer key: ISIN issuer code (characters 5–8), else catalog `CompanyId`, else the line
   itself (OQ-364). `HoldingsCount`/`TopTenWeight` keep the instrument-level values.
8. **Identifier transfer.** An exiting line and an entering line are one position moved between identifiers only when
   (a) a saved identity mapping links them, or (b) the exiting line is retired-symbol, its cleaned name equals the
   entering line's name, sold = purchased quantity, the exiting line ends at 0 and the entering line begins at 0.
   Then: one holding, cause `Transfer`, both raw lines in its details; the pair's amounts stay in the month totals
   with a «شامل … جابه‌جایی نماد» note and are left out of top purchases/sales (OQ-362). Otherwise both lines stand
   alone, marked `PossibleTransfer`.
9. **Totals.** Month purchases and sales are the sums of all source lines, unchanged.
10. **Amounts.** One rule in C# (`FundAmountFormat`) and TS (`formatFundAmount`), tested against one shared fixture:
    ≥ 1 B toman → «میلیارد تومان», ≥ 1 M → «میلیون تومان», ≥ 1 K → «هزار تومان», else «تومان»; a non-zero value never
    shows «۰»; 0 < weight < 0.1% → «کمتر از ۰٫۱٪». The backend keeps full precision.
11. **Label.** The equity mix is «سهام و حق تقدم» when the report has a rights line, else «سهام» (OQ-365).
12. **Text and card.** `FundPortfolioTextComposer` and the web card show both concentrations, the round trips, and
    corporate-action and transfer wording, e.g. «رپویا — افزایش ۱۳۰۰ درصدی تعداد سهام ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره».
13. **Reprocess.** `POST /api/v1/admin/fund-portfolio-imports/reprocess` `{ apply }` (Admin): re-reads each active
    MonthlyDisclosure report from `FundPortfolioWorkbookFiles`, re-resolves, matches rows by
    `(SourceSheetId, SourceLogicalRow)` and updates only derived columns (`SecurityType`, `TradingInstrumentId`,
    `ResolutionStatus`, `KnownCorporateActionAdjustment`, reconciliation fields, `ActivityClassification`, evidence JSON
    keys, `ParserProfileVersion`). Rows whose raw values differ on re-read, and rows whose approved mapping disagrees,
    are listed, not changed. One transaction per report under an advisory lock; one audit row per apply with
    before/after per changed row; a second apply changes nothing. The admin page has «بازپردازش گزارش‌های ذخیره‌شده»
    (dry-run table, CSV, apply after confirmation). The owner reviews the production dry-run before apply.

## Data / Schema

No migration. `FundEquityPeriodActivities.KnownCorporateActionAdjustment` (existing, nullable) holds the capital-increase
quantity; `SourceEvidenceJson` gains `capitalIncrease`, `isRights`, `isRetiredSymbol`, `identityRule`. Parser profile
`iran-fund-monthly-disclosure-v3`. Audit: `FundPortfolioOperationAudits` operation `StoredReportsReprocessed`.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/admin/fund-portfolio-imports/reprocess` | `{ "apply": bool }` | `{ mode, reports, rowsChanged, changes: [...], needsReview: [...] }` | Admin; 120 s timeout |
| GET | card endpoints (unchanged routes) | — | card payload + new fields | additive, old fields kept |

## AI Query Path

`FundPortfolioCapabilityExecutor` (V2, no model call) returns the card and composer text; no prompt carries numbers.
Feature 180 (`EfCoreFundHoldersQuery`) reads the corrected instrument ids.

## UI

Card: tiles «تمرکز بر اساس نماد» and «تمرکز بر اساس شرکت ناشر» with hints; block «معاملات بسته‌شده طی دوره»; chips
«افزایش سرمایه», «انتقال نماد», «علت نامشخص»; adaptive units; mix label. Admin: reprocess section next to the backfill.

## Non-Functional Requirements

Reprocess: Admin only, bounded (one report in memory at a time), cancellable, advisory lock, structured log per report
and summary; audit row; idempotent. Card computation unchanged in cost (on read, no cache).

## Acceptance Criteria

Golden dataset (Ebtekar, 1405/08/30), through reader → resolver (test catalog) → store (PostgreSQL) → card → text:

- [ ] AC-01 شگل: begin 9,121,483, end 9,121,483, value 3.548 B toman, weight 1.835%, no trade; شگلح: begin 57,000,000,
  end 47,878,517, value 13.87, weight 7.175%, −16.0%, sale 10.956 B toman — two holdings, kinds Ordinary / Rights.
- [ ] AC-02 Every open line's end quantity and value equal the workbook (34 lines).
- [ ] AC-03 رپویا: capital increase 52,871, purchase 0, sale 0, cause `CorporateAction`, total change +1300%, trade change 0%.
- [ ] AC-04 Closed within period: 5 lines, purchases 9.484, sales 9.643 B toman; not counted in open positions; included
  in month totals and rankings.
- [ ] AC-05 Instrument concentration 34 / 64.26%; issuer concentration 33 / 66.10%.
- [ ] AC-06 کاریز: one holding, cause `Transfer`, both raw lines in details, month totals unchanged; without the marker
  (test variant) two holdings marked `PossibleTransfer`.
- [ ] AC-07 Totals: assets 193.34, purchases 79.86, sales 124.04 B toman; mix 89.61 / 1.11 / 9.28%; label «سهام و حق تقدم».
- [ ] AC-08 All 46 rows reconcile; a seeded mismatch gives a Data-Quality item and cause `Unknown`.
- [ ] AC-09 آترا 4.28 M, کاریز 34.65 M, سبحان دارو 23.90 M, پویا 30.68 M toman shown in «میلیون تومان»; no non-zero «۰»;
  weights < 0.1% read «کمتر از ۰٫۱٪» — same strings in C# text and TS card (shared fixture).
- [ ] AC-10 Trade + capital increase on one line (synthetic) gives both events and cause `Mixed`.
- [ ] AC-11 Two different instruments of one issuer are never merged (synthetic, «ح.» and «(تقدم)» spellings).
- [ ] AC-12 Reprocess: dry-run writes nothing; apply corrects seeded wrong rows (rights → base share, missing capital
  increase); raw columns untouched; approved mapping not overwritten; second apply changes 0 rows; re-importing the
  same file does not double count (existing AlreadyImported path).
- [ ] AC-13 Card payload, composer text and web card agree on every figure above.
- [ ] AC-14 No fund name or symbol of the golden file appears in production code.

## Assumptions

- The rights row of an issuer is in `TradingInstruments` with symbol base + «ح» (else the line stays unresolved, OQ-363).
- Gate C for other funds runs after release on production data (OQ-366).
