# User Story: Funds table redesign and live Codal progress

## Feature Folder

`179-fund-portfolio-answers/changes/funds-table-redesign`

## Layers / Area

Layers: backend | database | frontend
Area: FinancialData | Administration

## Priority

P2

## Complexity

M

## Depends On

179-fund-portfolio-answers (changes `codal-fetch`, `codal-fetch-schedule`)

## References

- `specs/179-fund-portfolio-answers/changes/funds-table-redesign/design-proposal.md` (approved at Gate A)
- `specs/179-fund-portfolio-answers/changes/codal-fetch/` and `codal-fetch-schedule/`
- Data model: `FinancialProviderDbContext`, `FundPortfolioCodalFetchRunRow` (`FundPortfolioCodalFetchPersistence.cs`)
- Code: `src/frontend/src/components/admin/fund-portfolio-admin-page.tsx`, `codal-fetch-panel.tsx`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a data admin,
I want the «صندوق‌ها» table on `/admin/fund-portfolio` to show how many funds there are, in pages I can search and sort,
and to follow a running «دریافت از کدال»,
so that I can find a fund quickly and see which fund and month is being fetched and when the fetch ends.

## Scope

- The «صندوق‌ها» table only: total count, search, sortable columns, pages of 10/25/50, loading/empty/no-match states.
- The run records its current Codal symbol, the month of the letter being read, and symbols total/done.
- While a run is active, and after it ends until closed, the table shows a progress strip and a «دریافت از کدال» column,
  and reloads after each stored report and when the run ends.

## Out Of Scope

- Any other part of the page (import steps, the Codal panel's controls and results table).
- Server-side paging of `GET /api/v1/admin/funds`.

## Acceptance Criteria

- AC-01 The table shows the total number of funds and, with a search, «n از total صندوق».
- AC-02 Pages of 10/25/50 rows with «نمایش a تا b از n» and working previous/next/page buttons; the size is remembered.
- AC-03 Search by symbol, name or alias (Arabic ی/ک ignored); sort by each column in both directions.
- AC-04 During a Codal run the table names the fund and month being fetched now and marks the funds done with their month
  and outcome, the funds still queued, and the funds with nothing new; months and last month update after each stored
  report without a page reload.
- AC-05 When the run ends the table says so, with the number of stored and attention rows.
- AC-06 Nothing else on the page changes.

## Assumptions

- The number of funds stays in the hundreds, so paging the already loaded list in the browser is enough.
- The fund order of a run is the ordinal order of the distinct Codal symbols in scope (as `CodalFetchRunner` does today).
