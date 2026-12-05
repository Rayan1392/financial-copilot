# Design Proposal: Accurate Instrument Identity and Position Movements in Fund Portfolio Reports

Status: Gate A: Approved by Kamran on 2026-12-05 (decision card «تأیید با پیشنهادها»: Q1–Q6 as recommended, OQ-362–OQ-367)

## Feature Folder   `179-fund-portfolio-answers/changes/portfolio-accuracy`
## Layers / Area    database · backend · frontend · FinancialData · AI · Administration
## Priority         P1
## Complexity       L
## Depends On       179-fund-portfolio-answers; changes `security-name-matching` (BUG-092), `unresolved-names` (BUG-095),
                    `unresolved-backfill` (in progress, branch `claude/project-thread-0rz19m`) — shared resolver
## References       `FundMonthlyPortfolioRules.cs` (Domain), `FundSecurityMatchIndex`, `GetFundPortfolioCardUseCase` /
                    `FundPortfolioCardBuilder`, `FundPortfolioTextComposer` (Application), `MonthlyDisclosureWorkbookReader`,
                    `EfCoreFundPortfolioImportStore`, `EfCoreFundPortfolioCardStore`, `EfCoreFundHoldersQuery` (Infrastructure),
                    `src/frontend/src/lib/format/fund-portfolio.ts`, `lib/chat/fund-portfolio.ts`,
                    `components/app/fund-portfolio-card.tsx`, `fund-portfolio-changes.tsx`; OQ-309, OQ-310

## Request (owner, 2026-12-05)

A reconciliation of Sapio's card for «پرتو ابتکار هدف», Aban 1405, against the official workbook found wrong instrument
identity (شگل + شگلح merged), capital increase shown as buying (رپویا), in-month round trips not shown, wrong
concentration, a symbol change netted away (کاریز), small values shown as «۰», and the «سهام» label. Fix at the source,
for every fund, with Gate A → B → C.

## 1. Golden dataset check (official workbook = source of truth)

Every number in the request was recomputed from the workbook (sheet «سهام», 46 lines; amounts rial; weight = fraction
of total assets). **All match.** Total assets = 1,732,408,778,402 / 0.896057 = 1,933.37 B rial = **193.34 B toman**.

| Check | Workbook | Request |
|---|---|---|
| «گلتاش» begin / end / value / weight | 9,121,483 / 9,121,483 / 3.548 B toman / 1.835% | ✓ |
| «گلتاش (تقدم)» begin / end / value / weight / sold / proceeds | 57,000,000 / 47,878,517 / 13.87 / 7.175% / 9,121,483 / 10.956 | ✓ (−16.0%) |
| «پويا» begin / «افزایش سرمایه» column / buy / sell / end | 4,067 / **52,871** / 0 / 0 / 56,938 | ✓ |
| Round trips (begin = end = 0) | بانک تجارت, حفاری شمال, سنگ آهن گهرزمین, نفت بهران, گل گهر: buy 9.484, sell 9.643 B toman | ✓ |
| Open instruments at month end / top-10 weight | **34 / 64.26%** | ✓ |
| Same, issuer level (شگل+شگلح one issuer) | **33 / 66.10%** | = Sapio's current numbers |
| کاریز rows | «بيمه زندگي كاريزما(نمادقدیمی حذف شده)» 13,647 → sold 13,647 → 0; «بيمه زندگي كاريزما» 0 → bought 13,647 at cost 354,391,838 (= the old row's cost basis) | ✓ |
| Small values | آترا 4.28 M, کاریز 34.65 M, سبحان دارو 23.90 M, پویا 30.68 M toman | ✓ |
| Month buy / sell (sum of all lines) | 79.86 / 124.04 B toman | ✓ |
| Mix: equity / deposits / other | 89.61% / 1.11% / 9.28% | ✓ |
| Row reconciliation `begin + capInc + buy − sell = end` | holds for all 46 lines **only when the capital-increase column is read** | — |

Note: Sapio's current 33 / 66.1% are exactly the issuer-level numbers — the card is unknowingly computing issuer
concentration because two instruments share one key.

## 2. Root causes

| # | Symptom | Layer | Root cause |
|---|---|---|---|
| 1 | شگلح merged into شگل | **Instrument Mapping** | `FundSecurityMatchIndex.MatchOne` (Application): «گلتاش (تقدم)» → the parenthesized word «تقدم» is not a symbol → full name has no candidate → falls back to `FundSecurityName.BaseName` = «گلتاش» → the share row of شگل. The base-name fallback discards a qualifier that changes identity. |
| 1b | Rights line typed as ordinary share | **Normalization** | `FundInstrumentKindRule.Classify` knows only «ح.» / «ح » / «حق تقدم»; «(تقدم)» → `OrdinaryEquity`. |
| 1c | Two lines summed | **Aggregation** | `FundPortfolioCardBuilder.Build` groups by `TradingInstrumentId` — correct key, wrong input (1). No guard against summing lines of different kinds. |
| 2 | رپویا +1300% "increase" | **Ingestion** | `MonthlyDisclosureWorkbookReader.ReadHoldings` maps only «تعداد/بهای تمام/ارزش/مبلغ فروش/قیمت/درصد» labels; the «افزایش سرمایه» column is dropped. The row is stored with a reconciliation difference (`ROW_NOT_RECONCILED` warning, `ActivityClassification = Unreconciled`). |
| 2b | Cause not shown | **Business Logic** | `FundHoldingChange.Classify(begin, end)` decides from two numbers only; OQ-310's zero-cost rule is the only corporate-action signal. |
| 3 | Round trips invisible | **Business Logic / Presentation** | `Classify(0,0)` = `NotHeld`; the card counts and lists only the five change kinds. The lines are in the totals and in top purchases/sales, but nowhere as a group. |
| 4 | 33 / 66.1% | **Aggregation** | Consequence of 1; there is one concentration figure and no issuer notion. |
| 5 | کاریز netted to "unchanged" | **Instrument Mapping + Aggregation** | «(نمادقدیمی حذف شده)» is dropped by the base-name fallback, both lines get the same instrument and are summed: begin 13,647 = end 13,647, with a 35 M purchase and sale attached to an "unchanged" holding. No evidence was weighed. |
| 6 | Single exclusive enum | **Business Logic** | `FundHoldingChangeKind` (one value per holding); no event list, no quantity decomposition. |
| 7 | «۰ میلیارد تومان» | **Presentation** | `billionToman` (TS) and `FundPortfolioTextComposer.BillionToman` (C#) always use billion toman with ≤1 decimal; the card hard-codes the unit. Two formatters, same rule duplicated. |
| 8 | «سهام» | **Presentation** | Fixed label in `fund-portfolio-card.tsx` (`MIX` table); the equity weight already includes rights. |

Historical data: every stored MonthlyDisclosure report carries 1, 1b, 2 and 5 in `FundEquityPositionSnapshots` /
`FundEquityPeriodActivities` (instrument, kind, reconciliation). Raw names, quantities and amounts are correct. The
original workbook bytes are kept in `FundPortfolioWorkbookFiles`, so every report can be re-read.

AI: the fund card is deterministic (`FundPortfolioCapabilityExecutor` makes no model call), so no prompt holds numbers
or identity — the fix lives entirely in the backend. Feature 180 (`EfCoreFundHoldersQuery`, "which funds hold X") reads the
same instrument ids and inherits fix 1 (a rights line will no longer be reported as holding the base share).

## 3. Proposed design

### 3.1 Domain (`FundMonthlyPortfolioRules.cs`) — one owner for each rule

1. **Source qualifiers.** `FundSecurityName.Qualifiers(name)` → set of `Rights` («تقدم», «حق تقدم», «ح.» prefix),
   `RetiredSymbol` («نماد قدیمی», «نمادقدیمی», «حذف شده»), `PartlyPaid` («تادیه»), and the backfill thread's cleanup words
   («خروج», «ورود», «واحد عادی»…). `FundInstrumentKindRule` uses `Rights` → `PreemptiveRight`.
2. **Identity-changing qualifiers block the base-name fallback.** A `Rights` or `RetiredSymbol` name never takes the
   name of a different instrument: rights resolve only to the rights row (base symbol + «ح», ISIN «IRR…»), retired
   names only through a parenthesized symbol or a saved mapping; otherwise the line stays unresolved **under its own
   name and kind** (never folded into the base share).
3. **`FundPositionMovement`** (value object, replaces the single enum as the card's source of truth):
   - inputs: begin, end, purchased, sold, `CorporateActionQuantity` (capital-increase column, plus a zero-cost purchase per
     OQ-310), `TransferQuantity` (only when §3.4 evidence exists);
   - `NetPosition`: `NewEntry | FullExit | Increase | Decrease | Unchanged | ClosedWithinPeriod | NotHeld` (end state only);
   - `Events`: a set — `Purchase`, `Sale`, `CapitalIncrease`, `IdentifierTransferIn/Out`, `UnexplainedDifference`;
   - `Cause` of the net change: `Trading | CorporateAction | Mixed | Transfer | Unknown`;
   - `TotalChangePercent` = (end − begin)/begin; `TradeChangePercent` = (purchased − sold)/begin (null when begin = 0);
   - `UnexplainedQuantity` = end − (begin + purchased − sold + corporate + transfer). Non-zero → `Unknown` cause,
     Data-Quality warning, no invented cause.
   `FundHoldingChange.Classify` stays for the end-state only; the reader, the store and the card all call the new type.
4. **Issuer key** (`FundIssuerKey`): the issuer code of the ISIN (characters 5–8, same for IRO1/IRO3/IRR1 lines of one
   company — «GOLG» for شگل and شگلح), else the catalog `CompanyId`, else the instrument itself (no grouping).

### 3.2 Ingestion and persistence

- Reader: a column whose label contains «افزایش سرمایه» (also «سهام جایزه», «تجزیه») is read as
  `CapitalIncreaseQuantity` into `FundDisclosureLine`; reconciliation includes it. Profile → `iran-fund-monthly-disclosure-v3`.
- **No schema migration.** `FundEquityPeriodActivities.KnownCorporateActionAdjustment` (nullable, already in the table,
  unused by the monthly import) stores the capital-increase quantity. `SourceEvidenceJson` gains `capitalIncrease`
  (raw cell), `qualifiers`, and `identityRule` (which resolver rule set the instrument) for audit.
- Raw names, quantities and amounts are written as read, as today.

### 3.3 Card computation (Application, `FundPortfolioCardBuilder`) — the one place all channels read

- Lines are grouped by instrument **and kind**; two kinds under one instrument → not merged + Data-Quality warning.
- New payload fields (existing fields kept so old clients keep working):
  - `InstrumentConcentration {count, topTenWeight}` and `IssuerConcentration {count, topTenWeight}`; denominator =
    **total assets of the report** (as the workbook). `HoldingsCount`/`TopTenWeight` = the instrument-level values.
  - `ClosedWithinPeriod {count, purchases, sales, items[]}` — not counted as open positions; included in month totals
    and in top purchases/sales; the net flow is labelled «خالص جریان معاملاتی», never «سود».
  - per holding: `capitalIncreaseQuantity`, `tradeChangePercent`, `events[]`, `cause`, `unexplainedQuantity`,
    `transfer {fromName, evidence}`.
  - `Counts` gains `CorporateActionOnly`, `ClosedWithinPeriod`, `Transfers`, `Unclear`.
  - `DataQuality[] {name, code, difference}`; `Mix.EquityIncludesRights`.
- Month purchases / sales remain the sum of all source lines (regression guard: 79.86 / 124.04).

### 3.4 Symbol / identifier change (کاریز)

Two lines are treated as one position moved between identifiers **only with evidence**:
(a) a saved Instrument Identity Mapping (admin, old → new), or (b) a `RetiredSymbol` qualifier on the exiting line whose
base name equals the entering line's name, **and** sold quantity = purchased quantity, **and** the exiting line ends at 0
and the entering line begins at 0. Equal quantities or similar names alone are not enough. With evidence: one holding,
`Cause = Transfer`, both raw lines kept and shown in details, the pair's buy/sell excluded from the trade rankings
(see Q1 for the totals). Without evidence: two separate holdings (exit + entry) flagged `PossibleTransfer` (unclear),
nothing netted.

### 3.5 Presentation — one formatter per language, one rule set

- Adaptive amount: ≥ 1 B toman → «میلیارد تومان»; ≥ 1 M → «میلیون تومان»; ≥ 1 K → «هزار تومان»; else «تومان». A
  non-zero value never prints as «۰». Weight 0 < w < 0.1% → «کمتر از ۰٫۱٪». Rounding only here; backend keeps full precision.
- C# `FundAmountFormat` (text/Telegram) and TS `formatFundAmount` (card) are tested against **one shared fixture file**
  of cases so they cannot drift. The card takes the unit from the formatter (no hard-coded «میلیارد تومان»).
- Label «سهام و حق تقدم» when the report has a rights line (Q4). Fund units / fixed income / options / commodity
  certificates keep their section-based kind.
- Card UI: two concentration tiles («تمرکز بر اساس نماد» / «تمرکز بر اساس شرکت ناشر», with a one-line hint), a
  «معاملات بسته‌شده طی دوره» block, cause chips («افزایش سرمایه», «انتقال نماد», «علت نامشخص») and the split
  «… ناشی از افزایش سرمایه؛ بدون خرید و فروش» wording, e.g. «رپویا — افزایش ۱۳۰۰ درصدی تعداد سهام ناشی از افزایش سرمایه؛ بدون خرید و فروش طی دوره».
- `FundPortfolioTextComposer` (chat text and Telegram) uses the same payload: closed trades line, both concentrations,
  corporate actions.

### 3.6 Historical correction (reprocess stored reports)

`ReprocessMonthlyDisclosureReportsUseCase` (admin, **dry-run first**, then apply after the owner's OK):
1. For each active MonthlyDisclosure report: load the stored workbook bytes, re-read with the v3 reader, re-resolve with
   the shared resolver.
2. Match rows by `(SourceSheetId, SourceLogicalRow)`; if re-read raw name/quantities/amounts differ from the stored row,
   **do not touch it** — list it for review.
3. Update in place only derived columns: `SecurityType`, `TradingInstrumentId` + `ResolutionStatus` (when the old value
   came from a now-forbidden rule, or was null), `KnownCorporateActionAdjustment`, reconciliation fields,
   `ActivityClassification`, `SourceEvidenceJson` (adds the fields; keeps the old ones), `ParserProfileVersion`.
4. An admin-approved saved mapping is never overwritten; a conflict is listed.
5. One transaction per report under an advisory lock; one `FundPortfolioOperationAudits` row per run with
   before/after per changed row; second run changes nothing (idempotent, tested). Then `FundsChanged()`.
The card is computed on read (no card cache), so the next question gets the corrected card. Earlier chat messages keep
their stored text (history is not rewritten).

Placed in the same admin section as the backfill («تطبیق اقلام بی‌نماد»), as a second action
«بازپردازش گزارش‌های ذخیره‌شده», with its own dry-run table and CSV.

### 3.7 Coordination with `unresolved-backfill`

That change introduces `FundSecurityResolver` (rules b–f) and only fills **null** instruments. Its rule c uses
`FundSecurityMatchIndex` with the base-name fallback, which would map «گلتاش (تقدم)» to شگل and the retired کاریز line to
کاریز. Agreement needed (message sent to that thread): qualifiers (§3.1-1) live in Domain; rights (including «(تقدم)»)
go only to rule f (base symbol + «ح»); `RetiredSymbol` names never use rule c. This change then adds the correction of
**non-null** wrong instruments (§3.6), which the backfill deliberately does not do. Merge order: backfill first, this
change rebased on it.

**Agreed with that thread (2026-12-05):** it adds Domain `FundSecurityNameRules.Clean(name)` → `FundCleanName(Name,
IsRights, IsRetiredSymbol)` (file `FundSecurityNameCleanup.cs`; rights markers «ح.», «حق تقدم», «(تقدم)», «(حق تقدم)»;
retired marker «نماد قدیمی»/«نمادقدیمی»/«حذف شده» in parentheses) and Application `FundSecurityResolver.Resolve(name, kind?)`
(rights → symbol+«ح» only, else needs review «rights-row-missing»; retired → needs review «retired-symbol», never matched).
This change reuses those instead of a separate `Qualifiers` helper (§3.1-1 becomes: `FundInstrumentKindRule` uses
`Clean(name).IsRights`; `PartlyPaid` stays with the existing OQ-310 rule), and the live import and the reprocess (§3.6)
call the same resolver.

## 4. Tests

Golden dataset: the Ebtekar workbook as `tests/…/Fixtures/FundPortfolio/ebtekar-1405-08.xlsx` (public Codal report).
- Unit (Domain/Application): qualifier parsing; «(تقدم)» → rights kind; rights never resolve to the base share; retired
  names skip base-name fallback; `FundPositionMovement` for: capital increase only (رپویا), trade + capital increase
  together, round trip, transfer with and without evidence, unexplained difference → warning; issuer key; both
  concentrations; adaptive formatter (shared fixture, C# and TS).
- Golden end-to-end (reader → resolver with a test catalog → store (PostgreSQL) → card → text): per-instrument end
  quantity and value, شگل/شگلح separate, 34 / 64.26%, issuer 33 / 66.10%, closed 5 / 9.48 / 9.64, totals 193.34 /
  79.86 / 124.04, mix 89.61 / 1.11 / 9.28, all 46 rows reconcile, card payload and text agree.
- Reprocess: dry-run writes nothing; apply fixes a seeded wrong row; second apply changes nothing; raw columns untouched;
  approved mapping not overwritten.
- Frontend (vitest): formatter, closed-trades block, cause chips, concentration tiles, label.

## 5. Acceptance criteria (Gate C table will show official / before / after / residual / pass)

Every row of §1 matches within rounding of the display; no non-zero value prints as «۰»; no fund-specific code or
symbol list; reprocessing is idempotent and audited.

## 6. Risks

- Rights instrument missing from the catalog → the line stays unresolved (separate, correct kind) and appears in the
  «بی‌نماد» list (Q2).
- Feature 180 answers change for issuers with rights lines (more correct, but visible).
- Reprocess on production can only be dry-run by the owner from the admin page (cloud cannot reach production);
  Gate C for other funds therefore happens after release (Q5).
- Other workbook templates may name the capital-increase column differently; unknown labels raise a layout warning
  rather than being guessed.

## 7. Open questions (Gate A)

- **Q1.** Transfer pair (کاریز): keep its buy/sell inside the month totals (they are in the official totals) and show
  «شامل X جابه‌جایی نماد», or exclude them? *Recommendation: keep (totals = official), exclude only from rankings.*
- **Q2.** Rights line whose «…ح» row is not in the catalog: keep it separate and unresolved (recommended) — never fall back
  to the base share.
- **Q3.** Issuer key: ISIN issuer code, then CompanyId (recommended).
- **Q4.** «سهام و حق تقدم» only when the report has a rights line (recommended) or always.
- **Q5.** Gate C for ≥ 3 other funds: after release from production (owner runs the dry-run; I read the cards through the
  linked browser) — recommended; or the owner sends three more workbooks now for local golden tests.
- **Q6.** Commit the Ebtekar workbook to the repository as the golden fixture (public Codal data) — recommended.

## 8. Delivery (after Gate B)

PR 1 (backend): Domain rules, reader, resolver qualifiers, card payload, text, reprocess + admin API, tests.
PR 2 (frontend): formatter, card blocks, admin reprocess section, tests. Release per `docs/release/release-process.md`.
