# User Story: Top movers from the latest session only (BUG-082)

## Feature Folder

`033-frontend-usage-watchlist-market-summary/changes/top-movers-latest-session`

## Layers / Area

Layers: backend
Area: FinancialData

## Priority

P1

## Complexity

S

## Depends On

None

## References

- `specs/bugs.md` BUG-082 (owner screenshot 2026-12-02)
- `specs/open-questions.md` OQ-289 (answered: A)
- `specs/033-frontend-usage-watchlist-market-summary/user-story.md` (`GET /api/v1/market/summary` returns top movers)
- Code: `MarketSummaryService` (`src/backend/FinancialCopilot.Infrastructure/Financial/MarketViews/MarketViewServices.cs`),
  `UpsertLatestQuote` in `StockMarketDbSyncService` and `TsetmcDirectFeedSyncService`
- Data model: `FinancialIngestionDbContext` — `LatestMarketQuotes`, `DailyInstrumentTrades`, `TradingInstruments`,
  `NoavaranEligibleCompanies`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a user reading «وضعیت کلی بازار»,
I want «بیشترین رشد» and «بیشترین افت» to list the companies that moved most in the latest trading session,
so that the panel tells me what the market did today, not what a halted company did days ago.

## Business Context

The owner saw شسم (+14000%, starred «داده قدیمی») stay first in «بیشترین رشد» for several days, and the losers
were not the day's losers. Two causes:

1. The summary ranks the newest quote of every listed company whatever its trading session, so a company that did
   not trade keeps its last change in the ranking. شسم's +14000% is its first trading day as a new listing: the
   previous price TSETMC gives is the 1,000-rial nominal value (141,000 / 141 = 1,000).
2. The latest-quote projection never lets a `Daily` row replace an `Intraday` row, even when the daily row belongs to a
   later session. The comment says this protection is for a *previous* session only. The local database holds 1852
   intraday rows stuck on 2026-11-18 while daily rows for 2026-11-21 exist.

## Scope

- A. The summary ranks only quotes of the latest trading session present among listed companies' quotes, and leaves
  out a company on its first trading day (OQ-289 = A).
- B. The latest-quote projection keeps the quote of the newest trading session. Within one session the existing order
  stays: an intraday quote is not replaced by a daily one; a daily one is replaced by an intraday one; for the same
  kind the newer `AsOf` wins. A quote of an older session never replaces one of a newer session.

## Out Of Scope

- Frontend changes: the «داده قدیمی» star stays as a guard.
- Repairing rows already stuck in production: the next sync of each instrument replaces them under rule B.
- Other readers of `LatestMarketQuotes` (option chain, practice, trackers); they gain fresher rows through B only.

## Functional Requirements

1. The latest session is the greatest `TradingDate` among listed companies' quotes (after the existing company/ticker
   join and one quote per company).
2. Only quotes with that `TradingDate` are ranked; gainers have change > 0, losers change < 0, `TopMoverCount` each.
3. A company is on its first trading day when its instrument has no `DailyInstrumentTrades` row with `Volume > 0`
   before the latest session. Such a company is not ranked. When no candidate has any earlier traded day (history not
   loaded), the rule is not applied, so the list does not empty itself.
4. The projection replacement rule (Scope B) lives in one place and is used by both sync services.

## Data / Schema

No schema change, no migration. Reads `DailyInstrumentTrades` through the existing
`(TradingInstrumentId, TradingDate)` index.

## API (if any)

`GET /api/v1/market/summary`: contract unchanged; `topGainers` / `topLosers` contents change as above.

## Non-Functional Requirements

One extra bounded query (candidate instruments of one session) per cache miss; the summary stays cached
(`SummaryCacheSeconds`).

## Acceptance Criteria

- [ ] AC-01: A company whose newest quote belongs to an older session than the latest session is in neither list.
- [ ] AC-02: A company on its first trading day (no earlier traded day) is in neither list; one with an earlier traded
  day is ranked.
- [ ] AC-03: When no candidate has earlier trade history, the lists are ranked without the first-trading-day rule.
- [ ] AC-04: A `Daily` quote of a later session replaces an `Intraday` quote of an earlier session in both sync
  services.
- [ ] AC-05: An older-session quote (daily or intraday) never replaces a newer-session quote; within one session the
  intraday-over-daily order is unchanged.
- [ ] AC-06: Existing market summary, watchlist and sync tests stay green.
- [ ] AC-07 (owner, production): on a trading day «بیشترین رشد / بیشترین افت» show only today's companies, no
  starred rows, and no first-day listing.

## Assumptions

- The first traded day of a new listing has no earlier `DailyInstrumentTrades` row with volume; production history
  starts 2026-06-01 locally and covers all 813 current company quotes there.
- History is checked for the instrument of the company's ranked quote. A company that moves to a new instrument
  (for example a new market) is treated as new for that one day; accepted as rare and harmless.
