# Design Proposal: Match Stored Fund Lines That Still Have No Symbol

Status: Gate A: Approved by Kamran on 2026-12-05 (Q1–Q4 as recommended)

## Feature Folder   `179-fund-portfolio-answers/changes/unresolved-backfill`
## Layers / Area    backend · frontend · FinancialData · Administration
## Priority         P1
## Complexity       M
## Depends On       179-fund-portfolio-answers and its changes `security-name-matching` (BUG-092), `unresolved-names` (BUG-095)
## References       `specs/179-fund-portfolio-answers/user-story.md` (requirements 10, 11); `changes/unresolved-names/user-story.md`;
                    `FundSecurityName` (Domain, `FundMonthlyPortfolioRules.cs`); `FundSecurityMatchIndex`, `FundLineResolution`
                    (Application); `EfCoreFundSecurityCatalog`, `EfCoreFundPortfolioImportStore` (Infrastructure);
                    `FinancialProviderDbContext` (`FundEquityPositionSnapshots`, `FundEquityPeriodActivities`,
                    `FundPortfolioGovernedMappings`, `InvestmentFunds`), `FinancialIngestionDbContext` (`TradingInstruments`, `Companies`)

## Request (owner, 2026-12-05)

Many lines of reports already stored are still «بی‌نماد» on `/admin/fund-portfolio` although their symbol is in our
database: fund units («صندوق اهرمی موج-واحدهای عادی» while fund «موج» is registered with a `TradingInstrumentId`), and
names that differ only in writing (Arabic «ي/ك», ZWNJ, «(خروج)», «(ورود)», «-واحدهای عادی», «ح.» rights prefix, a symbol in
parentheses). The owner asked for an idempotent backfill with a dry-run, the same cleanup and fund-unit rules in the live
preview, a downloadable report, tests, and the production dry-run result before the real run.

## Discovery

1. **Most stored rows predate today's matcher.** `FundSecurityName.Normalize` already folds «ي/ك», ZWNJ and spaces, and
   BUG-092/095 added compact keys, base names and parenthesized symbols. Rows are matched only once, at confirm, and
   never again, so every report imported before v1.48.1/v1.50 keeps the result of the older rules.
2. **A saved mapping does not fix stored rows.** When the admin maps a name in a later import, the mapping is saved, but
   the rows of earlier reports keep `TradingInstrumentId = null`. Readers (card, Feature 180, admin counts) consult the
   mappings at read time, so this is a second reason rows stay null in the table.
3. **Two tables carry the instrument.** `FundEquityPositionSnapshots` (two rows per line, beginning/ending, with
   `ResolutionStatus`) and `FundEquityPeriodActivities` (one row per line, no status). The admin «بی‌نماد» count is read
   from `FundEquityPeriodActivities` (`UnresolvedCountsAsync`). Both must be updated.
4. **No cleanup of suffixes.** «(خروج)», «(ورود)», «-واحدهای عادی», «-واحد ممتاز» are kept in the normalized name; the
   parenthesized-symbol rule even reads «خروج» as a would-be symbol.
5. **Fund units are never matched to `InvestmentFunds`.** The preview matches fund units only against catalog rows by
   name; the catalog name of a fund unit rarely equals the report's wording.
6. **Rights rows.** In the catalog a rights row has symbol «<base>ح» and is linked to a company named «ح. …» (BUG-095
   discovery 6). Stripping «ح.» and then matching by name would hit the *base share*: a rights line must never take the
   rule for ordinary names.
7. **Bonds** are written with a series number and a maturity date («مرابحه عام دولت ۱۲۰-ش.خ ۰۴۱۱۱۸»); the catalog spells
   them differently; only the numbers are reliable.
8. **The cloud session cannot reach production** (database or API). The dry-run has to run inside production: from the
   admin page after release.

## Proposed Design

### One resolver for the import and the backfill (Application, pure)

`FundSecurityResolver` (new, Application) decides one normalized name and returns `(Rule, Instrument?, Candidates, Reason)`.
The live import (`FundLineResolution`) and the backfill both call it, so the two never disagree.

Name cleanup is Domain knowledge: `FundSecurityName.Clean(name)` → `(CleanName, IsRights)`:
`Normalize`, then remove «(خروج)», «(ورود)», a trailing «-واحد عادی/واحدهای عادی/واحد ممتاز/واحدهای ممتاز» (with or
without the dash), and a leading «ح.» / «ح .» (sets `IsRights`).

Rules, in this order. A name goes through only the rules of its kind; the first rule that finds **any** candidate
decides, and it matches only when its candidates are **one** security; otherwise the name is «نیاز به بررسی» and is not
handed to a looser rule:

| # | Rule (report label) | Applies to | Match |
|---|---|---|---|
| 0 | `saved-mapping` | every name (backfill only) | an approved mapping of the name (or its base name) with a `TradingInstrumentId` |
| b | `parenthesized-symbol` | every name | a word in parentheses of the cleaned name equals a catalog symbol exactly |
| c | `exact-name` | not rights, not bonds | today's `FundSecurityMatchIndex` on the cleaned name (normalized name, compact key, base name, inactive share rows) |
| d | `fund-unit` | name starts with «صندوق», contains «واحد», or the line is a fund unit | `InvestmentFunds` (active, MonthlyDisclosure): cleaned name (with and without «صندوق») equals `FundName`, `OfficialName` or an alias, **or** a word of the name equals `FundSymbol`; the fund must have a `TradingInstrumentId` |
| e | `bond-numbers` | name contains مرابحه, اجاره, صکوک, اسناد خزانه, گواهی اعتبار مولد (or the line is fixed income) | catalog rows of the same kind word whose name or symbol contains **every** number of the report name |
| f | `rights` | «ح.» prefix (or the line is a rights line) | the base name resolves by rules b/c to one share; the row whose symbol is that symbol + «ح» |
| g | `needs-review` | everything else | nothing is changed; the report lists the candidates |

Number comparison (rule e): digits of both sides as ASCII; a date written «1404/11/18» or «14041118» also counts as
«041118» (the catalog's YYMMDD form). See Q4.

### Backfill use case (Application) and store (Infrastructure)

`BackfillFundSecuritySymbolsUseCase.ExecuteAsync(apply, actorId, correlationId)`:

1. Read the work list (`IFundSymbolBackfillStore`): distinct normalized names of MonthlyDisclosure rows in
   `FundEquityPositionSnapshots`/`FundEquityPeriodActivities` with `TradingInstrumentId IS NULL` or
   `ResolutionStatus = Unresolved`, with row counts and line kind; plus mappings whose `ResolutionJson.TradingInstrumentId`
   is null and are not `NoListedSymbol` (including linked-name mappings, Q2).
2. Skip names whose mapping is `NoListedSymbol = true`.
3. Resolve each name with `FundSecurityResolver`.
4. Dry-run: return the report. Apply: in **one transaction**, under a Postgres advisory transaction lock (so two runs, or a
   double click, cannot interleave):
   - `UPDATE … SET TradingInstrumentId = @id, ResolutionStatus = Resolved WHERE NormalizedSecurityName = @name AND
     TradingInstrumentId IS NULL` on both tables, all reports and months (a value already set is never overwritten);
   - upsert the `SecurityNameMapping` row (`RawValue` = name): `TradingInstrumentId`, `Symbol` in `ResolutionJson`
     (a `LinkedName` is kept), `IsApproved = true`, `ResolvedByActorId = "backfill"`, `ResolvedAtUtc = now`; a mapping
     that already has an instrument is left as it is;
   - one `FundPortfolioOperationAudits` row (`SymbolBackfillApplied`, counts per rule).
   Then `IFundPortfolioChangeNotifier.FundsChanged()`.
5. Every run writes a structured log line per matched name and a summary line (counts per rule, needs-review count,
   duration).

Idempotency: a second run finds no null rows for matched names and no mapping without an instrument for them, so it
changes nothing (tested).

### API and admin page

- `POST /api/v1/admin/fund-portfolio-imports/symbol-backfill` body `{ "apply": false }` → JSON report
  `{ mode, rules: {rule: count}, matched: [{name, rule, symbol, rowsUpdated}], needsReview: [{name, reason, candidates, rows}] }`.
  Admin role only, like the other import endpoints. A request timeout of 120 s; the run is in-memory except the writes.
- `/admin/fund-portfolio`: a section «تطبیق اقلام بی‌نماد» with «اجرای آزمایشی» (dry-run), a table of the result, «دانلود
  CSV», and «اعمال تطبیق‌ها» (enabled only after a dry-run, with a confirmation step on the page). CSV columns:
  `نام, قاعده, نماد, تعداد ردیف, نامزدها, دلیل` (UTF-8 with BOM, so Excel shows Persian). The CSV is built from the
  JSON report in a pure frontend function (tested).

### Live import

`FundLineResolution.ResolveAsync`: saved mapping → `FundSecurityResolver` (rules b–f) → unresolved. The preview therefore
matches «صندوق اهرمی موج-واحدهای عادی», «فولاد کاویان (فوکا)», «ح. فولاد مبارکه» and bonds with matching numbers without a
manual choice. Lines it still cannot decide stay in the «بی‌نماد» list as today.

## Production dry-run and the real run

After the change is merged and released, the dry-run runs from the admin page (read only). The owner downloads the CSV
and sends it here (or I read the page through the owner's linked browser, if allowed). I post counts per rule and the
needs-review list, and wait for the owner's OK before «اعمال تطبیق‌ها» is pressed.

## Out Of Scope

- Changing the TradingInstruments catalog, fuzzy/similarity matching, or matching deposits.
- Feature 180/card read paths (they already prefer the stored instrument, then mappings).
- Commodity lines («شمش», «گواهی سپرده») — left as they are unless a saved mapping says otherwise.

## Risks

- A wrong match spreads to every month. Mitigation: exactly-one-security rule, kind routing (rights never use the name
  rule), dry-run reviewed by the owner before apply, `ResolvedByActorId = "backfill"` so every backfilled mapping can be
  found and reverted.
- Live preview matches more names: a match that was a manual choice before is now automatic. Same mitigation; the
  preview still shows matched symbols on the card.
- Bond names in the catalog may not carry the date in a form the number rule can see; those stay «نیاز به بررسی».

## Open Questions (for Gate A)

- **Q1.** Fund units of funds that are *not* registered in `InvestmentFunds` (another ETF the fund holds): also match a word
  of the name to a catalog fund-unit row (ISIN «IRT…») with that exact symbol? *Recommendation: yes, as part of rule d, still
  exactly one candidate.*
- **Q2.** Linked-name mappings (a «۵۰٪ تادیه» line linked to its main name): set their instrument from the linked name when
  the linked name resolves to one symbol? *Recommendation: yes; the line's key moves from the main name to the main
  symbol, which the main line already has, so totals stay the same.*
- **Q3.** Run surface: admin page button (recommended; production is not reachable from here) or only a CLI command in
  the worker image?
- **Q4.** Bond dates: accept «1404/11/18» ↔ «041118» as the same number? *Recommendation: yes.*

## Testing

Unit (pure): one test per rule — fund unit «صندوق اهرمی موج-واحدهای عادی» → موج; «ي/ك» spelling; «(خروج)»; «ح. فولاد»
→ «فولادح»; bond with all numbers / with one number missing; a name with two candidate securities changes nothing; a
NoListedSymbol mapping is skipped; an already set instrument is not overwritten. Integration (PostgreSQL): dry-run writes
nothing; apply updates both tables and the mapping; a second apply changes nothing (idempotency). Frontend: CSV builder.
