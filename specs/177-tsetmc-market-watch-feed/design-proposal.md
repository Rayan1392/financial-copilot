# TSETMC market watch as the intraday source for prices, option order book and price band

Status: Gate A: Approved by the owner on 2026-12-01 («با همه پیشنهادات موافقم، Gate A تأیید»; OQ-274 to OQ-277 = agent's proposals; the owner added the share count, D8)

## Feature Folder   `177-tsetmc-market-watch-feed`
## Layers / Area    backend (infrastructure, worker) · ops · FinancialData
## Priority         P2
## Complexity       L
## Depends On       054, 167, 169 (released); 167 change `final-session-read` (Gate A approved, not implemented)
## References       `docs/tsetmc-webservice-datasource.md`, `TsetmcDirectFeedSyncService`, `TsetmcOptionFeedSyncService`, `TsetmcInstrumentStateSyncService`, `TsetmcPollingWorker`, BUG-079, `evidence/` in this folder

## Request

Owner, 2026-12-01: «میخوام قیمتها رو از سرویس های خود TSETMC که بصورت Rest هست بگیرم … بتونیم جایگزین قیمتهایی که الان داریم از وب سرویس های
TSETMC میگیریم جایگزین کنیم». After the mapping was shown, the owner agreed with the direction: the market watch becomes the source of
intraday prices, the order book and the price band; the web service stays for everything else.

Owner, 2026-12-01, with the Gate A approval: «یک دیتایی که الان در وب سرویس نیست و برای من مهم هست تعداد سهام شرکت هست (یا سرمایه شرکت)
اگر این دیتا هست دریافت کن و ذخیره کن». Added as D8.

## 1. Findings

Measured on 2026-12-01 at 17:48 Tehran, after the equity session. Field names are taken from the page's own script (`MarketWatchPlus`
in `tsev2/res/loader.aspx?t=p`), not guessed. Trimmed samples are in `evidence/`.

1. **Two calls, one text format.** `MarketWatchInit.aspx?h=0&r=0` returns everything (1.4 MB, 450 KB gzip, 3,954 instruments, 18,542
   order-book levels). `MarketWatchPlus.aspx?h=<time>&r=<refid>` returns what changed. Sections are split by `@`, rows by `;`, fields by `,`:
   0 message counters, 1 market summary (Init only), 2 prices, 3 order-book levels, 4 `refid`.
2. **Price row, Init (26 fields):** `inscode, iid, l18, l30, heven, pf, pc, pl, tno, tvol, tval, pmin, pmax, py, eps, bvol, visitcount,
   flow, cs, tmax, tmin, z, yval, predtran, buyop, cgrvalcot`. **Price row, Plus (10 fields):** `inscode, heven, pf, pc, pl, tno, tvol,
   tval, pmin, pmax`. The page ignores a 10-field row of an instrument it does not know.
3. **Order-book row (8 fields):** `inscode, level 1..5, zo (sell orders), zd (buy orders), pd (bid), po (ask), qd (bid volume), qo (ask volume)`.
   No time per row.
4. **Cursor.** The page sends `h = 5·⌊max heven / 5⌋` and `r = 25·⌊refid / 25⌋`. The answer overlaps: with `h=174830` rows with
   `heven=174821` came back. Writes must be idempotent.
5. **No trading date in the rows.** Only `heven`. The one-instrument call `MarketWatchPlus.aspx?i=<InsCode>` does carry it (`20261201`).
   An instrument without a trade today has `tno=0`, `pf=0`, `pc=py` and an early-morning `heven`.
6. **Caching.** Init answers with `max-age=99`, Plus with `max-age=1`. An Init can be up to 99 seconds old.
7. **Coverage against the web service.**

   | Web service method | Market watch | Note |
   |---|---|---|
   | `TradeLastDay` | complete | `PriceChange = pl − py`; the date is missing (finding 5) |
   | `BestLimitsAllIns` | complete | every market, not only flow 3; no time per row |
   | `StaticThresholds` | complete | `tmax`, `tmin`; only in the 26-field row |
   | `Instrument` | partial | no Latin mnemonic, market code, `Valid`, listing date |
   | `Option` | partial | open interest only; strike and expiry are text inside the name |
   | `TradeOneDay`, `IndexB2`, `IndexB1LastDayLastData`, `InstrumentsState`, `AdjPrice` | absent | stay on the web service |

8. **Our side.** `IntradayTradeSnapshots` and `LatestMarketQuotes` are keyed by `ProviderName` and a GUID built from
   (InsCode, date, time); readers choose the provider by `MarketQuoteSourcePriority:PrimarySourceName`. The option book sync deletes
   stored levels that the provider no longer reports. Price bands are stored only for option contracts and their underlyings. The
   worker reads every 60 seconds on a 30-second tick between 09:00 and 12:30 (BUG-079: the last read is up to 90 seconds old).
9. **Share count.** The 26-field row carries `z` (فولاد 1,935,000,000,000; خودرو 2,563,746,068,000). For options and futures the
   same field is the contract size (1,000). The web service does return a share count (`ZTitad` of `Instrument`, parsed into
   `TsetmcInstrumentRecord.TotalShares`), but no table stores it; `TradingInstruments` has no such column. Registered capital
   (shares × par value) is in neither source: the par value is missing.
10. **Not seen:** behaviour inside the session, on a holiday, from the production server, and how a removed order-book level arrives in a
   Plus answer.

## 2. Proposed design

### D1. A second TSETMC client behind the existing sync services

New `ITsetmcMarketWatchClient` (Infrastructure, `Providers/Tsetmc/MarketWatch/`) with a pure parser. It returns the records the sync
services already persist: `TsetmcIntradayTradeRecord`, `TsetmcBestLimitRecord`, `TsetmcPriceBandRecord`. The market watch's field names
do not go further than the parser. Persistence, raw storage, cache invalidation and the instrument stub logic are reused, not copied.

Rows are stored under the existing provider name `TsetmcWebService`. Both sources describe the same TSETMC data and build the same key,
so a row written by either is the same row, the fallback of D5 cannot produce duplicates, and no reader changes. Which source wrote is
recorded in the sync state and the raw rows. (Alternative with a new provider name: section 4.)

### D2. Session cursor

One in-memory cursor per worker process: last `heven`, last `refid`, trading date, time of the last full read.

- A full read (Init) at the first poll of the window, after a restart, after any failed or refused answer, when the cursor is older than
  `ReinitAfterSeconds` (default 120), and every `FullReadIntervalSeconds` (default 600). The full read is the only one that knows new
  instruments, the price band and removed book levels.
- Between full reads, a delta read (Plus) every `PollIntervalSeconds` (default 10; OQ-274), with `h` and `r` rounded as the page does.
- The cursor only moves forward after the rows of an answer were stored.

### D3. Trading date

After each full read the client asks `?i=<InsCode>` for the instrument with the newest `heven` and takes its `DEven`. Rows are written only
when that date is today in Tehran. On a holiday nothing is written (today the provider's old rows are written again). The one-instrument
answer must agree with the full read on `heven`, else the read is refused and repeated at the next tick.
(Implemented in slice 1 as "not older than the full read": the full answer is cached for up to 99 seconds. See `tasks.md`.)

### D4. What is written

- **Trades and latest quotes:** only instruments with `tno > 0` (a trade today), and only flows the web service reads today (OQ-276).
  `TradingTime = heven`, `ClosingPrice = pc`, `LastTradedPrice = pl`, `PriceYesterday = py`, `PriceChange = pl − py`, counts and volume as
  named in finding 2.
- **Option order book:** levels of tracked option contracts, as today. A delta read only inserts and updates. Removal of levels happens
  only on a full read, with the guard of the 167 change `final-session-read` (an answer with levels for fewer than half of the contracts
  that have stored levels writes and removes nothing). `ProviderTime` becomes the Tehran time of the read in which the level changed.
- **Price band:** `tmax`/`tmin` of tracked instruments, from full reads only. The band is fixed for the day.
- **Not written:** EPS, NAV, base volume, open interest, the market summary, and instrument master data other than the share count (D8).
- The 174 practice session check keeps its own 60-second cadence; it is not called after every 10-second read.

### D5. Failure behaviour

- Timeouts: 10 s for a delta read, 30 s for a full read. No retry inside a tick; the next tick is the retry. Response capped at 8 MB and
  parsed as a stream.
- An answer is refused as a whole (nothing written, cursor unchanged) when: it does not have five sections, `refid` is not a number, a
  full read has fewer than `MinimumFullReadInstruments` rows (default 2,000), or more than 1% of rows fail parsing. A single bad row
  (wrong field count, unparsable number, `pmin > pmax`, price outside the band) is skipped and counted.
- After three refused or failed reads in a row, or 90 seconds without a stored read, the dataset falls back to the web service at its
  60-second cadence and the market watch is tried again every 60 seconds. Return to the market watch starts with a full read.
- No credentials, no cookies kept, a generic User-Agent, gzip accepted.
- Log and sync state per dataset: source, kind of read, rows, skipped rows, duration, fallback entered/left. The admin data activity
  page shows the datasets like the existing TSETMC ones.

### D6. Switches (all default off)

`TsetmcMarketWatch:Enabled`, `ShadowEnabled`, `TradesEnabled`, `OrderBookEnabled`, `PriceBandEnabled`, plus the intervals above, validated
at start-up (interval ≥ 10 s). With everything off the worker behaves as today.

### D8. Share count (added by the owner at Gate A)

- New columns on `TradingInstruments`: `TotalShares` and `TotalSharesObservedAt` (both nullable). One migration.
- Written from every full read, for every stored instrument with that instrument code, except derivative contracts (options and futures,
  where `z` is the contract size) and values that are not a positive whole number. The row is touched only when the value changes; a
  change of an existing value is logged with the old and new value (a capital increase).
- It is master data, so the trading-date rule of D3 does not apply; the whole-answer validation of D5 does.
- Own switch `TsetmcMarketWatch:TotalSharesEnabled`, default off. It is the only write of slice 1.
- Check of the meaning: the end-of-day instrument sync of the web service compares its `ZTitad` with the stored value and logs how many
  differ. Nothing is overwritten by it.
- Stored only. No API, page, prompt or answer reads it in this feature. The paused 033 change `add-market-cap-to-followed-symbols`
  (OQ-100, still open) can read it once it is approved again.
- Registered capital is not stored (finding 9). No history of earlier values is kept; the log line records a change.

### D7. Delivery in three slices

| Slice | Content | Proves |
|---|---|---|
| 1 | Client, parser, cursor, **shadow mode**: reads the market watch beside the web service, writes no price, book or band, stores a comparison per poll (matched rows, price/volume differences, instruments only on one side, date check, latency); **share count stored (D8)** | finding 10; the mapping on real session data; reachability from production |
| 2 | Trades and latest quotes from the market watch with the fallback of D5 | fresher prices; closes the gap of BUG-079 |
| 3 | Option order book and price band | the book follows the session at the same interval |

Slices 2 and 3 are planned after the shadow results of slice 1; each slice gets its own Gate B.

## 3. Out of scope

Daily history, indices, trading status, option terms and adjusted prices (stay on the web service); intraday prices of instruments not
read today (commodity-exchange funds, energy; OQ-276); EPS, NAV, real/legal client data (`ClientTypeAll.aspx`); order book of
non-option instruments; any frontend, prompt or API change; removing the web service or its credentials.

## 4. Alternatives considered

- **Replace the web service entirely.** Not possible: finding 7.
- **A new provider name for market watch rows.** Clean provenance, but readers pick one provider, so a fallback would switch the whole
  read side or need a merge rule, and every row would exist twice in shadow. Rejected for the single-key approach of D1.
- **Only full reads every 60 seconds.** Simplest, but 450 KB per call and data up to 99 seconds old (finding 6); no gain over today.
- **Trading date from the market summary time or from the calendar.** The meaning of that time is not proven and the calendar does not
  know official holidays. D3 uses the provider's explicit date.
- **The newer `cdn.tsetmc.com` JSON API.** Not examined; the owner named these two services. Listed as a later option if `old.` is retired.

## 5. Risks

| Risk | Mitigation |
|---|---|
| Unofficial endpoint without contract; format or host `old.` may change or disappear | strict whole-answer validation, automatic fallback (D5), web service kept; OQ-275 |
| The mapping differs inside the session from what was seen after the close | slice 1 shadow comparison before any write |
| A removed book level is not reported in a delta read, so a stale level stays up to 10 minutes | full read reconciles; shadow measures it; `FullReadIntervalSeconds` can be lowered |
| Ten-second polling multiplies intraday rows (worst case about six times today's) | only changed instruments come back; row counts measured in shadow; interval is a setting |
| The provider blocks or throttles the server address | one request per interval, fallback; shadow shows it first |
| Prices of the two sources differ for the same key | same key, last writer wins; the shadow report states how often and by how much before the switch |
| Interaction with the final read at 12:35 | the final read uses the active source; a full read, with the same book guard |

## 6. Acceptance criteria (draft)

- AC-01: the parser turns the three samples in `evidence/` into the expected records; a truncated or malformed answer is refused whole.
- AC-02: a restart, a failure, an old cursor and the full-read interval each cause a full read; the cursor never moves on a refused answer.
- AC-03: no row is written when the provider's date is not today in Tehran, nor for an instrument without a trade today.
- AC-04: reading the same answer twice changes nothing; a row written by the web service and then by the market watch is one row.
- AC-05: after three failures or 90 seconds without a read the web service takes over, and the market watch returns with a full read.
- AC-06: a delta read removes no book level; a half-empty full read writes and removes nothing.
- AC-07: with all switches off the worker's calls and writes are those of today.
- AC-08 (owner, production, slice 1): on three trading days the shadow report shows the agreed match rate (OQ-277) and the date check
  holds on a Thursday or Friday.
- AC-10: after a full read the share count of ordinary shares and funds is stored; an option or futures contract gets none; an unchanged
  value does not touch the row; a changed value is logged.
- AC-11 (owner, production, slice 1): for five symbols the stored share count equals the source's page.
- AC-09 (owner, production, slice 2): for five symbols the stored last price equals the source's page within 15 seconds.

## 7. Questions for the owner

All four answered by the owner on 2026-12-01 («با همه پیشنهادات موافقم»): the agent's proposals.

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-274 | How often may the worker read the market watch in the session? | Every 10 seconds (the worker's existing floor), a full read every 10 minutes |
| OQ-275 | Is an unofficial public endpoint acceptable as the first source in production? | Yes, with the web service kept as automatic fallback and its credentials unchanged |
| OQ-276 | The market watch also carries instruments that are not read intraday today (commodity-exchange funds such as عیار, energy). Write them now? | No; same instruments as today. A later change adds them |
| OQ-277 | What must the shadow comparison show before slice 2 is switched on? | Three trading days; at least 99.5% of matched rows equal in last price, closing price and volume; no day without a correct date |

## 8. Delivery after Gate A

`user-story.md` and `tasks.md` for slice 1: options and validation → client and parser with the evidence samples as fixtures → cursor →
share count (D8) → shadow comparison and its storage → worker wiring → tests (parser, cursor with a fake clock, worker, PostgreSQL) →
`docs/tsetmc-webservice-datasource.md`, `CHANGELOG`. Whether the shadow comparison needs a table (migration) or the existing raw
storage is decided in the plan.
