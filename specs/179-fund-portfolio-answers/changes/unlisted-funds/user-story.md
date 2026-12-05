# User Story: Unlisted funds (no exchange symbol)

## Feature Folder

`179-fund-portfolio-answers/changes/unlisted-funds`

## Layers / Area

Layers: backend | database (data migration only, no schema change) | frontend
Area: FinancialData | AI | Administration

## Priority

P1

## Complexity

L

## Depends On

None (builds on the shipped changes `fund-selection-by-symbol`, `codal-fetch`, `codal-fetch-skip-stored`, `unresolved-backfill`)

## References

- `specs/179-fund-portfolio-answers/changes/unlisted-funds/design-proposal.md` (approved at Gate A, 2026-12-05)
- `specs/open-questions.md` OQ-372 – OQ-374
- Code: `MonthlyPortfolioImportUseCases.cs` (`ResolveFundAsync`, `ResolveCodalFundAsync`, `FundMatching`),
  `CodalPortfolioRules.cs` (`CodalAttachmentFundResolver`), `CodalFetchUseCases.cs` (`RegisteredAsync`),
  `EfCoreFundPortfolioImportStore.cs`, `EfCoreFundAliasCatalog.cs`, `FundPortfolioIntentRules.cs`
- Data model: `FinancialProviderDbContext.InvestmentFunds` (`FundSymbol`, `TradingInstrumentId`, `CodalSymbol`,
  `NormalizedFundName`, `AliasesJson`; `UX_InvestmentFunds_FundSymbol` filtered on non-null)
- Frontend: `fund-portfolio-admin-page.tsx`, `fund-instrument-picker.tsx`, `fund-portfolio-funds-table.tsx`,
  `fund-admin-detail-page.tsx`, `lib/fund-portfolio/funds-table.ts`

## Story

As the admin, I want to register the monthly portfolio of a fund that has no exchange symbol (issue/redeem funds such as
«مشترک پیشرو مفید») by its name and optional Codal symbol, so that its reports are stored, later months find it
automatically, the Codal fetch and the manual upload never create two records for it, and users can ask for it in chat by
name.

## Scope

1. Confirm request option «صندوق جدید بدون نماد» (`FundImportUnlistedFund`): `FundSymbol = null`,
   `TradingInstrumentId = null`, optional `CodalSymbol`, name defaulting to the report name, aliases validated.
2. Duplicate guard: refuse when an existing fund has the same normalized name / official name / alias / Codal symbol as
   the new fund's name, Codal symbol or an alias; failure `FundExists` names the existing fund and returns its id.
3. `FundIdentity.CodalSymbol` round-trips through the store; commit writes it.
4. Preview auto-detect also matches the Codal symbol.
5. Codal path: a fund with no catalog unit is created with `FundSymbol = null`, `CodalSymbol` = letter's Codal symbol,
   and the attachment-named symbol as an alias when it differs; an existing fund is found by symbol, alias, Codal symbol
   or normalized report name before a new one is made.
6. Data cleanup (OQ-373 a): admin dry-run/apply for existing rows with `TradingInstrumentId IS NULL AND FundSymbol IS
   NOT NULL` → `CodalSymbol = COALESCE(CodalSymbol, FundSymbol)`, old `FundSymbol` kept as alias when the Codal symbol
   differs, `FundSymbol = NULL`.
7. Admin UI: checkbox «این صندوق نماد بورسی ندارد» with «نام صندوق», «نماد کدال», «نام‌های دیگر» (pre-filled with the
   suggested short name, OQ-372 a); `FundExists` offers «انتخاب همین صندوق»; «بدون نماد» badge + Codal symbol in the funds
   table, the «همهٔ صندوق‌ها» list, candidate lists and the fund page.
8. Chat: unlisted funds are recognised by their name, Codal symbol, official name and aliases.

## Out Of Scope

Automatic linking to a catalog unit later (OQ-374: manual on the fund page); prices/NAV of unlisted funds; bulk
registration of all Codal funds.

## Acceptance Criteria

- [x] AC-01 A preview of an unlisted fund's workbook can be confirmed with «این صندوق نماد بورسی ندارد»; the fund is stored
      with `FundSymbol` and `TradingInstrumentId` null and the given Codal symbol and aliases.
- [x] AC-02 The next month's workbook of that fund is proposed automatically (same report name, or a name equal to its
      Codal symbol / an alias) and confirmed into the same fund.
- [x] AC-03 Creating an unlisted fund whose name equals an existing fund's name after normalization (ي/ك, ZWNJ, spaces),
      or whose Codal symbol/alias equals an existing fund's name/Codal symbol/alias, is refused with «این صندوق از قبل با
      نام «…» ثبت شده؛ آن را انتخاب کنید.» and the existing fund's id; the UI offers to select it.
- [x] AC-04 Two unlisted funds coexist with `FundSymbol = NULL` (PostgreSQL, `UX_InvestmentFunds_FundSymbol`).
- [x] AC-05 A fund registered by the Codal fetch with no catalog unit has `FundSymbol = null` and `CodalSymbol` set; the
      same fund uploaded by hand (or the reverse order) resolves to one record.
- [x] AC-06 An umbrella sub-fund registered without a catalog unit is still found by the symbol in the attachment
      description on the next run.
- [x] AC-07 The cleanup dry-run lists every affected fund (current symbol, Codal symbol after, alias added, whether the
      catalog now has a fund unit with that symbol) without writing; apply writes exactly those rows and a second apply
      changes nothing.
- [x] AC-08 Chat «پرتفوی پیشرو مفید» (alias) and a message with the Codal symbol answer with that unlisted fund's card;
      chat routing of listed funds is unchanged.
- [x] AC-09 Funds table, «همهٔ صندوق‌ها», candidate lists and the fund page show the name, «بدون نماد» and the Codal
      symbol for an unlisted fund; nothing shows «—» as its only identity.

## Assumptions

- The short-name suggestion strips leading «صندوق», «سرمایه گذاری/سرمایه‌گذاری», «مشترک» words only (OQ-372 a).
- Same-second duplicate creation by two admins is accepted (no unique name index, because same-family funds share a
  report name).
- The cleanup is a run from the admin page (no deploy-time data migration); its result goes to the owner before apply.
