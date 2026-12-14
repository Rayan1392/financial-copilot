# Tasks: Admin page to see and change fund and portfolio-line symbol mappings

Status: Gate A: Approved by Kamran on 2026-12-14 — plan proposed, Gate B not approved

## Feature Folder

`206-fund-symbol-mapping-admin`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 179 and its changes unresolved-backfill, unlisted-funds, fund-unit-names are released (v1.58–v1.67).
- [ ] Read `user-story.md`, `design-proposal.md` and the code it references.
- [x] OQ-531..534 answered (Gate A).

## Implementation Tasks

One PR to develop. No migration, no switch (admin-only page).

### 1. Decision kind "unmapped" (Application + Infrastructure)

- [ ] T1 `FundSecurityMapping` gets `Unmapped` (default false); `MappingJson` gets optional `Unmapped`; `ReadMapping`
      returns it; base-name inheritance unchanged (rights/retired names excluded).
- [ ] T2 `FundLineResolution.ResolveAsync`: names with an unmapped decision are decided and unresolved (no resolver);
      import preview reason «نگاشت آن را مدیر برداشته است».
- [ ] T3 `FundSymbolBackfill`: skip unmapped like `NoListedSymbol` (counted as `SkippedUnmapped` in the report).
- [ ] T4 Check rebuild/reprocess (`RebuildStoredFundReportsUseCase`, `ReprocessStoredFundReportsUseCase`) go through
      `FundLineResolution`; add a test that they keep an unmapped name unresolved.

### 2. Funds tab backend

- [ ] T5 `FundMappingFundsQuery` (Application port + EF reader): paged list, status (Mapped / NameDiffers / Unlisted)
      via a pure `FundMappingStatus.Of(fundName, officialName, instrumentName)`, counts per status, search.
- [ ] T6 `UnlinkFundUseCase` in `FundAdminUseCases`: clears instrument and symbol, keeps old symbol as Codal symbol or
      alias (pure rule `FundUnlinkRule`), audit, `FundsChanged()`.

### 3. Securities tab backend

- [ ] T7 `IFundSecurityMappingStore` (Application port) + `EfCoreFundSecurityMappingStore`: grouped paged list (SQL
      GROUP BY on `FundEquityPeriodActivities` joined to active reports, left-joined saved decisions), source rule in a
      pure `FundSecuritySource.Of(decision, hasInstrument)`, detail (holders, variants), preview counts.
- [ ] T8 `ChangeFundSecurityMappingUseCase`: validate (instrument exists, version), compute affected names (name +
      inheriting variants without own decision), for `Automatic` run `FundLineResolution` for those names, then one
      store call that in one transaction under the backfill advisory lock updates activities + snapshots, upserts or
      deletes the decision, writes the audit row; then `FundsChanged()`.
- [ ] T9 `AdminFundMappingController` (`api/v1/admin/fund-mapping`, DataAdmin, AuthenticatedActor): six routes,
      Persian problem messages (404 / 409 / 400), body validation, page clamp.

### 4. Frontend

- [ ] T10 Client `fund-mapping-client.ts` (typed requests/responses) in `src/frontend/src/integrations/financial-copilot/`.
- [ ] T11 `fund-mapping-page.tsx`: tabs, funds table + drawer (reuse `FundInstrumentPicker`, existing PUT), securities
      table + drawer (actions, preview line, confirm), pure labels/status maps in `src/frontend/src/lib/fund-portfolio/fund-mapping.ts`.
- [ ] T12 Route `admin_.data.fund-mapping.tsx`, menu row in `data-management-shell.tsx`.
- [ ] T13 Screenshots desktop + phone, light + dark, into `/mnt/project-files/fund-mapping-admin/` for the owner.

### 5. Docs and release notes

- [ ] T14 `specs/README.md` index row; short section in the fund portfolio admin doc (`docs/` file used by 179) on
      decision kinds and how to undo; `specs/backlog.md`: market ETFs without fund record, rule column, bulk actions.
- [ ] T15 CHANGELOG `[Unreleased]` Persian line «صفحهٔ نگاشت صندوق‌ها در مدیریت: دیدن و تغییر یا حذف نماد صندوق‌ها و
      اقلام پرتفوی آن‌ها».

## Tests

- [ ] Unit: `FundMappingStatus`, `FundUnlinkRule`, `FundSecuritySource`, `ReadMapping` with/without `unmapped`,
      `FundLineResolution` skips resolver for unmapped, backfill skips unmapped, rebuild keeps unmapped.
- [ ] Unit over SQLite (pattern of existing fund store tests): list grouping/counts/multiple flag; preview = applied
      counts (AC-5); decision kinds Instrument / Unmapped / NoListedSymbol / Automatic (AC-6..8); stale version 409 (AC-9);
      audit rows (AC-10); unlink keeps old symbol (AC-3).
- [ ] Architecture tests stay green (new controller only talks to Application ports).
- [ ] Vitest: `fund-mapping.test.ts` (labels, filters → query string), `fund-mapping-page.test.tsx` (renders both tabs,
      drawer actions call the client).
- [ ] Local check of the list query against the prod restore (Docker 5433) if available to the owner; otherwise note it.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] No migration: `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports none.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no new error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] Reference docs updated (T14).
- [ ] CHANGELOG line (T15).
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
