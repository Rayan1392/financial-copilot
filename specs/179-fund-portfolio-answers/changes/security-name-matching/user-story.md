# User Story: Fund Import Security Name Matching (BUG-092)

> **Replaced in part by BUG-095** (`changes/unresolved-names/user-story.md`, 2026-12-03): the matching steps now start with a symbol in parentheses, fall back to the name without parentheses, let a company name stand for its share rows without an ISIN, and group candidates by company or issuer code. The rest of this story still holds.

## Feature Folder

`179-fund-portfolio-answers/changes/security-name-matching`

## Layers / Area

Layers: backend
Area: FinancialData · Administration

## Priority

P1

## Complexity

S

## Depends On

179-fund-portfolio-answers (released in v1.48.0)

## References

- `specs/179-fund-portfolio-answers/user-story.md` — requirement 10 (security matching), which this change replaces.
- `specs/bugs.md` — BUG-092.
- Code: `FundSecurityName` (Domain), `FundSecurityMatchIndex` and `IFundSecurityCatalog` (Application), `EfCoreFundSecurityCatalog` (Infrastructure).
- Data: `FinancialIngestionDbContext` — `TradingInstruments` (`Symbol`, `Name`, `InstrumentIsin`, `MarketCode`, `IsActive`, `NormalizedCompanyId`), `Companies` (`Name`). Read only; no schema change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin importing a fund's monthly portfolio workbook,
I want the preview to match each holding to its symbol by itself and leave me only the names it cannot decide,
so that an import takes minutes instead of mapping more than a hundred names by hand.

## Business Context

The first production import of the Ahrom workbook (v1.48.0, 2026-12-02) left about 110 of 112 equity names unresolved. The owner had to start picking symbols one by one. The names are ordinary listed shares that the symbol picker finds at once.

## Discovery

- Requirement 10 matched a name only when its normalized form equalled exactly one active catalog row (instrument name, or company name for an ordinary share).
- The production rows the owner sent (2026-12-02) for eight of the unresolved names have the same name as the report after normalization, so spelling alone does not explain the failure. A name with several active catalog rows of one security (other market boards, IRO1/IRO3 lines) was counted as ambiguous. The owner's second query (rows by name) confirms which rows collide; see «Findings» below.
- Other names differ only in spacing or legal form: «البرزدارو» / «البرز دارو», «شرکت آهن و فولاد ارفع» / «آهن و فولاد ارفع», «وبندری» / «و بندری», «داروئی» / «دارویی».
- Some shares exist only as an inactive row; requirement 10 loaded active rows only.

## Findings

The owner released the fix (v1.48.1, 2026-12-02) before running the second query. The production preview after the release (AC-05) shows whether another cause remains; if names that the picker finds are still left unresolved, run the second query then.

## Scope

- Matching rule of the preview and confirm (requirement 10), in one pure class `FundSecurityMatchIndex`.
- `FundSecurityName.CompactKey`: the looser key (no spaces, no «شرکت», no «سهامی عام/خاص», no parentheses, «ئ» as «ی»).
- The catalog adapter also loads inactive ordinary-share rows and the market code.

## Out Of Scope

- The symbol picker and the admin pages (unchanged).
- Saved mappings (still applied first and never overridden).
- Fuzzy matching beyond the compact key (edit distance, word order).

## Functional Requirements

1. **Order.** Saved mapping first. Then, for the remaining names, the first step with any candidate decides:
   1. active rows with the same normalized name (instrument name, or company name for an ordinary share);
   2. active rows with the same compact key;
   3. inactive ordinary-share rows (ISIN «IRO…») by normalized name, then by compact key.
2. **One security.** Candidates count as one security when they are ordinary shares with the same issuer code (ISIN characters 5–8, the same for IRO1 and IRO3 lines and for other market boards), or other instruments with the same symbol. A name is matched only when its deciding step has exactly one security; otherwise it stays unresolved for the admin, and a looser step is not tried.
3. **Row used.** The active row on the normal board («NO»), then the row whose ISIN ends in «0001», then the shortest symbol.
4. **Company names** stand for the ordinary share only, never for its rights or other lines (as before).

## Acceptance Criteria

- [x] AC-01: The production rows sent by the owner match the eight report names to ارفع, تیپیکو, جم, حسینا, دالبر, شرانل, شپدیس and غزر, from the names read out of the Ahrom workbook.
- [x] AC-02: A share listed on several boards or as IRO1 and IRO3 lines is matched to its normal-board active row.
- [x] AC-03: Two different securities with one name are left to the admin, and a looser key does not override that.
- [x] AC-04: An inactive ordinary share is matched only when no active row fits; an inactive non-share row never is.
- [ ] AC-05: On production, a new preview of the Ahrom workbook leaves only names that fit no security or several securities (owner's check; the count is reported).

## Assumptions

- ISIN characters 5–8 identify the issuer for ordinary shares (IRO…), as in every row seen so far.
