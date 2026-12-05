# Design proposal — Unlisted funds (no exchange symbol)

Status: Gate A: Approved by Kamran on 2026-12-05 (OQ-372 a, OQ-373 a, OQ-374 as recommended)
**Change folder (after Gate A):** `specs/179-fund-portfolio-answers/changes/unlisted-funds/`
**Layers / Area:** backend · database (data migration only) · frontend · FinancialData / AI (fund portfolio chat)
**Base:** develop `106de55` (v1.59.0). Rebases on PR #26 (BUG-110, multi-sheet import) if it lands first; no overlap in files except `MonthlyPortfolioImportUseCases.cs` (different methods).

## Problem

`/admin/fund-portfolio` can register a new fund only by a catalog fund unit (`FundImportNewFund(Guid TradingInstrumentId, …)`), else «نماد صندوق در کاتالوگ پیدا نشد». Non-traded (issue/redeem) funds such as «مشترک پیشرو مفید», «مشترک پیشتاز مفید», «مشترک امید توسعه مفید», «مشترک ستاره خاورمیانه», «ثروت آفرین تمدن», «مشترک آگاه» cannot be registered although their files preview cleanly. The data model already allows it (`TradingInstrumentId` and `FundSymbol` nullable, `UX_InvestmentFunds_FundSymbol` filtered on non-null, `CodalSymbol` column exists).

## Findings from discovery

1. **Manual path** — `ConfirmFundPortfolioImportUseCase.ResolveFundAsync` only has `FundId`, `NewFund(TradingInstrumentId)` or the Codal path.
2. **Codal path** — `ResolveCodalFundAsync` puts the Codal symbol into `FundSymbol` when the catalog has no fund unit (so the unique index treats it as an exchange symbol), finds an existing fund only by `Symbol`/aliases (not `CodalSymbol`, not name). `RegisteredAsync` then writes `CodalSymbol` only when it differs from `FundSymbol`.
3. **Umbrella sub-funds** — the Codal attachment resolver matches the symbol named in the attachment description («… نماد سورنافود») against `Fund.Symbol` and aliases; the letter symbol against `EffectiveCodalSymbol` (= `CodalSymbol ?? Symbol`). Moving a Codal-only symbol out of `FundSymbol` must keep it findable → it is kept as an alias when it differs from the letter's Codal symbol.
4. **Commit** — `EfCoreFundPortfolioImportStore.CommitImportAsync` never writes `CodalSymbol`; `FundIdentity` (application record) has no `CodalSymbol`.
5. **Preview auto-detect** — `FundMatching.FindAllByReportName` already compares report name, official name and aliases (works for any fund once it exists); `CodalSymbol` is not compared.
6. **Chat** — `EfCoreFundAliasCatalog` gives chat the names `FundSymbol`, `OfficialName`, aliases (not `FundName`, not `CodalSymbol`). Chat matches whole tokens of a name, so «پیشرو مفید» is found only if that exact phrase is one of the fund's names. Display already falls back (`Symbol ?? OfficialName ?? FundName`) and all card/text code is null-safe for `Symbol`.
7. **Admin UI** — funds table / detail page / candidate lists show `symbol ?? "—"` or `symbol ?? nameInReports`; no «بدون نماد» marker.
8. **Race** — two admins creating the same unlisted fund at the same second could both pass the duplicate check (no unique index on name: same-family funds legitimately share a report name). Accepted: admin-only, rare; shown in the funds table and fixable by deleting reports.

## Proposed design

### D1. Domain / application
- `FundIdentity` gains `string? CodalSymbol` (last positional, default null); store maps it both ways and `CommitImportAsync` writes it.
- New request option `FundImportUnlistedFund(string FundName, string? CodalSymbol, string? OfficialName, IReadOnlyList<string> Aliases)` on `FundImportConfirmRequest` (mutually exclusive with `FundId` / `NewFund`).
- One application rule object **`UnlistedFundRegistration`** (pure, unit-tested) owns: name default (`FundNameInReport` when blank), normalization (`FundSecurityName.Normalize`), CodalSymbol validation (≤ 40, `CodalFetch` rule), alias validation (`FundMatching.ValidateAliases`, now also rejecting another fund's `CodalSymbol` of an unlisted fund), and the **duplicate rule**: an existing fund whose normalized name / official name / alias / CodalSymbol (Codal key: no spaces/ZWNJ) equals the new fund's name, CodalSymbol or any alias → refuse.
- New failure `FundImportFailure.FundExists` with message «این صندوق از قبل با نام «…» ثبت شده؛ آن را انتخاب کنید.» and the existing fund's id in the confirm result (`FundImportConfirmResult.FundId`) so the UI can offer it.
- New fund: `FundSymbol = null`, `TradingInstrumentId = null`, `CodalSymbol` as given, `NameInReports = FundName`, aliases as validated.

### D2. Preview auto-detect
`FundMatching.FindAllByReportName` also matches `CodalSymbol` (Codal key). Report name / official name / aliases already match, so month 2 of an unlisted fund is proposed automatically («از روی نام گزارش پیدا شد»).

### D3. Codal path unified
`ResolveCodalFundAsync` (catalog has no single free fund unit):
- First search existing funds by: own symbol, aliases, **`CodalSymbol` / letter Codal symbol** and **normalized report name** (exactly one → reuse; several → refuse as today).
- New fund: `FundSymbol = null`, `CodalSymbol = letter's Codal symbol`, and the attachment-named symbol as an alias when it differs (umbrella sub-funds). `FundImportCodalFund` gains `LetterCodalSymbol`.
- When the catalog has the unit, behaviour is unchanged (listed fund).
- Manual and Codal paths therefore converge on one record (tested both orders).

### D4. Data migration for existing Codal-registered funds (dry-run first)
Rows: `ProviderName = 'MonthlyDisclosure' AND TradingInstrumentId IS NULL AND FundSymbol IS NOT NULL`.
Per row: `CodalSymbol = COALESCE(CodalSymbol, FundSymbol)`; if `CodalSymbol` was already set and differs, `FundSymbol` is appended to aliases (keeps sub-fund detection); `FundSymbol = NULL`.
Run surface (same pattern as the symbol backfill): `POST /api/v1/admin/fund-portfolio-imports/unlisted-fund-cleanup {apply:false|true}` + a small «صندوق‌های بدون نماد معاملاتی» panel with **dry-run** → table (fund, current FundSymbol, CodalSymbol after, alias added, *catalog now has a fund unit with this symbol?* flag) → **apply**. Idempotent; audited by structured log; no schema migration. The dry-run result goes to you before any apply.

### D5. Frontend
- `fund-instrument-picker.tsx` / admin page: under «صندوق جدید…» a checkbox «این صندوق نماد بورسی ندارد». When ticked, the symbol search hides and three fields show: «نام صندوق» (default: name in report, editable), «نماد کدال» (optional), «نام‌های دیگر» (separated by «،»).
- On `FundExists` the form shows «این صندوق از قبل ثبت شده» with a button «انتخاب همین صندوق» (switches to existing-fund mode with that id and re-reads fund context).
- Funds table, «همهٔ صندوق‌ها» filter, candidate lists, detail page: an unlisted fund shows its name plus a «بدون نماد» badge and its Codal symbol when set; sort by symbol puts them after listed funds by name.

### D6. Chat and other consumers
- `EfCoreFundAliasCatalog`: for funds with `FundSymbol = null` only, add `FundName` and `CodalSymbol` to the names chat recognizes (limited to unlisted funds so listed funds' chat routing does not change and shared umbrella Codal symbols cannot make a message ambiguous).
- Display name for an unlisted fund: `OfficialName ?? FundName` (already the fallback).
- Full report names rarely appear in a question, so the short name matters: see OQ-372.

### Tests (planned)
Application (no DB): unlisted create; month 2 auto-detected; duplicate by name with ي/ك and ZWNJ variants, by CodalSymbol, by alias; alias validation; Codal path → manual path and manual → Codal path reach one fund; umbrella sub-fund keeps alias; migration plan (dry-run rows, idempotence). PostgreSQL integration: two unlisted funds with `FundSymbol = NULL` coexist under `UX_InvestmentFunds_FundSymbol`; commit writes `CodalSymbol`. Chat: «پرتفوی پیشرو مفید» routes to the fund. Frontend (vitest): checkbox toggles fields, request body, FundExists suggestion, «بدون نماد» badge.

## Open questions (proposed for `specs/open-questions.md`)
- **OQ-372 Short name for chat.** (a, recommended) The «نام‌های دیگر» field is pre-filled with a suggested short name: the report name without leading «صندوق», «سرمایه‌گذاری», «مشترک» (e.g. «صندوق سرمایه گذاری مشترک پیشرو مفید» → «پیشرو مفید»), editable/removable. (b) No suggestion; the admin types aliases.
- **OQ-373 Migration surface.** (a, recommended) Admin dry-run/apply button as in D4. (b) EF data migration that runs on deploy (no dry-run on production data possible from here).
- **OQ-374 Listed later.** If a fund registered without a symbol later appears in the catalog, the existing fund page (edit identity → pick instrument) links it; no automatic linking. (Recommended: keep manual.)

## Out of scope
Linking unlisted funds to a catalog unit automatically; NAV/price data for unlisted funds; bulk registration of all Codal funds.
