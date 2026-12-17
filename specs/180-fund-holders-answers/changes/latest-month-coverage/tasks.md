# Tasks: fund holders answers agree when the newest report month is thin (BUG-169)

Status: Gate A: Approved by Kamran on 2026-12-17 — plan proposed, Gate B not approved

## Feature Folder

`180-fund-holders-answers/changes/latest-month-coverage`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (180 released).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-605/606 answered at Gate A).

## Implementation Tasks

### 1. Month coverage policy (Application, pure)

- [ ] T1 `FundReportMonthCoverage` in `FundPortfolio/Holders`: input = report months newest first with their fund counts;
      `FullMonthShare = 0.5m`; marks each month full/partial; `Window(months, n)` = newer partial months + n months from
      the newest full month back. Unit tests: thin newest month, thin older month, exactly half, all full, single month.
- [ ] T2 `FundHoldersMonth` gets `bool IsPartial = false` (optional, so existing callers and stored JSON keep working).

### 2. Query

- [ ] T3 `EfCoreFundHoldersQuery.ReadAsync`: count distinct funds per report month over the newest six months (one
      grouped query on `FundPortfolioReports`), apply T1, read the window as today. `months` keeps its meaning (full
      months asked for).
- [ ] T4 `EfCoreGreenValueFundBuyersQuery` (184): use the newest full month of the source instead of `Months[0]`.

### 3. Card and text

- [ ] T5 `FundHoldersCardBuilder`: `FundsInLatestMonth` → funds of the newest full month; new `Basis` list
      (month, jalali, partial, funds whose newest report is that month); `FiledLatestMonth` = filed the newest full month
      or a newer one. Holders/lists logic unchanged (already per fund).
- [ ] T6 `FundHoldersTextComposer`: basis sentence, partial-month notes, window label «آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵»;
      `NoFundHolds` takes the window's fund count and the basis. Use case passes them.

### 4. Web card and picture

- [ ] T7 `lib/chat/fund-holders.ts`: optional `isPartial` on months/perMonth, optional `basis`; parser tolerates old cards.
- [ ] T8 `fund-holders-card.tsx`: «ناقص» on partial month bars, basis line in the footer (replacing «… ۱۹ صندوق گزارش آذر
      را دارند» when a partial month exists), `whitespace-nowrap` on the list count and hint, heading row grows
      (no fixed `min-h-8` clipping), hint hidden for an empty list.
- [ ] T9 Render the card picture (light/dark, Telegram width) and the web card at 360 px and desktop from a شگل-shaped
      fixture; screenshots to `/mnt/project-files/fund-holders-latest-month/`.

## Tests

- [ ] Unit: T1 policy; `FundHolders180Tests` new cases for AC-1, AC-2, AC-5; `GreenValueBuyers184Tests` for AC-7.
- [ ] Integration: `FundHolders180PostgreSqlTests` case with a thin newest month (AC-1, AC-3).
- [ ] Frontend: `fund-holders-card.test.tsx` partial-month label, basis line, empty-list hint, old card JSON.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build`, `npm run build:telegram-image` green; typecheck adds no error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/bugs.md` BUG-169 row updated; `specs/README.md` change entry.
- [ ] `CHANGELOG.md` `[Unreleased]` Fixed line (Persian).
- [ ] No migration, no config switch, no gateway change.
