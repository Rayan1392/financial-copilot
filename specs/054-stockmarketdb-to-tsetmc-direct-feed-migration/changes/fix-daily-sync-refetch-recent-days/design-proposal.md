# Design Proposal: Daily trades and index sync fetch the latest stored days again (BUG-058)

Status: Gate A: Approved by the owner on 2026-11-29 («گیت A و B را تأیید می‌کنم، پیاده‌سازی کن»)

## Feature Folder   `054-stockmarketdb-to-tsetmc-direct-feed-migration/changes/fix-daily-sync-refetch-recent-days`
## Layers / Area    backend · FinancialData
## Priority         P1
## Complexity       S
## Depends On       None
## References       `specs/bugs.md` (BUG-058), `docs/tsetmc-webservice-datasource.md`, `TsetmcDirectFeedSyncService.cs`, `TsetmcWebServiceOptions.cs`, `TsetmcPollingWorker.cs`

## Defect

The Feature 169 coverage output of 2026-11-29 showed 13 option underlyings without a daily trade row for 2026-11-28
(1405/09/07). The owner confirmed that دوایکس and موج traded that day. A manual daily trades sync did not add the rows.

`SynchronizeDailyTradesAsync` starts at the newest stored `TradingDate` of the provider plus one day. Once any
instrument has a row for a date, that date is never requested again, so a date stored from an incomplete
`TradeOneDay` answer stays incomplete. Two paths lead there:

- The worker runs the end-of-day sync once, at 17:00 Tehran (20:00 on Wednesday). If TSETMC has not finished the day
  at that moment, the partial answer is kept.
- A sync called during the session also fetches the current day, so the partial day is stored and skipped later.

A failed flow throws and stores nothing for the date, so the 2026-11-28 gap came from an incomplete answer, not from a
failed call. Why TSETMC answered incompletely is not known.

`SynchronizeDailyIndicesAsync` has the same newest-date-plus-one start.

## Proposed correction

1. Each daily trades sync starts at the oldest of the last *N* distinct stored trading dates (default *N* = 3) instead of
   the day after the newest one. Those dates are requested again together with the new ones. Rows are upserted by
   (instrument, trading date) (`ExternalTradeId`), so existing rows are updated and missing rows are added; no
   duplicates.
2. The daily index sync does the same with its stored index dates (upsert by instrument and date already exists).
3. *N* is `TsetmcWebService:DailyRefetchTradingDays` (default 3, allowed 0–30; 0 restores the old behaviour). No new
   required configuration.
4. Each fetched date is logged with its row count per flow, so an incomplete day can be seen in the logs.

No material design change: this restores the expected behaviour that the stored daily history matches the provider's
daily data. The first sync after the deploy repairs 2026-11-28, which is within the last three stored dates.

## Not changed

- No schema change and no migration.
- The end-of-day time, the fetched flows and the per-row mapping stay as they are.
- Days older than the refetch window are not repaired automatically. If the owner finds older incomplete days, a
  date-range parameter for the manual sync is a separate change.

## Effects and risks

- About 8 × 3 = 24 extra `TradeOneDay` calls and 3 extra `IndexB2` calls per run. The end-of-day run happens once a day.
- `RowsPersisted` in the sync result counts updated rows of refetched days as well.
- Refetched rows get a new `SourceInsertedAt` and the latest quote is upserted again with the same values.
- If TSETMC were to answer a refetched past day with fewer rows, existing rows stay (upsert never deletes).

## Alternatives considered

- Detect incomplete days by comparing row counts with the previous day: needs a threshold that varies by day and still
  needs a refetch path. Logging the counts gives the visibility without a guessed rule.
- Run the end-of-day sync later: does not repair a day stored by a manual call during the session, and TSETMC's
  completion time is not known.
- Delete the incomplete day and sync again: a one-off production workaround, not a fix.
