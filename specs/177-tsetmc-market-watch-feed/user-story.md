# User Story: TSETMC market watch feed — slice 1 (client, shadow comparison, share count)

## Feature Folder

`177-tsetmc-market-watch-feed`

## Layers / Area

Layers: backend (application, infrastructure, worker) | database | ops
Area: FinancialData

## Priority

P2

## Complexity

M (slice 1 of a feature of complexity L)

## Depends On

054, 167, 169 (released). Not blocked by the 167 change `final-session-read`.

## References

- `specs/177-tsetmc-market-watch-feed/design-proposal.md` (approved at Gate A on 2026-12-01): D1–D3, D5, D6, D8, slice 1 of D7
- `specs/177-tsetmc-market-watch-feed/evidence/` (three trimmed provider answers, used as parser fixtures)
- `docs/tsetmc-webservice-datasource.md`; `docs/domain-glossary.md` (new term: total shares)
- Data model: `FinancialIngestionDbContext`; `TradingInstrumentRow` (`TradingInstruments`), `IntradayTradeSnapshotRow`,
  `StockMarketSyncStateRow`, option order-book and price-band rows of 167/169
- Code: `TsetmcPollingWorker`, `TsetmcDirectFeedSyncService`, `TsetmcWebServiceModels`, `TsetmcValidationService` (earlier comparison pattern)
- Related: OQ-274 to OQ-277 (answered), OQ-100 (open, 033 change that will read the share count), BUG-079

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the owner,
I want the worker to read the TSETMC market watch beside the web service, record how the two agree, and store each company's share count,
so that prices can later be switched to the fresher source on evidence, and the share count is available to features that need it.

## Business Context

Prices, the option order book and the price band are read from the web service every 60 seconds. The market watch gives the same data
within seconds and without credentials, but it is unofficial and was only observed after the close. This slice proves the mapping on real
sessions without changing any stored price. The share count is not stored anywhere today.

## Scope

- Market watch client and parser for the full read, the delta read and the one-instrument read.
- In-memory session cursor with the full-read rules of D2 and the trading-date check of D3.
- Shadow comparison against what the web service stored, one summary row per comparison.
- Share count stored on `TradingInstruments` (D8), with a log-only check against the web service's `ZTitad`.
- Switches, start-up validation, logs, sync state, documentation.

## Out Of Scope

- Writing prices, latest quotes, order-book levels or price bands from the market watch (slices 2 and 3).
- Fallback between the sources (slice 2; in this slice a failed read is only counted and logged).
- Any API, page, prompt or answer that shows the share count; registered capital; history of share counts.
- Instruments not read intraday today (OQ-276).

## Functional Requirements

1. **Client.** `GetFullAsync`, `GetChangesAsync(h, r)` and `GetInstrumentDateAsync(insCode)` against `TsetmcMarketWatch:BaseUrl`
   (default `https://old.tsetmc.com/tsev2/data/`). Timeouts 30 s / 10 s / 10 s, gzip, generic User-Agent, no cookies kept, response capped
   at 8 MB, no retry.
2. **Parser.** Pure function from text to: price rows (26 or 10 fields), order-book levels (8 fields), `refid`, and per full-read row the
   price band, share count and instrument type. Persian digits and the Arabic `ي`/`ك` in names follow the existing symbol normalization.
   A whole answer is refused when it lacks five sections, `refid` is not a number, a full read has fewer than
   `MinimumFullReadInstruments` rows, or more than 1% of rows fail. A single bad row is skipped and counted.
3. **Cursor.** Holds the newest row per instrument, the levels per instrument, last `heven`, last `refid`, provider date and the time of
   the last full read. A full read happens at the first poll of the day's window, after a restart, after a refused or failed read, when
   the last stored read is older than `ReinitAfterSeconds`, and every `FullReadIntervalSeconds`. Otherwise a delta read with `h` and `r`
   rounded down to multiples of 5 and 25. A delta row of an unknown instrument is ignored. The cursor moves only after an accepted answer.
4. **Trading date.** After each full read the provider date is read for the instrument with the newest `heven`. If its `heven` is older
   than the full read's, or the answer is unreadable, the read is refused (changed in implementation; `tasks.md`, deviation 1). If the date is not today in Tehran, polling stops until the next day and one comparison row
   records it.
5. **Polling window.** Saturday to Wednesday 09:00–12:45 Tehran (`TsetmcMarketWatchWorker:SessionEndTehran`; 12:45 by the owner's
   request of 2026-12-01, see `tasks.md`) every `PollIntervalSeconds` (default 10). Comparisons are made until 12:30. On Thursday and Friday one
   full read with its date check at 09:00, nothing more.
6. **Shadow comparison.** Every `ShadowCompareIntervalSeconds` (default 60) in the window: the newest stored `IntradayTradeSnapshots` row
   of today per instrument (provider `TsetmcWebService`) is compared with the cursor.
   - Same time: closing price, last price, trade count, volume and value are compared; equal or different.
   - Different time: counted as "market watch newer" or "web service newer".
   - Instruments on one side only are counted, split into "traded today" and not.
   - Stored option order-book levels and today's price bands are compared the same way when they exist.
   - One row is stored with the counts, the read latency and at most 20 sample differences. Rows older than 30 days are removed once a day.
7. **Share count.** After each accepted full read, when `TotalSharesEnabled` is on: for every `TradingInstruments` row whose instrument
   code is in the answer and whose instrument is not an option or futures contract, `TotalShares` and `TotalSharesObservedAt` are set
   when the value is a positive whole number and differs from the stored one. A change of an existing value is logged with symbol, old
   and new value. No instrument row is created.
8. **Check against the web service.** The end-of-day instrument sync logs how many instruments have a stored `TotalShares` that differs
   from the `ZTitad` it received, with up to ten examples. It writes nothing.
9. **Switches.** `TsetmcMarketWatch:Enabled`, `ShadowEnabled`, `TotalSharesEnabled`, all default off. With `Enabled` off no request is made.
10. **Isolation.** The market watch runs in its own background service. Its failures and its duration cannot delay or stop
    `TsetmcPollingWorker`.

## Data / Schema

`FinancialIngestionDbContext`, one migration:

- `TradingInstruments`: add `TotalShares` (numeric, nullable) and `TotalSharesObservedAt` (timestamptz, nullable). No index.
- New table `MarketWatchShadowComparisons`: `Id`, `ComparedAt`, `TradingDate`, `ProviderDate`, `ReadKind`, `ReadDurationMs`,
  `InstrumentsRead`, `RowsSkipped`, `Matched`, `Equal`, `Different`, `MarketWatchNewer`, `WebServiceNewer`, `OnlyMarketWatch`,
  `OnlyWebService`, `BookLevelsCompared`, `BookLevelsDifferent`, `BandsCompared`, `BandsDifferent`, `SampleDifferences` (jsonb, at most
  20 entries). Index on `ComparedAt`.

No existing column or row changes meaning. Rollback: the migration's `Down` drops the two columns and the table.

## API (if any)

None. The owner reads the comparison with the query in `docs/sql-queries/` (task 6.3); the sync state appears in the existing admin
data activity list under `Tsetmc_MarketWatch`.

## AI Query Path (if any)

None.

## UI (if any)

None.

## Non-Functional Requirements

- One request per poll interval; interval settings below 10 seconds refuse to start.
- Every outbound call has the timeout of requirement 1; cancellation stops the service within one call.
- The cursor is bounded by the number of instruments (about 4,000 rows and 20,000 levels).
- Logs: one line per read (kind, rows, skipped, duration) at Debug, one line per comparison at Information, refused or failed reads at
  Warning with the reason, never the response body.
- No secret is involved; the base URL is configuration.

## Acceptance Criteria

- [x] AC-01: the parser turns the three samples in `evidence/` into the expected records; an answer cut at any section, one with a
  non-numeric `refid`, and a full read below the minimum are refused whole.
- [x] AC-02: a restart, a refused read, an old cursor and the full-read interval each cause a full read; the cursor does not move on a
  refused answer; `h` and `r` are rounded as specified.
- [x] AC-03: when the provider date is not today, polling stops for the day and one comparison row records the dates.
- [x] AC-04: with `Enabled` off no request is made; with `ShadowEnabled` on, no row of `IntradayTradeSnapshots`, `LatestMarketQuotes`,
  the option order book or the price band is written or changed by this slice.
- [x] AC-05: a comparison counts equal, different, newer-on-each-side and one-sided instruments correctly for a prepared set, and stores
  at most 20 samples.
- [x] AC-06: a market watch that fails or hangs does not delay the web-service polling.
- [x] AC-07 (D8, AC-10 of the design): after a full read the share count of shares and funds is stored; an option or futures contract
  gets none; an unchanged value does not touch the row; a changed value is logged.
- [x] AC-08: the migration applies and reverts on PostgreSQL; `has-pending-model-changes` reports none.
- [ ] AC-09 (owner, production): on three trading days the comparison shows at least 99.5% of matched rows equal, and the date check
  holds on a Thursday or Friday (OQ-277). Day 1 of 3, 2026-12-02: 99.993% (152,979 of 152,989 matched rows, 160 comparisons from
  09:24 Tehran); the date check had no mismatch on that trading day. Thursday or Friday not yet seen.
- [x] AC-10 (owner, production): for five symbols the stored share count equals the source's page. Confirmed by the owner on
  2026-12-02 for six: فملي, سصفها, تپسي, شصفها, درپاد, رپويا.

## Assumptions

- `z` of the market watch is the number of issued shares or units for shares and funds (seen for فولاد and خودرو; checked further by
  requirement 8 and AC-10).
- Options and futures can be told apart by the instrument type of the row (`yval` 304, 311, 312, 320, 321 in the sample) or by the
  stored option-contract table; the plan uses both and treats an unknown derivative-market type as "not a share".
- The production server can reach `old.tsetmc.com`. If not, AC-09 fails on the first day and nothing else is affected.
- The web service keeps running as today for the whole slice.
