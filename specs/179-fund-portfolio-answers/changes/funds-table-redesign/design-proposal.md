# Funds table redesign and live Codal progress

Status: Gate A: Approved by Kamran on 2026-12-04 (decision card «تأیید طرح و برنامه», which approved the design and the plan together)

Change `funds-table-redesign` of Feature 179. Requested by Kamran on 2026-12-04 (admin «پرتفوی صندوق‌ها», `/admin/fund-portfolio`).

## Request

1. The «صندوق‌ها» table at the bottom of `/admin/fund-portfolio` has no pagination and no total count. Redesign only this
   table: professional, easy to use, good looking. Nothing else on the page changes.
2. While «دریافت از کدال» runs (button or schedule), the table refreshes after each fund's data is fetched, so the admin
   sees which fund and which month is being fetched now, and sees when the run ends.

## Discovery

- `FundsTable` (`src/frontend/src/components/admin/fund-portfolio-admin-page.tsx`) renders every row of
  `GET /api/v1/admin/funds` (all funds, unpaged) in a plain table: symbol, name, months on file, last month, unresolved
  lines. The list is loaded once and again only when a manual import is confirmed or a Codal run ends with a stored report.
- `CodalFetchPanel` polls `GET …/fund-portfolio-codal/runs/{id}` every 3 s while a run is active. A run returns its
  finished items only; nothing says what the server is working on now.
- `CodalFetchCycle.ExecuteAsync` walks the in-scope Codal symbols in ordinal order, then each symbol's letters (one letter =
  one month, possibly several workbooks for umbrella funds). It saves each item as it finishes and updates
  `LettersSeen/AttachmentsSeen` after each letter (`RenewLeaseAsync`).
- The number of funds is tens to low hundreds: client-side paging of the existing list is enough; the API stays unpaged.
- `src/frontend/src/components/ui/pagination.tsx` (shadcn) exists and can be reused.

## Design

### A. The table (frontend only, extracted to `fund-portfolio-funds-table.tsx`)

- Header: title «صندوق‌ها» with the total count («۴۲ صندوق»), and a search box (symbol, name, alias). With a search the
  count reads «۵ از ۴۲ صندوق».
- Sortable columns (click the header; arrow shows the direction): نماد، صندوق، ماه‌های ثبت‌شده، آخرین ماه، بی‌نماد.
  Default sort: symbol (Persian collation).
- Cells: the symbol is a link to the fund page, the official name with the report name in small muted text when they
  differ, last month as Jalali label, unresolved lines as an amber badge when > 0 and «—» when 0.
- Pagination under the table: «نمایش ۱ تا ۱۰ از ۴۲», page numbers with ellipsis, previous/next, and page size 10/25/50
  (default 10, remembered in the browser). Search or sort returns to page 1; a reload keeps the current page when it still
  exists.
- Hover and zebra rows, sticky header, empty, loading (skeleton rows) and error states; RTL; scrolls horizontally on phones.

### B. Live Codal progress in the table

- Backend: the run records what it is working on. Before each letter, the cycle stores `CurrentCodalSymbol`,
  `CurrentPeriodEndJalali`, `SymbolsTotal` and `SymbolsDone` on the run; finishing the run clears the two «current»
  fields. The run DTO exposes them. One migration adds four nullable/int columns to the runs table; no data change.
- `CodalFetchPanel` gets one optional callback `onProgress(view)` (no visible change to the panel). The page passes the
  run view to the table and reloads the funds list each time the run stores a new report (an `Imported`/`Replaced` item
  that was not there at the previous poll) and once when the run ends.
- While a run is active, or for the latest run until the page is reloaded, the table shows:
  - A strip above the rows: «در حال دریافت از کدال: رویین — صورت وضعیت آذر ۱۴۰۵ (صندوق ۳ از ۱۲)» with a spinner; when the
    run ends: «دریافت از کدال تمام شد: ۵ گزارش ثبت شد، ۲ نیازمند بررسی» (or the stop reason), in the run's tone.
  - A «دریافت از کدال» column: the current fund's row is highlighted with «در حال دریافت · آذر ۱۴۰۵»; funds done in this
    run show «ثبت شد · آذر ۱۴۰۵» (green), «تکراری»/«ماه موجود» (muted) or a warning; funds not reached yet show «در صف».
    Funds without a Codal symbol show «—». The current fund is found by mapping `CurrentCodalSymbol` to funds through
    `GET …/fund-portfolio-codal/funds` (`effectiveCodalSymbol`); an umbrella symbol highlights all its funds.
  - A shortcut «برو به صندوق در حال دریافت» jumps to the page that holds the current row (the table does not jump by itself).

### Alternative (not recommended): no backend change

Show only finished funds per month and «در صف» for the rest, without naming the fund being fetched now. It needs no
migration, but it cannot answer «which fund is being fetched now», which is the request.

## Out of scope

- Anything else on the page (import steps, the Codal panel's own table and controls).
- Server-side paging of `GET /api/v1/admin/funds`.

## Risks

- One extra small `UPDATE` per letter on the runs table (already one per letter for the lease): negligible.
- Polling stays at 3 s; the funds reload happens only when a new report was stored, so a run of 100 funds costs at most
  about 100 extra list loads.

## Plan (for Gate B)

1. Application: `CodalFetchRun` gains `CurrentCodalSymbol`, `CurrentPeriodEndJalali`, `SymbolsTotal`, `SymbolsDone`;
   `ICodalFetchStore.MarkProgressAsync`; `ExecuteAsync` sets them before each letter; `FinishAsync` clears the current
   fields. Unit tests with the existing fakes (progress set per letter, cleared at the end, also on a stop).
2. Infrastructure: entity mapping, migration `Change179CodalRunProgress`, `EfCoreCodalFetchStore.MarkProgressAsync`;
   controller DTO fields.
3. Frontend: client types; `fund-portfolio-funds-table.tsx` (search, sort, pagination, states, Codal column and strip);
   `CodalFetchPanel.onProgress`; page wiring and reload per stored report.
4. Tests: Vitest for the table (count, search, sort, paging, page size, current row, finished strip) and for the reload
   per stored report; `dotnet build/test -c Release` for the backend.
5. Docs: CHANGELOG `[Unreleased]` Persian note; `specs/179-fund-portfolio-answers/changes/funds-table-redesign/`
   `user-story.md` and `tasks.md`.

Acceptance criteria:

- AC-01 The table shows the total number of funds and, with a search, «n از total».
- AC-02 Pages of 10/25/50 rows with «نمایش a تا b از n» and working previous/next/page buttons.
- AC-03 Search by symbol or name; sort by each column in both directions.
- AC-04 During a Codal run the table names the fund and month being fetched now and marks the funds done, with their
  month and outcome; the funds' columns (months, last month) update after each stored report without a page reload.
- AC-05 When the run ends the table says so with the counts of stored and attention rows.
- AC-06 Nothing else on the page changes.
