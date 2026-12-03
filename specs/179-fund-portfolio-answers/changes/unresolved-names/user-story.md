# User Story: Fund Import Names Left Without A Symbol (BUG-095)

## Feature Folder

`179-fund-portfolio-answers/changes/unresolved-names`

## Layers / Area

Layers: backend · frontend
Area: FinancialData · Administration

## Priority

P1

## Complexity

M

## Depends On

179-fund-portfolio-answers (released in v1.48.0); its changes `security-name-matching` (BUG-092) and `keep-mapping-choices` (BUG-093), released in v1.49.0; 180-fund-holders-answers (on `develop`, not released) for requirement 8.

## References

- `specs/179-fund-portfolio-answers/user-story.md` — requirements 10 (matching) and 11 (linked names).
- `specs/179-fund-portfolio-answers/changes/security-name-matching/user-story.md` — the matching steps this change replaces.
- `specs/bugs.md` — BUG-095.
- Code: `FundSecurityName` (Domain, `FundMonthlyPortfolioRules.cs`), `FundSecurityMatchIndex`, `FundLineResolution`, `ConfirmFundPortfolioImportUseCase.ApplyMappingChoicesAsync` (Application), `EfCoreFundSecurityCatalog`, `EfCoreFundPortfolioImportStore` (mappings), `EfCoreFundShareInstruments`, `EfCoreFundHoldersQuery` (Infrastructure), `fund-portfolio-admin-page.tsx`, `lib/fund-portfolio/import-choices.ts`, `lib/fund-portfolio/choice-draft.ts` (frontend).
- Data: `FinancialIngestionDbContext` — `TradingInstruments` (`Symbol`, `Name`, `InstrumentIsin`, `MarketCode`, `IsActive`, `NormalizedCompanyId`), `Companies` (`Name`); `FinancialProviderDbContext` — `FundPortfolioGovernedMappings` (`ResolutionJson`). No schema change.

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin importing a fund's monthly portfolio workbook,
I want the preview to find every symbol that the symbol picker finds, to reuse the names I mapped for other funds, and to let me say once that a line has no listed symbol,
so that each import asks me only about names that really need a decision.

## Business Context

After v1.49.0 the owner imported a second fund. The preview still listed 74 names without a symbol, among them «ملی صنایع مس ایران (فملی)» and «فولاد مبارکه اصفهان (فولاد)», which he had mapped for the first fund and which the picker finds by typing the company name. Commodity lines («شمش طلا», «گواهی سپرده تمام سکه …») are asked again in every import because leaving them empty saves nothing.

## Discovery (2026-12-03)

1. **The symbol in parentheses.** This fund writes the symbol after the company name: «ملی صنایع مس ایران (فملی)», «پتروشیمی پارس (پارس)», «سر. غدیر (وغدیر)». `FundSecurityName.CompactKey` drops the parenthesis characters but keeps the word inside, so the key «ملیصنایعمسایرانفملی» matches no company name. The parentheses come from the report, not from the app.
2. **Saved mappings are keyed by the exact report name.** The first fund wrote «ملی صنایع مس ایران»; this one writes «ملی صنایع مس ایران (فملی)». The saved mapping is not found, so the line is stored without an instrument and counted in «بی‌نماد».
3. **The ISIN condition.** The matcher uses a company name only for rows whose ISIN starts with «IRO», and loads inactive rows only when their ISIN starts with «IRO». In the local database 1,200 inactive rows are linked to a company and have no ISIN (for example وپست → پست بانک ایران, وپخش → داروپخش, دارو → کارخانجات داروپخش), so these companies are never matched. The owner's rule: linking a company name to its symbol does not need an ISIN.
4. **Picker and matcher disagree.** The picker searches active rows by «contains» on symbol, instrument name and company name; the matcher needs equal names. Rows the matcher may use are not all searchable, and the reverse.
5. **Numeric symbols.** Some rows have a TSETMC code as their symbol (`17403065366457237`) next to the real symbol of the same company (آواپارس). They are not symbols.
6. **Rights rows** are linked to their own company named «ح. …» (local database), so a company name never points at a rights row.
7. **No «no symbol» choice.** A choice is a symbol or a link to another name; a line left empty is saved without a mapping and is asked again.

## Scope

- Matching steps of the preview and confirm (requirement 10), in `FundSecurityMatchIndex` and `FundLineResolution`.
- The name without its parenthesized part, owned by `FundSecurityName`.
- Saved mapping lookup by the full name, then by the name without parentheses, for the import and for every reader of saved mappings (card, admin counts, Feature 180).
- The catalog adapter loads every row; the picker searches the same rows the matcher may use.
- A third choice «نماد بورسی ندارد», saved like other mappings; proposed by default for commodity lines.
- Feature 180's share instruments include the company's rows without an ISIN.

## Out Of Scope

- Re-resolving lines of reports already stored. A stored report is fixed by importing its file again (replace the month); a server-side re-run is backlog.
- Editing or deleting saved mappings in the admin pages.
- Fuzzy matching (edit distance, word order) and names that really differ («لابراتواردارو سازی دکترعبیدی» / «داروسازی دکتر عبیدی»): those stay for the admin once, then the saved mapping applies to all funds.

## Functional Requirements

1. **Name parts.** `FundSecurityName` gives, for a normalized name, its *base name* (the name with every parenthesized part removed; an unclosed «(» removes the rest of the name: «داروپخش (هلدینگ» → «داروپخش») and its *parenthesized words* («فملی» in «ملی صنایع مس ایران (فملی)»).
2. **Order.** For each name, the first rule that gives an answer decides:
   1. a saved mapping for the full name, then for the base name;
   2. a parenthesized word that is the symbol of exactly one security (any row, active or not, without an ISIN condition);
   3. the matching steps of BUG-092 on the full name; if no step has a candidate, the same steps on the base name.
   A name that is ambiguous in a step stays for the admin; a looser step is not tried (as in BUG-092).
3. **Rows a company name stands for.** A row linked to a company stands for that company's name, with or without an ISIN, active or not (inactive rows only in the inactive steps). Rows whose symbol is only digits are ignored everywhere.
4. **One security.** Rows of one company are one security; rows without a company: ordinary shares by issuer code (ISIN characters 5–8), anything else by symbol. The row used: active, then the normal board («NO»), then ISIN ending in «0001», then the shortest symbol.
5. **Picker.** The picker searches the active rows and the rows that rule 3 adds (inactive rows linked to a company or with an «IRO» ISIN), without numeric symbols. A row without an instrument name shows its company name.
6. **No listed symbol.** The admin may choose «نماد بورسی ندارد» for a name. It is saved as a mapping for all later imports, the line is stored under its report name, and it is not counted in «بی‌نماد» or in the card's unresolved note.
7. **Commodity lines.** An unresolved line whose kind is a commodity certificate (`CommodityCertificate`: «شمش…», «گواهی سپرده…», «سکه…») comes with «نماد بورسی ندارد» chosen; the admin may change it before saving. The default is sent by the server with the line.
8. **Feature 180.** A company's share instruments (requirement 4 of Feature 180) include its rows without an ISIN, without numeric symbols, so lines matched to them count as the company's share. Mapped names are read with the same base-name fallback.

## Acceptance Criteria

- [x] AC-01: «ملی صنایع مس ایران (فملی)», «فولاد مبارکه اصفهان (فولاد)», «پتروشیمی پارس (پارس)» and «سر. غدیر (وغدیر)» are matched to فملی, فولاد, پارس and وغدیر without a saved mapping.
- [x] AC-02: A mapping saved for «ملی صنایع مس ایران» is used for «ملی صنایع مس ایران (فملی)» in the preview, the confirm and the card.
- [x] AC-03: «پست بانک ایران», «داروپخش (هلدینگ» and «کارخانجات‌داروپخش» are matched through inactive rows without an ISIN (وپست, وپخش, دارو); a numeric symbol of the same company does not make the name ambiguous.
- [x] AC-04: Two companies with one name, or a parenthesized word that is the symbol of two securities, are left to the admin.
- [x] AC-05: «نماد بورسی ندارد» is saved; the next preview of any fund does not list the name, and the stored report does not count it in «بی‌نماد».
- [x] AC-06: «شمش طلا» comes with «نماد بورسی ندارد» chosen; saving without a change stores that choice.
- [x] AC-07: The picker finds وپست by «پست بانک» and shows «پست بانک ایران».
- [x] AC-08: Feature 180: a fund line matched to a row without an ISIN counts as the company's share.
- [ ] AC-09: On production, a new preview of the second fund's workbook leaves only names that fit no security, several securities, or really differ in wording (owner's check; the count is reported). The stored month is replaced by importing the file again.

## Assumptions

- A parenthesized word in a report name that equals a market symbol is that symbol. A word that is not a symbol (for example «هلدینگ», «سهامی عام») is ignored.
- Rights rows are linked to their own «ح. …» company in production as locally; rule 4 also prefers the shortest symbol if a rights row shares the company.
- The production SQL sent on 2026-12-03 (`fund-unresolved-diagnosis.sql`) is no longer needed before implementation; AC-09 checks production.
