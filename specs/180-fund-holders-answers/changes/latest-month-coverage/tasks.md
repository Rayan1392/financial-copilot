# Tasks: fund holders answers agree when the newest report month is thin (BUG-169)

Status: Gate A: Approved by Kamran on 2026-12-17 09:29 UTC; Gate B: Approved by Kamran on 2026-12-17 09:55 UTC (card «تأیید با خریداران سه‌سبز (۱۸۴)»)

## Feature Folder

`180-fund-holders-answers/changes/latest-month-coverage`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (180 released).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-605/606 answered at Gate A).

## Implementation Tasks

### 1. Month coverage policy (Application, pure)

- [x] T1 `FundReportMonthCoverage` in `FundPortfolio/Holders`: input = report months newest first with their fund counts;
      `FullMonthShare = 0.5m`; marks each month full/partial; `Window(months, n)` = newer partial months + n months from
      the newest full month back. Unit tests: thin newest month, thin older month, exactly half, all full, single month.
- [x] T2 `FundHoldersMonth` gets `bool IsPartial = false` (optional, so existing callers and stored JSON keep working).

### 2. Query

- [x] T3 `EfCoreFundHoldersQuery.ReadAsync`: count distinct funds per report month over the newest six months (one
      grouped query on `FundPortfolioReports`), apply T1, read the window as today. `months` keeps its meaning (full
      months asked for).
- [x] T4 `EfCoreGreenValueFundBuyersQuery` (184): use the newest full month of the source instead of `Months[0]`.

### 3. Card and text

- [x] T5 `FundHoldersCardBuilder`: `FundsInLatestMonth` → funds of the newest full month; new `Basis` list
      (month, jalali, partial, funds whose newest report is that month); `FiledLatestMonth` = filed the newest full month
      or a newer one. Holders/lists logic unchanged (already per fund).
- [x] T6 `FundHoldersTextComposer`: basis sentence, partial-month notes, window label «آبان ۱۴۰۵ و گزارش‌های آذر ۱۴۰۵»;
      `NoFundHolds` takes the window's fund count and the basis. Use case passes them.

### 4. Web card and picture

- [x] T7 `lib/chat/fund-holders.ts`: optional `isPartial` on months/perMonth, optional `basis`; parser tolerates old cards.
- [x] T8 `fund-holders-card.tsx`: «ناقص» on partial month bars, basis line in the footer (replacing «… ۱۹ صندوق گزارش آذر
      را دارند» when a partial month exists), `whitespace-nowrap` on the list count and hint, heading row grows
      (no fixed `min-h-8` clipping), hint hidden for an empty list.
- [x] T9 Render the card picture (light/dark, Telegram width) and the web card at 360 px and desktop from a شگل-shaped
      fixture; screenshots to `/mnt/project-files/fund-holders-latest-month/`.

## Tests

- [x] Unit: T1 policy; `FundHolders180Tests` new cases for AC-1, AC-2, AC-5; `GreenValueBuyers184Tests` for AC-7.
- [x] Integration: `FundHolders180PostgreSqlTests` case with a thin newest month (AC-1, AC-3).
- [x] Frontend: `fund-holders-card.test.tsx` partial-month label, basis line, empty-list hint, old card JSON.

## Definition Of Done

- [x] `dotnet test` unit suite: 9533 passed, 4 failed (2 `Feature141DeveloperUat…` in the baseline; 2 `TelegramAssistantResponseRenderer089Tests` fail on develop too). Integration: the 180/184 PostgreSQL and E2E tests pass; the full integration suite was not run here.
- [x] In `src/frontend`: eslint on the changed files, `npm run build`, `npm run build:telegram-image` green; `npm run test` 1875 passed, 3 failed (markdown-message, monthly-product-trend-chart, fa-terminology), the same 3 fail on develop; typecheck: no error in the changed files.
- [x] Acceptance criteria in `user-story.md` all checked.
- [x] `specs/bugs.md` BUG-169 row updated; `specs/README.md` change entry.
- [x] `CHANGELOG.md` `[Unreleased]` Fixed line (Persian).
- [x] No migration, no config switch, no gateway change.

## Report

Done 2026-12-17. Picture check: `/mnt/project-files/fund-holders-latest-month/picture-after-shegel.png` (rendered with the
Telegram picture bundle from a شگل-shaped card; the list counts stay on their row). Deviation: `whitespace-nowrap` is applied
in the picture only, because the web card's 360 px test forbids it and the web layout did not wrap.
