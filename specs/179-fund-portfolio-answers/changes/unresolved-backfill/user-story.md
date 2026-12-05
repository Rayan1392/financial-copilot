# User Story: Match Stored Fund Lines That Still Have No Symbol

## Feature Folder

`179-fund-portfolio-answers/changes/unresolved-backfill`

## Layers / Area

Layers: backend · frontend
Area: FinancialData · Administration

## Priority

P1

## Complexity

M

## Depends On

179-fund-portfolio-answers and its changes `security-name-matching` (BUG-092) and `unresolved-names` (BUG-095), released.

## References

- `specs/179-fund-portfolio-answers/changes/unresolved-backfill/design-proposal.md` (approved at Gate A, 2026-12-05, with Q1–Q4 as recommended)
- `specs/179-fund-portfolio-answers/user-story.md` requirements 10 and 11; `changes/unresolved-names/user-story.md`
- Code: `FundSecurityName` (Domain, `FundMonthlyPortfolioRules.cs`); `FundSecurityMatchIndex`, `FundLineResolution`,
  `IFundSecurityCatalog`, `IFundPortfolioImportStore` (Application); `EfCoreFundSecurityCatalog`,
  `EfCoreFundPortfolioImportStore` (Infrastructure); `FundPortfolioImportController` (API);
  `fund-portfolio-admin-page.tsx` (frontend)
- Data: `FinancialProviderDbContext` — `FundEquityPositionSnapshots` (`TradingInstrumentId`, `ResolutionStatus`,
  `NormalizedSecurityName`, `SecurityType`), `FundEquityPeriodActivities` (`TradingInstrumentId`, `NormalizedSecurityName`),
  `FundPortfolioGovernedMappings` (`MappingType = SecurityNameMapping`, `RawValue`, `ResolutionJson`, `IsApproved`,
  `ResolvedByActorId`, `ResolvedAtUtc`), `InvestmentFunds` (`FundSymbol`, `FundName`, `OfficialName`, `AliasesJson`,
  `TradingInstrumentId`), `FundPortfolioOperationAudits`; `FinancialIngestionDbContext` — `TradingInstruments`, `Companies`.
  No schema change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin of the fund portfolios,
I want the lines of stored reports whose symbol is in our database to be matched once, after I have reviewed a dry-run,
and new uploads to match the same names by themselves,
so that «بی‌نماد» lists only names that really need a decision.

## Business Context

Reports imported before BUG-092/095 kept the result of the older matching rules, and a mapping saved in a later import
never updates earlier rows. Fund units and names with «(خروج)», «-واحدهای عادی», «ح.» or a symbol in parentheses are
left «بی‌نماد» although the symbol exists.

## Scope

- Name cleanup in Domain; one resolver for the live import and the backfill.
- A backfill use case with dry-run and apply; admin API endpoint; admin page section with CSV download.
- Live import (preview and confirm) uses the resolver.

## Out Of Scope

- Similarity matching; deposits; commodity lines without a saved mapping; any catalog change.
- Reverting a backfill from the page (rows written by it are findable by `ResolvedByActorId = "backfill"`).

## Functional Requirements

1. **Cleanup.** `FundSecurityName.Clean` returns the normalized name without «(خروج)», «(ورود)», a trailing «واحد/واحدهای
   عادی/ممتاز» (with or without «-»), and a leading «ح.»/«ح .»; and whether the name is a rights name.
2. **Rules and order.** For one name the resolver tries the rules of the name's kind in this order; the first rule with any
   candidate decides; it matches only when its candidates are one security, else the name is «نیاز به بررسی»:
   - **0 saved-mapping** (backfill): an approved mapping of the name or its base name with an instrument.
   - **b parenthesized-symbol**: a parenthesized word of the cleaned name equals a catalog symbol.
   - **c exact-name** (not rights, not bonds): `FundSecurityMatchIndex` on the cleaned name.
   - **d fund-unit** (starts with «صندوق», contains «واحد», or a fund-unit line): an active MonthlyDisclosure fund whose
     `FundName`, `OfficialName` or an alias equals the cleaned name (also without a leading «صندوق»), or whose `FundSymbol`
     equals a word of the name, and which has a `TradingInstrumentId`; when no registered fund fits, a catalog fund-unit
     row (ISIN «IRT…») whose symbol equals a word of the name (Q1).
   - **e bond-numbers** (name has مرابحه, اجاره, صکوک, اسناد خزانه or گواهی اعتبار مولد, or a fixed-income line): catalog
     rows with the same kind word whose name or symbol contains every number of the name; a date «1404/11/18» or
     «14041118» also counts as «041118» (Q4).
   - **f rights** («ح.» prefix or a rights line): the base name resolves by b/c to one share; the catalog row whose symbol
     is that share's symbol + «ح». A rights name never uses rule c for itself.
   - **g needs-review**: nothing else; the report gives a reason and up to five candidate symbols.
3. **Linked names (Q2).** A mapping with a `LinkedName` and no instrument takes the instrument of its linked name when
   the linked name resolves (rules 0, b–f) to one security; the `LinkedName` is kept.
4. **Work list.** Distinct names of MonthlyDisclosure rows in both line tables with `TradingInstrumentId` null or
   `ResolutionStatus = Unresolved`, and names of approved mappings without an instrument. Names with a
   `NoListedSymbol = true` mapping are skipped.
5. **Apply.** One transaction under a Postgres advisory transaction lock: for each matched name, set `TradingInstrumentId`
   (and `ResolutionStatus = Resolved` on snapshots) on rows of that name **whose instrument is null** in both tables, all
   reports and months; set `ResolutionStatus = Resolved` on snapshot rows of that name that already carry an instrument but
   are marked Unresolved; upsert the mapping (`TradingInstrumentId`, `Symbol`, `IsApproved = true`,
   `ResolvedByActorId = "backfill"`, `ResolvedAtUtc`), leaving a mapping that already has an instrument untouched; one
   audit row `SymbolBackfillApplied`. Then the fund caches are told (`FundsChanged`).
6. **Dry-run** reads only; same report as apply, with the row counts that apply would update.
7. **Report.** Per matched name: name, rule, symbol, rows updated; per needs-review name: name, reason, candidates, rows.
   Counts per rule. Logged (one summary line, one line per matched name) and returned to the page; the page offers it
   as CSV (UTF-8 with BOM; columns نام، قاعده، نماد، تعداد ردیف، نامزدها، دلیل).
8. **Live import.** `FundLineResolution` uses saved mappings, then the resolver (rules b–f).
9. **Idempotency.** A second apply right after the first changes no row and no mapping.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/admin/fund-portfolio-imports/symbol-backfill` | `{ "apply": bool }` | report (requirement 7) | DataAdmin policy; 409 `BACKFILL_RUNNING` when another apply holds the lock |

## UI

`/admin/fund-portfolio`: section «تطبیق اقلام بی‌نماد» — «اجرای آزمایشی», counts per rule, a table of matched and
needs-review names, «دانلود CSV», «اعمال تطبیق‌ها» (after a dry-run, with an on-page confirmation step; never a browser
dialog).

## Non-Functional Requirements

- Exact matches only; no guessing. The catalog is read from the existing 10-minute cache; apply re-reads the funds.
- Command timeout 120 s for the apply transaction; the work list and matching run in memory.
- Logs carry the correlation id; no personal data.

## Acceptance Criteria

- [ ] AC-01 «صندوق اهرمی موج-واحدهای عادی» resolves to fund «موج»'s instrument (rule d).
- [ ] AC-02 A name with «ي/ك» and ZWNJ resolves like its Persian spelling (rule c).
- [ ] AC-03 «فولاد مبارکه اصفهان (خروج)» resolves to فولاد (rule c after cleanup); «فولاد کاویان (فوکا)» → فوکا (rule b).
- [ ] AC-04 «ح. فولاد مبارکه اصفهان» resolves to «فولادح» (rule f), never to «فولاد».
- [ ] AC-05 A bond resolves only when every number is in the candidate's name or symbol; one missing number → needs review.
- [ ] AC-06 A name with two candidate securities changes nothing and is listed with both candidates.
- [ ] AC-07 Dry-run writes nothing; apply updates both line tables and the mapping; values already set and NoListedSymbol
      mappings are untouched.
- [ ] AC-08 A second apply changes nothing.
- [ ] AC-09 A new preview matches the AC-01, AC-03 and AC-04 names without a manual choice.
- [ ] AC-10 The page shows the dry-run and downloads the CSV.
- [ ] AC-11 (owner) Production dry-run reviewed by the owner before apply.

## Assumptions

- Rights catalog rows use the share symbol + «ح» (BUG-095 discovery 6).
- Catalog bond rows carry the series number and the YYMMDD maturity in their name or symbol.
