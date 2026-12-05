# Tasks: Match Stored Fund Lines That Still Have No Symbol

Status: Gate A: Approved by Kamran on 2026-12-05 (Q1–Q4 as recommended) — plan proposed, Gate B not approved

## Feature Folder

`179-fund-portfolio-answers/changes/unresolved-backfill`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (179, BUG-092, BUG-095 released).
- [x] Read `user-story.md` and the code listed under References.
- [ ] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Domain

- [ ] 1.1 `FundSecurityName.Clean` (requirement 1) and the kind words of bonds and fund units as one owner.
- [ ] 1.2 Bond number extraction with the «14YY/MM/DD» → «YYMMDD» form.

### 2. Application

- [ ] 2.1 `FundSecurityResolver` (pure): rules b–f, results `(Rule, Instrument?, Candidates, Reason)`. Built from the catalog
      entries and the funds; `FundSecurityMatchIndex` stays the rule-c authority.
- [ ] 2.2 `IFundSecurityCatalog.GetResolverAsync(funds)` (or equivalent) so the import and the backfill share one cached index.
- [ ] 2.3 `FundLineResolution.ResolveAsync` uses the resolver (requirement 8); preview and confirm pass the funds.
- [ ] 2.4 `IFundSymbolBackfillStore` port and `BackfillFundSecuritySymbolsUseCase` (requirements 3–7, 9), with the report records.

### 3. Infrastructure

- [ ] 3.1 `EfCoreFundSymbolBackfillStore`: work list (both tables, mappings), apply transaction with advisory lock, updates
      only where the instrument is null, mapping upsert, audit row.
- [ ] 3.2 `EfCoreFundSecurityCatalog`: expose catalog entries to the resolver (fund units «IRT…», bond rows, symbol lookup).
- [ ] 3.3 DI registration.

### 4. API

- [ ] 4.1 `POST /api/v1/admin/fund-portfolio-imports/symbol-backfill` (DataAdmin), 409 on a held lock.

### 5. Frontend

- [ ] 5.1 `lib/fund-portfolio/symbol-backfill.ts`: API call and the CSV builder (pure).
- [ ] 5.2 Section «تطبیق اقلام بی‌نماد» on `/admin/fund-portfolio` (dry-run, table, CSV, apply with on-page confirmation).

### 6. Records

- [ ] 6.1 `specs/179-fund-portfolio-answers/user-story.md` requirement 10 points to this change; backlog row from BUG-095
      («re-resolve lines of stored reports») marked done.
- [ ] 6.2 `CHANGELOG.md` line under `[Unreleased]` (Persian).

## Tests

- [ ] Unit (Domain): `Clean` cases; bond numbers.
- [ ] Unit (resolver): AC-01 to AC-06 (موج fund unit, ي/ك, (خروج), parenthesized symbol, ح. rights, bond numbers present / missing, two candidates), Q1 catalog fund unit, Q2 linked name.
- [ ] Unit (use case, fake store): NoListedSymbol skipped; dry-run calls no write; report counts per rule.
- [ ] Integration (PostgreSQL): apply updates both tables and the mapping, keeps set values; second apply changes nothing (AC-07, AC-08).
- [ ] Frontend (Vitest): CSV builder (BOM, quoting, columns).

## Definition Of Done

- [ ] `dotnet test` Release green: no failure outside `specs/test-baseline.md` and the env-only failures of clean `develop`.
- [ ] In `src/frontend`: lint, tests and build green for touched files.
- [ ] AC-01 – AC-10 checked; AC-11 by the owner (production dry-run sent before apply).
- [ ] PR to `develop`, merged; release per `docs/release/release-process.md`; dry-run result sent to the owner; apply only after the owner's OK.
