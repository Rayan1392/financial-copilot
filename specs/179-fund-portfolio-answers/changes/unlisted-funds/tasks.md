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

- [x] T1 `FundIdentity` + `string? CodalSymbol = null`; JSON contract stays additive.
- [x] T2 `FundImportUnlistedFund` on `FundImportConfirmRequest`; `FundImportFailure.FundExists`; `FundImportConfirmResult`
      carries the existing fund id on `FundExists`.
- [x] T3 `UnlistedFundRules` (pure): name default/normalize, Codal symbol validate (≤ 40), duplicate finder over
      name/official/aliases/Codal symbol (Codal key = no spaces/ZWNJ), short-name suggestion (OQ-372).
- [x] T4 `ResolveFundAsync`: unlisted branch (exclusive with `FundId`/`NewFund`; refuse both given).
- [x] T5 `FundMatching.FindAllByReportName` also matches Codal symbol; `ValidateAliases` also rejects another unlisted
      fund's Codal symbol.
- [x] T6 Codal path: `FundImportCodalFund.LetterCodalSymbol`; `ResolveCodalFundAsync` searches symbol/alias/Codal
      symbol/normalized name; new unlisted fund `FundSymbol = null`, `CodalSymbol = letter symbol`, named symbol as alias
      when different; `RegisteredAsync` stays idempotent.
- [x] T7 Cleanup planner `UnlistedFundCleanup` (pure): rows → plan (Codal symbol after, alias added, catalog-unit flag).

### 2. Infrastructure

- [x] T8 Store: `ToIdentity` reads `CodalSymbol`; `CommitImportAsync` writes it; `UpdateFundIdentity` keeps it.
- [x] T9 Cleanup store: read candidate rows, apply plan in one transaction (re-check each row still matches), structured
      log per row; drop the fund alias cache after apply.
- [x] T10 `EfCoreFundAliasCatalog`: for `FundSymbol IS NULL` add `FundName` and `CodalSymbol` to chat names; display name
      `OfficialName ?? FundName`.

### 3. API

- [x] T11 Confirm body `unlistedFund {fundName, codalSymbol, officialName, aliases}`; 409 problem on `FundExists` with
      `existingFundId`.
- [x] T12 `POST /api/v1/admin/fund-portfolio-imports/unlisted-fund-cleanup {apply}` (admin). Deviation: not refused
      while a backfill or Codal run is active; apply re-checks each row inside its transaction instead (a row changed
      meanwhile is skipped), which is enough for a one-row-per-fund update.
- [x] T13 Fund JSON (`funds`, detail, candidates, preview) carries `codalSymbol` (and `isUnlisted`); preview carries
      `suggestedShortName`.

### 4. Frontend

- [x] T14 Client types/calls for T11–T13.
- [x] T15 Admin page: checkbox «این صندوق نماد بورسی ندارد» under «صندوق جدید…»; fields «نام صندوق» (default report
      name), «نماد کدال», «نام‌های دیگر» (default suggested short name); validation; request body.
- [x] T16 `FundExists`: message + «انتخاب همین صندوق» (switches to existing mode, reloads fund context).
- [x] T17 Shared `fundLabel(fund)` → name, «بدون نماد» badge, Codal symbol; used by funds table (search/sort too), «همهٔ
      صندوق‌ها», candidate lists, fund detail page.
- [x] T18 Panel «صندوق‌های بدون نماد معاملاتی» (dry-run table → apply), next to the backfill panel.

## Tests

- [x] Unit: T3/T5 rules (ي/ك, ZWNJ, spaces; alias/Codal collisions; short name), unlisted create + month 2 auto-detect,
      `FundExists`, Codal→manual and manual→Codal reach one fund, umbrella sub-fund alias, cleanup plan + idempotence,
      chat «پرتفوی پیشرو مفید» and by Codal symbol, listed-fund routing unchanged.
- [x] Integration (PostgreSQL): two funds with `FundSymbol = NULL`; commit writes `CodalSymbol`; chat catalog names;
      cleanup dry run + apply + second apply no-op; new endpoint in the auth route list. (`409 FUND_EXISTS` body is covered
      by the frontend test and the controller code; no admin-authenticated endpoint harness exists for confirm.)
- [x] Frontend (Vitest): checkbox toggles fields and body; `FundExists` suggestion; badge in table; cleanup panel.

## Definition Of Done

- [x] `dotnet test` Release: unit 6,687 passed, 4 failed (Feature141 ×2, Telegram089 ×2: same on clean develop);
      architecture 45 passed; integration 1,448 passed, 38 failed (env-only, same classes fail on clean develop).
- [x] No entity or EF configuration changed (no migration).
- [x] `src/frontend`: eslint clean on touched files (repo-wide lint has pre-existing prettier errors elsewhere); vitest
      1,420 passed, 3 failed + 3 browser scripts (pre-existing, untouched files); build green; typecheck adds no error.
- [~] AC-01 – AC-09 checked by tests; AC-07 on production: read-only check 2026-12-05 found 0 funds to change; the admin
      dry run after release confirms it.
- [x] `specs/README.md` entry, `docs/` fund portfolio sections, `CHANGELOG.md` Persian line under `[Unreleased]`.
