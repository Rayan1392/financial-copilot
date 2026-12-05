# Tasks: portfolio-accuracy

Status: Gate B: Approved by Kamran on 2026-12-05 (decision card «تأیید Gate B»)

## Feature Folder

`179-fund-portfolio-answers/changes/portfolio-accuracy` — design in [design-proposal.md](design-proposal.md), scope and
acceptance criteria in [user-story.md](user-story.md).

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] `unresolved-backfill` (branch `claude/project-thread-0rz19m`) merged to develop; this branch rebased on it
  (`FundSecurityNameRules.Clean`, `FundSecurityResolver`). Until then tasks 1–4 run on a branch stacked on it.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### PR 1 — backend (one PR to develop)

- [x] 0. Characterization: golden fixture `tests/FinancialCopilot.UnitTests/Fixtures/FundPortfolio/ebtekar-1405-08.xlsx`;
  a test that records the **current** card figures (before values for Gate C), kept as a note in the Gate C report and
  then replaced by the new assertions.
- [x] 1. Domain: `FundInstrumentKindRule` uses `FundSecurityNameRules.Clean(name).IsRights`; `FundPositionMovement`
  (value object) with end state, events, cause, percents, unexplained quantity; `FundIssuerKey`. Unit tests (AC-03,
  AC-08, AC-10, AC-11 rules).
- [x] 2. Reader: «افزایش سرمایه» / «سهام جایزه» / «تجزیه» column → `FundDisclosureLine.CapitalIncreaseQuantity`;
  reconciliation includes it; profile v3. Reader tests on the golden file (46 lines, all reconcile) and on existing
  fixtures (no regression).
- [x] 3. Import: `FundLineResolution` calls `FundSecurityResolver` (rights / retired rules) — if the backfill already did,
  only verify; store writes `KnownCorporateActionAdjustment`, evidence keys, classification from `FundPositionMovement`.
- [x] 4. Card: `FundPortfolioStoredLine` gains `CapitalIncreaseQuantity`, `IssuerKey`, `IsRetiredSymbol`; grouping by
  instrument + kind; `FundIdentifierTransfer` rule (evidence a/b); payload: concentrations, `ClosedWithinPeriod`,
  per-holding movement fields, new counts, `DataQuality`, `Mix.EquityIncludesRights`, transfer note. Catalog read adds
  ISIN issuer code / CompanyId (`FundInstrumentRef`). Application tests with fakes.
- [x] 5. Text: `FundAmountFormat` (C#) + shared fixture `tests/fixtures/fund-amount-format.json`; composer lines for
  both concentrations, round trips, corporate actions, transfers. Tests.
- [x] 6. Reprocess: `ReprocessStoredFundReportsUseCase` (Application) + `IFundReportReprocessStore` (Infrastructure, EF):
  dry-run / apply, advisory lock, per-report transaction, audit row, `FundsChanged()`, structured logs; endpoint
  `POST /api/v1/admin/fund-portfolio-imports/reprocess` (Admin, 120 s). PostgreSQL tests (AC-12).
- [x] 7. Golden end-to-end integration test (PostgreSQL): import the golden workbook with a test catalog
  (شگل/شگلح/کاریز/… rows by ISIN), build the card and the text, assert AC-01–AC-09, AC-13.
- [x] 8. Docs: `docs/` fund-portfolio sections (movement model, concentrations, reprocess), `specs/README.md`, OQ rows,
  BUG-107 status, backlog entry for features 105–108; CHANGELOG `[Unreleased]` Persian line.

Progress notes (2026-12-05): task 0's before values (develop v1.57.0, same catalog) are in
`/mnt/project-files/portfolio-accuracy/before-develop-v1.57.0.txt` and equal the owner's figures (33 / 66.1%, شگل 57 M, رپویا
+1300%). Task 3: `FundIdentityGuard` keeps rights lines off the share and retired-symbol lines off name matches today; the
rights-row rule (base symbol + «ح») arrives with `unresolved-backfill`'s `FundSecurityResolver` — until then a rights line
without a saved mapping stays unresolved, separate, of kind rights.

### PR 2 — frontend (one PR to develop, after PR 1)

- [x] 9. `formatFundAmount` / weight wording in `lib/format/fund-portfolio.ts` reading the shared fixture in Vitest;
  replace `billionToman` uses in the card and changes board; units from the formatter.
- [x] 10. Card: two concentration tiles with hints, «معاملات بسته‌شده طی دوره» block, cause chips and wording, transfer
  details, mix label; types in `lib/chat/fund-portfolio.ts`; answer picture (`picture-top-part`) keeps working.
- [x] 11. Admin: «بازپردازش گزارش‌های ذخیره‌شده» section (dry-run table, CSV, confirm + apply) beside the backfill.
- [x] 12. Vitest for 9–11; CHANGELOG line.

### Release and Gate C

- [ ] 13. Merge PR 1 → PR 2 into develop, release per `docs/release/release-process.md` (owner pushes the tag with the
  exact prod sha).
- [ ] 14. Owner runs the reprocess dry-run on production; I report counts and needs-review; owner OKs apply.
- [ ] 15. Gate C: Ebtekar Aban 1405 card from production — table of official / before / after / residual / pass; same
  check for ≥ 3 other funds (read through the linked browser or admin page).

## Tests

- [ ] Unit: Domain rules, reader, resolver use, card builder, composer, formatter fixture, reprocess use case.
- [ ] Integration (PostgreSQL): golden end-to-end, reprocess idempotency.
- [ ] Architecture tests unchanged and green.
- [x] Frontend Vitest for the formatter, card blocks and admin section.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialProviderDbContext` reports none (no schema change).
- [x] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds nothing beyond the baseline.
  Touched files lint clean (the repo-wide `npm run lint` already reports ~1,100 prettier problems in other files);
  Vitest 1408 pass, 3 fail identically on develop (markdown-message, monthly-product-trend-chart, fa-terminology).
- [ ] AC-01–AC-14 checked.
- [ ] Reference docs updated; Persian CHANGELOG lines under `[Unreleased]`.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
