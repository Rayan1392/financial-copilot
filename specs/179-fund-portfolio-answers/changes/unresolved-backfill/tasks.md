# Tasks: Match Stored Fund Lines That Still Have No Symbol

Status: Gate A: Approved by Kamran on 2026-12-05 (Q1–Q4 as recommended). Gate B: Approved by Kamran on 2026-12-05

## Feature Folder

`179-fund-portfolio-answers/changes/unresolved-backfill`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (179, BUG-092, BUG-095 released).
- [x] Read `user-story.md` and the code listed under References.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Domain

- [x] 1.1 `FundSecurityName.Clean` (requirement 1) and the kind words of bonds and fund units as one owner.
- [x] 1.2 Bond number extraction with the «14YY/MM/DD» → «YYMMDD» form.

### 2. Application

- [x] 2.1 `FundSecurityResolver` (pure): rules b–f, results `(Rule, Instrument?, Candidates, Reason)`. Built from the catalog
      entries and the funds; `FundSecurityMatchIndex` stays the rule-c authority.
- [x] 2.2 `IFundSecurityCatalog.GetResolverAsync(funds)` (or equivalent) so the import and the backfill share one cached index.
- [x] 2.3 `FundLineResolution.ResolveAsync` uses the resolver (requirement 8); preview and confirm pass the funds.
- [x] 2.4 `IFundSymbolBackfillStore` port and `BackfillFundSecuritySymbolsUseCase` (requirements 3–7, 9), with the report records.

### 3. Infrastructure

- [x] 3.1 `EfCoreFundSymbolBackfillStore`: work list (both tables, mappings), apply transaction with advisory lock, updates
      only where the instrument is null, mapping upsert, audit row.
- [x] 3.2 `EfCoreFundSecurityCatalog`: expose catalog entries to the resolver (fund units «IRT…», bond rows, symbol lookup).
- [x] 3.3 DI registration.

### 4. API

- [x] 4.1 `POST /api/v1/admin/fund-portfolio-imports/symbol-backfill` (DataAdmin), 409 on a held lock.

### 5. Frontend

- [x] 5.1 `lib/fund-portfolio/symbol-backfill.ts`: API call and the CSV builder (pure).
- [x] 5.2 Section «تطبیق اقلام بی‌نماد» on `/admin/fund-portfolio` (dry-run, table, CSV, apply with on-page confirmation).

### 6. Records

- [x] 6.1 `specs/179-fund-portfolio-answers/user-story.md` requirement 10 points to this change; backlog row from BUG-095
      («re-resolve lines of stored reports») marked done.
- [x] 6.2 `CHANGELOG.md` line under `[Unreleased]` (Persian).

## Tests

- [x] Unit (Domain): `Clean` cases; bond numbers.
- [x] Unit (resolver): AC-01 to AC-06 (موج fund unit, ي/ك, (خروج), parenthesized symbol, ح. rights, bond numbers present / missing, two candidates), Q1 catalog fund unit, Q2 linked name.
- [x] Unit (use case, fake store): NoListedSymbol skipped; dry-run calls no write; report counts per rule.
- [x] Integration (PostgreSQL): apply updates both tables and the mapping, keeps set values; second apply changes nothing (AC-07, AC-08).
- [x] Frontend (Vitest): CSV builder (BOM, quoting, columns).

## Definition Of Done

- [x] `dotnet test` Release (2026-12-05, cloud): architecture 45/45; unit 6614/6618 and integration 1437/1594 (119 skipped). The 4 unit and 38 integration failures are environment-only (Feature141, TelegramAssistantResponseRenderer089, TahlilAppTopUp, Feature128/159 endpoints, Health/OpenApi…); the fund ones (`FundPortfolioAdminEndpointTests` ×2, Feature141 ×2, renderer ×2) fail the same on a clean `develop` worktree.
- [x] In `src/frontend`: touched files lint clean; `vitest` fund-portfolio libs and components pass (the 2 failures in `markdown-message` and `monthly-product-trend-chart` fail the same on clean `develop`); `npm run build` green.
- [~] AC-01 – AC-09 checked by unit and integration tests; AC-10 by the owner on the page; AC-11 by the owner (production dry-run sent before apply).
- [~] PR to `develop`, merged; release per `docs/release/release-process.md`; dry-run result sent to the owner; apply only after the owner's OK.

## Deviations (reported to the owner)

- **Bonds:** a bond name equal to exactly one catalog name (rule c) is accepted before the numbers rule; anything looser goes by the numbers. Exact equality is as strong as the numbers and keeps bonds the import already matched.
- **Rights and retired symbols** (agreed with the `portfolio-accuracy` thread, 2026-12-05): «(تقدم)», «(حق تقدم)» and a leading «حق تقدم» are rights markers like «ح.»; a parenthesized «نماد قدیمی / حذف شده» marks a retired symbol, which is never matched ("retired-symbol").
- **Port:** `IFundSecurityCatalog.MatchAsync` is replaced by `GetResolverAsync(funds)`; `FundSecurityMatchIndex.Match` keeps its behavior.
- **Report row count:** «تعداد ردیف» in the CSV counts report lines (`FundEquityPeriodActivities`); the JSON also gives the snapshot rows (two per line).

## Follow-up: BUG-108 (2026-12-05, owner approved the fix and release 1.58.1 on a card)

- [x] `EfCoreFundPortfolioImportStore.ReadMappingsAsync`: a rights or retired-symbol name never takes its base name's mapping (import, card, Feature 180 and backfill read through it).
- [x] Backfill: a saved mapping that points a rights name at a non-rights symbol is «نیاز به بررسی» (`mapping-points-to-share`).
- [x] API `excludedNames` and a «اعمال نشود» tick per matched row on the page; excluded names are neither written nor saved.
- [x] Tests: unit (exclusion, rights mapping to the share), integration (base-name mapping not used for «(تقدم)» and «(نماد قدیمی حذف شده)»).

## Follow-up: board variants and rights by the base name (2026-12-05, owner approved option «بله، با حق‌تقدم» and release 1.58.2 on a card)

Owner, on «ح.گلتاش» (candidates شگل، شگلح، شگلح2–4): «برای اینگونه موارد اصلا نمادهایی که شماره دارن رو استفاده نکنه».
71 of the 478 remaining needs-review names (103 lines) had only board variants, rights rows or duplicate rows of one symbol.

- [x] `FundSecurityMatchIndex.Decide` and `ByBondNumbers`: a candidate whose symbol is another candidate's symbol plus one digit
  (TSETMC board variants: شگلح2, انار3, فاران062) is dropped when both belong to one issuer (same company, same ISIN
  characters 5–8, or neither has an ISIN); then a rights row («…ح») whose share is also a candidate is dropped. Numbered
  symbols of another issuer (اراد19 / اراد193) stay candidates.
- [x] Securities with the same symbol and the same instrument or company name are one security (duplicate company records,
  «پترول»). A symbol whose rows carry different names (an old company whose symbol was reused, BUG-095) stays several.
- [x] `FundRightsByShareMapping`: a rights name no rule matched takes the rights row of the share its base name is saved to
  («آریا دانا (تقدم)» + «آریا دانا» → ولانا gives ولاناح). Used by the live import (`FundLineResolution`) and the backfill.
- [x] Tests: unit (rights with board variants, fund unit and bond board variants, numbered symbol of another issuer,
  duplicate rows of one symbol, rights from the base name's mapping and without it). Fund unit/integration tests pass;
  the 2 `FundPortfolioAdminEndpointTests` unauthorized-path failures fail the same on clean `develop`.
- [ ] Owner reruns the dry-run on 1.58.2 and sends the CSV before applying.
- [x] Released in v1.58.2 (PR #23). Owner applied; 401 names / 749 lines left.

## Follow-up: non-holding rows, «گام بانک», candidate details (2026-12-05, owner approved design and plan and release 1.58.3 on a card)

- [x] BUG-109: Domain `FundDisclosureRowLabel` judges the name on normalized text: «جمع…» is a total (ends the table);
  «نقل به/از صفحه…» is a carry-over and «ندارد», «واحدهای صندوق» are placeholders (skipped, the table goes on).
  Used by `MonthlyDisclosureWorkbookReader` for holdings and deposits. Stored reports: owner runs the stored-report reprocess.
- [x] «گام بانک» is a bond kind word, so these certificates go by the numbers rule. Most of the 17 remaining ones are not
  in the catalog at all (e.g. «(اگ051012)» is not found even by its symbol); the catalog gap is a separate package.
- [x] Needs-review items carry `candidateDetails` («symbol · name · ISIN»); the CSV has a new column «جزئیات نامزدها».
- [x] Tests: reader (carry-over, placeholder, marked total, rows after the total), label rules, «گام بانک», details; vitest CSV.
- [x] Released in v1.58.3 (PR #24).

## Follow-up: manual choices in the form (2026-12-05, owner approved design and plan and release 1.59.0 on a card)

- [x] Needs-review items carry `candidateInstruments` (the catalog rows behind the candidates).
- [x] `ApplyFundSymbolChoicesUseCase` + `POST /api/v1/admin/fund-portfolio-imports/symbol-backfill/choices` (≤ 1,000 choices):
  a picked symbol is saved as an approved mapping (resolver = the admin) and written on the null-instrument rows of the
  name in every report and month; «نماد بورسی ندارد» is saved as a mapping only. Refused per choice: invalid, duplicate,
  already mapped (instrument or «نماد بورسی ندارد»), unknown instrument, rights name given a non-rights symbol (BUG-108).
  Same transaction and advisory lock as apply (`IFundSymbolBackfillStore.ApplyChoicesAsync`, audit `SymbolBackfillChoicesApplied`);
  409 `BACKFILL_RUNNING` while an apply runs.
- [x] Form: «انتخاب دستی» under the dry-run report: candidate buttons (symbol + ISIN), the symbol search of the import page,
  «نماد بورسی ندارد» per row and for the selected rows, «ثبت انتخاب‌ها» after an on-page confirmation; saved names leave the list.
- [x] Tests: unit (choices, refusals, rights, busy, candidate rows), PostgreSQL (write, no-listed mapping, admin as resolver,
  audit, second call refused as already mapped), endpoint auth, vitest (helpers, component); `npm run build` green.
