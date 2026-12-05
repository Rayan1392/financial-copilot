# Tasks: Unlisted funds (no exchange symbol)

Status: Gate A: Approved by Kamran on 2026-12-05 (OQ-372 a, OQ-373 a, OQ-374 as recommended) . Gate B: Approved by Kamran on 2026-12-05

## Feature Folder

`179-fund-portfolio-answers/changes/unlisted-funds`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Depends On: none.
- [x] Read `user-story.md`, the design proposal and the referenced code.
- [x] No open question blocks this spec (OQ-372 – OQ-374 answered at Gate A).

## Implementation Tasks

### 1. Application rules (no I/O)

- [ ] T1 `FundIdentity` + `string? CodalSymbol = null`; JSON contract stays additive.
- [ ] T2 `FundImportUnlistedFund` on `FundImportConfirmRequest`; `FundImportFailure.FundExists`; `FundImportConfirmResult`
      carries the existing fund id on `FundExists`.
- [ ] T3 `UnlistedFundRules` (pure): name default/normalize, Codal symbol validate (≤ 40), duplicate finder over
      name/official/aliases/Codal symbol (Codal key = no spaces/ZWNJ), short-name suggestion (OQ-372).
- [ ] T4 `ResolveFundAsync`: unlisted branch (exclusive with `FundId`/`NewFund`; refuse both given).
- [ ] T5 `FundMatching.FindAllByReportName` also matches Codal symbol; `ValidateAliases` also rejects another unlisted
      fund's Codal symbol.
- [ ] T6 Codal path: `FundImportCodalFund.LetterCodalSymbol`; `ResolveCodalFundAsync` searches symbol/alias/Codal
      symbol/normalized name; new unlisted fund `FundSymbol = null`, `CodalSymbol = letter symbol`, named symbol as alias
      when different; `RegisteredAsync` stays idempotent.
- [ ] T7 Cleanup planner `UnlistedFundCleanup` (pure): rows → plan (Codal symbol after, alias added, catalog-unit flag).

### 2. Infrastructure

- [ ] T8 Store: `ToIdentity` reads `CodalSymbol`; `CommitImportAsync` writes it; `UpdateFundIdentity` keeps it.
- [ ] T9 Cleanup store: read candidate rows, apply plan in one transaction (re-check each row still matches), structured
      log per row; drop the fund alias cache after apply.
- [ ] T10 `EfCoreFundAliasCatalog`: for `FundSymbol IS NULL` add `FundName` and `CodalSymbol` to chat names; display name
      `OfficialName ?? FundName`.

### 3. API

- [ ] T11 Confirm body `unlistedFund {fundName, codalSymbol, officialName, aliases}`; 409 problem on `FundExists` with
      `existingFundId`.
- [ ] T12 `POST /api/v1/admin/fund-portfolio-imports/unlisted-fund-cleanup {apply}` (admin, refused while a backfill or
      Codal run is active).
- [ ] T13 Fund JSON (`funds`, detail, candidates, preview) carries `codalSymbol`; preview carries `suggestedShortName`.

### 4. Frontend

- [ ] T14 Client types/calls for T11–T13.
- [ ] T15 Admin page: checkbox «این صندوق نماد بورسی ندارد» under «صندوق جدید…»; fields «نام صندوق» (default report
      name), «نماد کدال», «نام‌های دیگر» (default suggested short name); validation; request body.
- [ ] T16 `FundExists`: message + «انتخاب همین صندوق» (switches to existing mode, reloads fund context).
- [ ] T17 Shared `fundLabel(fund)` → name, «بدون نماد» badge, Codal symbol; used by funds table (search/sort too), «همهٔ
      صندوق‌ها», candidate lists, fund detail page.
- [ ] T18 Panel «صندوق‌های بدون نماد معاملاتی» (dry-run table → apply), next to the backfill panel.

## Tests

- [ ] Unit: T3/T5 rules (ي/ك, ZWNJ, spaces; alias/Codal collisions; short name), unlisted create + month 2 auto-detect,
      `FundExists`, Codal→manual and manual→Codal reach one fund, umbrella sub-fund alias, cleanup plan + idempotence,
      chat «پرتفوی پیشرو مفید» and by Codal symbol, listed-fund routing unchanged.
- [ ] Integration (PostgreSQL): two funds with `FundSymbol = NULL`; commit writes `CodalSymbol`; cleanup apply + second
      apply no-op; endpoint 409 `FundExists`.
- [ ] Frontend (Vitest): checkbox toggles fields and body; `FundExists` suggestion; badge in table; cleanup panel.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes` for `FinancialProviderDbContext`: none (no schema change).
- [ ] `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error.
- [ ] AC-01 – AC-09 checked (AC-07 on production data via the admin dry-run, reported to the owner before apply).
- [ ] `specs/README.md` entry, `docs/` fund portfolio sections, `CHANGELOG.md` Persian line under `[Unreleased]`.
