# TSETMC Web Service Data Source

## Overview

The TSETMC (Tehran Securities Exchange Technology Management Company) ASMX web service provides real-time and historical Iranian stock market data. This document records the service endpoint, authentication, and field mappings used by Phase 2 of spec `054`.

- **WSDL**: `http://service.tsetmc.com/WebService/TsePublicV2.asmx?WSDL`
- **Endpoint**: `http://service.tsetmc.com/WebService/TsePublicV2.asmx`
- **Protocol**: SOAP 1.1 over HTTP
- **Authentication**: Username / Password passed as XML body parameters in every request

## Operations Used

### `Instrument(UserName, Password, Flow)`
Fetches the instrument (symbol) dimension for a given market flow. The API and
scheduled worker sync flows 5, 6, 7, 1, 2, and 4 by default. The live Instrument
responses verified on 2026-11-24 contained active equities in flows 1, 2, and 4.

| Flow | Description |
|------|-------------|
| 1 | بورس (TSE equity) |
| 2 | فرابورس (OTC/IFX equity) |
| 4 | بازار پایه فرابورس (IFX base market) |
| 5, 6, 7 | Previously configured instrument flows retained for coverage |

**Response DataSet columns:**

| Column | Type | Description |
|--------|------|-------------|
| InsCode | long | TSETMC instrument code (primary key) |
| InstrumentID | string | 12-char ISIN-like code |
| CValMne | string | Latin mnemonic (for example `MKBT1`); not stored as the symbol |
| LVal18AFC | string | Persian trading symbol (for example «اخابر»); stored as `TradingInstruments.Symbol` (BUG-055) |
| LSoc30 | string | 30-char Persian company name |
| YMarNSC | string | Market code |
| CGdSVal | string | Instrument kind (single char) |
| CGrValCot | string | Instrument group code |
| Valid | string | "1" if valid/active |
| DInMar | int | Listing date (yyyyMMdd) |
| ZTitad | decimal | Total shares outstanding |

The sync groups observations by `InsCode`. When several flows agree on
`InstrumentID` and `Valid`, the sync applies one update and preserves the
existing instrument ID and price references. Missing validity or conflicting
identities are logged and excluded from the update.

An unsuccessful or empty flow is reported in `instrumentCoverage.failedFlows`.
Successful flows are still applied. The response marks incomplete coverage,
and the successful sync watermark advances only after a complete run. An
all-flow failure returns HTTP 503. The SOAP client retries transport failures
within its configured retry budget. Operators can retry the Instruments sync
from the existing admin API, and scheduled runs retry on the next market day.

After installing the change, record the current mappings and valuation coverage,
then run the Instruments sync once. Check the API coverage response or worker
logs, verify active ISINs for eligible companies, and confirm that trade rows
still reference their original instruments. Recheck publication by industry
after the valuation worker has run. Report missing prices or valuation inputs
separately from missing instrument identities.

---

### `TradeLastDay(UserName, Password, Flow)` — Intraday
Returns today's intraday trade snapshot for all instruments in the given market flow. Called repeatedly during the trading session.

**Flow values**: 0 (common/both), 1 (TSE), 2 (OTC), 3 (Futures), 4 (Paye Farabourse), 5 (Paye Farabourse unpublished)

**Response DataSet columns:**

| Column | Type | Description |
|--------|------|-------------|
| InsCode | long | TSETMC instrument code |
| DEven | int | Trade date (yyyyMMdd) |
| HEven | int | Trade time (HHmmss) |
| ZTotTran | decimal | Total transactions |
| QTotTran5J | decimal | Volume (shares) |
| QTotCap | decimal | Total capital (Rial) |
| PClosing | decimal | Closing price |
| PDrCotVal | decimal | Last traded price |
| PriceChange | decimal | Price change vs yesterday |
| PriceMin | decimal | Day low |
| PriceMax | decimal | Day high |
| PriceFirst | decimal | Opening price |
| PriceYesterday | decimal | Previous close |

---

### `TradeOneDay(UserName, Password, SelDate, Flow)` — Daily Historical
Returns all completed daily trade records for a specific date.

**SelDate**: `int` in yyyyMMdd format (e.g. `20260609`).  
**Flow values**: same as TradeLastDay (0–7, adds 6=Energy Exchange, 7=Commodity Exchange).

**Response DataSet columns**: same as TradeLastDay above.

---

### `IndexB2(UserName, Password, DEven)` — Daily Index History
Returns all index values for a specific date across all tracked indices.

**DEven**: `int` in yyyyMMdd format.

**Response DataSet columns:**

| Column | Type | Description |
|--------|------|-------------|
| InsCode | long | Index instrument code |
| Deven | int | Date (yyyyMMdd) |
| Heven | int | Time (HHmmss) |
| xNivInuClMresIbs | decimal | Closing index value |
| xNivInuPhMresIbs | decimal | Day high value |
| xNivInuPbMresIbs | decimal | Day low value |
| XVarDrInuClV | decimal | Change vs previous day |

---

### `IndexB1LastDayLastData(UserName, Password, Flow)` — Intraday Index
Returns today's intraday index snapshots.

**Flow values**: 0 (normal), 1 (Bourse), 2 (Farabourse), 3 (ATI), 4 (Paye Farabourse)

**Response DataSet columns:**

| Column | Type | Description |
|--------|------|-------------|
| insCode | long | Index instrument code (lowercase!) |
| DEven | int | Date (yyyyMMdd) |
| HEven | int | Time (HHmmss) |
| XDrNivJIdx004 | decimal | Current index value |
| XVarIdxJRfV | decimal | Close-to-close change percent |

---

### `Option(UserName, Password)` — Option contract terms and open interest (Feature 167)

Returns every option contract the exchange lists, about 1,900 rows and 0.9 MB.

| Column | Type | Description | Stored as |
|--------|------|-------------|-----------|
| InsCode | long | Instrument code of the contract | link to `TradingInstruments` |
| InstrumentID | string | ISIN; its prefix gives the side | `OptionContracts.Side` |
| BuyOP, SellOP | long | Open positions; always equal | `OpenInterest` (from `BuyOP`) |
| YesterdayOP | long | Open positions of the previous day | `PreviousOpenInterest` |
| ContractSize | int | Shares per contract | `ContractSize` |
| StrikePrice | decimal | Strike price | `StrikePrice` |
| UAInsCode | long | Instrument code of the underlying | `UnderlyingInstrumentId` |
| BeginDate, EndDate | int | `yyyyMMdd` | `BeginDate`, `ExpiryDate` |
| AFactor, BFactor, CFactor, Delta, MarketSameRiskOP | — | Margin factors and risk figures | not stored |

`EndDate` is stored as sent. `Option` returns no separate cash settlement date; none is derived from `EndDate` (OQ-237).

Side from the ISIN prefix: `IRO9` and `IROA` are calls (symbols start with ض), `IROF` and `IROB`
are puts (symbols start with ط). Any other row (embedded puts and similar, ISIN `IRS…`, symbols
starting with ه or ظ) is not a listed call or put and is ignored.

### `BestLimitsAllIns(UserName, Password, Flow)` — Order book (Feature 167)

Returns up to five order-book levels per instrument. Flow 3 is about 8,900 rows and 2.6 MB and
answers in under a second. The response is read as a stream and its raw payload is not stored.

| Column | Type | Description |
|--------|------|-------------|
| number | byte | Level, 1 (best) to 5 |
| InsCode | long | Instrument code |
| PMeDem, QTitMeDem, ZOrdMeDem | int, long, int | Bid price, volume, order count |
| PMeOf, QTitMeOf, ZOrdMeOf | int, long, int | Ask price, volume, order count |
| HEven | int | Time of the last change (`HHmmss`, market time) |

A zero price or volume means there is no order on that side; it is stored as null. Only
instruments that are known option contracts are kept. Each sync replaces the whole stored book:
a level the provider no longer reports is deleted.

### `Instrument` with a derivative flow (flow 3)

Flow 3 returns every derivative contract ever listed: about 65,000 rows and 66 MB, of which
about 3,100 are valid. For the flows in `DerivativeInstrumentFlows` (default `[3]`) the client
reads the response as a stream, keeps only valid listed option contracts (by ISIN prefix), uses
the Persian trading symbol (`LVal18AFC`) as the symbol and the contract description (`LVal30`)
as the name, and the sync does not store the raw payload.

### Live verification, 2026-11-28 (one call per operation)

| Check | Result |
|---|---|
| `Option` | 1,867 contracts, 89 underlyings, no expired contract, expiries 2026-11-28 to 2028-05-10. `BuyOP` equals `SellOP` on every row. One row has a non-positive strike. Contract size 1,000 on 1,762 rows. |
| Side | 897 calls and 897 puts by ISIN prefix; the symbol prefix agrees on every one. 73 other rows. The listed calls and puts are written on 31 underlyings (20 shares with `IRO…` ISINs, 11 tradable funds with `IRT…`); the other 58 underlyings belong to the 73 unlisted kinds. |
| `Instrument(Flow = 3)` | 64,693 rows, 3,130 valid, 2,044 valid listed options. Contains all `Option` contracts; 1,768 of the 1,794 listed ones are valid. Underlyings are not in flow 3. |
| `BestLimitsAllIns(Flow = 3)` | 8,877 rows for 1,899 instruments. 1,557 option contracts have at least one level, 923 have a level-1 ask. 342 instruments are not option contracts. No level-1 ask below its bid. |
| `TradeLastDay(Flow = 3)` | 644 rows; 633 are option contracts. |
| Whole pipeline on a test database with these responses | Instruments 5.1 s; contracts 1.2 s first run, 0.6 s unchanged; order book 1.6 s first run, 0.7 s unchanged. 1,768 contracts and 4,919 levels stored. |

### Provider host

`service.tsetmc.com` resolves to two addresses. On 2026-11-28 `94.182.113.112` answered HTTP 403
with an HTML page to every request, including the WSDL, and `46.102.143.212` answered 200, with
and without a VPN. The client treats the 403 page as a provider failure and retries within
`RetryCount`; it does not pick an address, by the owner's decision of 2026-11-28 (OQ-171).
Whether production sees the failing address is not known.

## Configuration (`appsettings.json`)

```json
{
  "TsetmcWebService": {
    "ProviderName": "TsetmcWebService",
    "ServiceUrl": "http://service.tsetmc.com/WebService/TsePublicV2.asmx",
    "UserName": "<set via secret>",
    "Password": "<set via secret>",
    "TimeoutSeconds": 60,
    "RetryCount": 3,
    "IntradayTradeFlows": [0, 1, 2, 3, 4, 5],
    "InstrumentFlows": [5, 6, 7, 1, 2, 4, 3],
    "DerivativeInstrumentFlows": [3],
    "OptionOrderBookFlow": 3,
    "AdjPriceFlows": [],
    "InstrumentStateFlows": [],
    "DailyTradeFromDate": "20200101",
    "DailyTradeToDate": null,
    "DailyIndexFromDate": "20200101",
    "DailyIndexToDate": null,
    "DailyRefetchTradingDays": 3,
    "Enabled": false
  }
}
```

Set `Enabled: true` and provide credentials to activate the Phase 2 direct feed. Until then, the system falls back to StockMarketDB (bridge source).

## Worker Polling Schedule

The `TsetmcPollingWorker` hosted service drives all TSETMC data collection automatically on the Iranian equity market calendar. All times are **IRST (UTC+03:30)** — Iran does not observe DST.

**Trading hours by date (Feature 207).** The one owner is `TehranMarketHours`
(`FinancialCopilot.Domain/Financial/MarketCalendar`). TSE notice 181/1405150068 (1405/09/23):

| Days | Continuous trading | Closing-price trading |
|------|--------------------|-----------------------|
| until 1405/10/07 (2026-12-28) | 09:00 – 12:30 | 12:45 – 13:00 |
| from 1405/10/08 (2026-12-29) | 09:00 – 13:00 | 13:15 – 13:30 |

Every window below that names 12:30 follows the close of its day; times set beside the close are offsets from it.

### Intraday data (trades + indices)

| Days | Window | Cadence |
|------|--------|---------|
| Saturday – Wednesday | 09:00 – 12:30 | Every 60 seconds (configurable) |

Calls `SynchronizeIntradayTradesAsync` and `SynchronizeIntradayIndicesAsync` (TSETMC methods: `TradeLastDay`, `IndexB1LastDayLastData`).

### Final read of the session (BUG-079)

| Days | Window | Cadence |
|------|--------|---------|
| Saturday – Wednesday | close + `FinalReadMinutesAfterClose` (5: 12:35, from 1405/10/08 13:05) – end of closing-price trading (13:00, then 13:30) | Once per dataset; at most three attempts, 60 seconds apart |

The last read of the session starts at or before 12:30:00, so it is up to 90 seconds older than the close. Intraday trades,
intraday indices and, with `OptionOrderBookEnabled`, the option order book are therefore read once more. After the close an
answer without rows is a failed attempt, and an order book with levels for fewer than half of the contracts that have
stored levels is refused: nothing is written or removed and the watermark stays. A dataset without a final read keeps the
last session read and one warning is logged. The practice session check (Feature 174) is not called. The state is in memory:
a restart inside the window reads again, a restart after it does not. Records after 12:30 are cancelled trades for
ordinary shares and options (OQ-271); the daily row of 17:00 still does not replace the intraday quote.

### End-of-day data (instruments + daily trades + daily indices)

| Days | Fire-once after |
|------|----------------|
| Saturday – Tuesday | 17:00 IRST |
| Wednesday | 20:00 IRST |

Wednesday has a later cut-off because the exchange session ends later that day. Calls `SynchronizeInstrumentsAsync`, `SynchronizeDailyTradesAsync`, and `SynchronizeDailyIndicesAsync` (TSETMC methods: `Instrument`, `TradeOneDay`, `IndexB2`). Thursday and Friday are market holidays; no calls are made.

**Start date of the daily trades and daily index syncs (BUG-058).** With an empty table the sync starts at
`DailyTradeFromDate` / `DailyIndexFromDate`. Otherwise it starts at the oldest of the latest
`DailyRefetchTradingDays` stored trading dates (default 3, allowed 0–30) and runs to today. A date stored from an
incomplete `TradeOneDay` answer (for example a run before TSETMC finished the day, or a manual sync during the session)
is therefore completed by the next run; rows are upserted by instrument and date, so a refetched date adds its missing
rows without duplicates. `0` starts at the day after the newest stored date, which never repairs an incomplete day.
Older incomplete days are not repaired automatically. Each fetched date is logged as
`TSETMC daily trades for <date>: <rows> rows (flow:rows 0:… 7:…)`.

### Worker configuration (`TsetmcPolling` section)

```json
{
  "TsetmcPolling": {
    "Enabled": true,
    "IntradayTickSeconds": 30,
    "IntradayIntervalSeconds": 60
  }
}
```

| Key | Default | Description |
|-----|---------|-------------|
| `Enabled` | `false` | Master switch for the worker |
| `IntradayTickSeconds` | `30` | How often the loop wakes to check the schedule window |
| `IntradayIntervalSeconds` | `60` | Minimum gap between consecutive intraday sync calls |
| `FinalReadEnabled` | `true` | The read after the close; `TSETMC_FINAL_READ_ENABLED=false` in `.env` stops it |
| `FinalReadTehran` | `12:35` | Its start, 12:31 to 12:59; anything else fails start-up validation |

### Option market data (Feature 167)

| Dataset | Window | Cadence | Switch (default off) |
|------|--------|---------|------|
| Option contracts and open interest (`Option`) | intraday window, and once after the end-of-day instruments sync | `OptionContractsIntervalSeconds` (300) | `OptionContractsEnabled` |
| Option order book (`BestLimitsAllIns`, flow 3) | intraday window | `OptionOrderBookIntervalSeconds` (60) | `OptionOrderBookEnabled` |

Both keys are in the `TsetmcPolling` section. Intervals below 10 seconds fail start-up
validation. Each dataset runs in its own scope after trades and indices; a failure is logged and
does not delay the others. The contract sync does not create instruments: a contract whose own
instrument or underlying is not in `TradingInstruments` yet is counted as unresolved and stored
by a later run, after the instruments sync has seen it.

Sync-state rows `Tsetmc_OptionContracts` and `Tsetmc_OptionOrderBook` are stamped on every run.
The watermark advances only after a successful run, and the option chain reports the order-book
watermark as the observation time of the book.

Rollout: deploy with both switches off; run the instruments sync (adds flow 3); run the stub
backfill; run `optioncontracts` once and check the counts; turn on `OptionContractsEnabled`, then
`OptionOrderBookEnabled`, and watch one session. Rollback: turn both switches off; the tables can
stay.

## DataAdmin Endpoints

| Method | Route | Description |
|--------|-------|-------------|
| GET | `/api/v1/admin/tsetmc/status` | Returns IsOperational + notes |
| POST | `/api/v1/admin/tsetmc/{dataset}/sync` | Triggers sync for a dataset |
| POST | `/api/v1/admin/tsetmc/validate` | Phase 3: runs bridge vs direct comparison, persists mismatches |
| GET | `/api/v1/admin/tsetmc/mismatches?recentDays=7` | Phase 3: per-field mismatch summary |
| GET | `/api/v1/admin/tsetmc/source-priority` | Phase 4: shows active quote source and cutover state |

Valid `dataset` values: `instruments`, `intradaytrades`, `dailytrades`, `dailyindices`, `intradayindices`.

Feature 167 adds, with their own response (fetched, persisted, unchanged, rejected, unresolved,
removed, ignored, duration; HTTP 503 when the provider fails, stored data untouched):

| Method | Route | Description |
|--------|-------|-------------|
| POST | `/api/v1/admin/tsetmc/optioncontracts/sync` | Option contract terms and open interest |
| POST | `/api/v1/admin/tsetmc/optionorderbook/sync` | Option order book |
| POST | `/api/v1/admin/tsetmc/instrument-stubs/backfill` | Renames instruments still stored under their numeric code, from stored daily trade payloads; safe to repeat |

## Option Market Read API (Feature 167)

Authenticated users (`MarketSummaryRead` policy, per-actor rate limit).

| Method | Route | Query | Result |
|--------|-------|-------|--------|
| GET | `/api/v1/market/options/chain` | `underlying` (symbol), `expiry` (optional) | Expiry dates, underlying price, and per strike the call and put with last and closing price, best bid and ask with volumes, open interest, contract size; observation times of the order book and open interest. 404 when the symbol has no unexpired listed option or the expiry is not listed. |
| GET | `/api/v1/market/options/call-exercise-ranking` | `underlying`, `expiry` (optional), `quantity` (contracts, default 1) | Calls ordered by effective purchase cost (strike + best ask), with premium over the underlying price; calls that cannot be ranked are listed with the reason. 409 when no price is stored for the underlying. |

## Option Market Tables (Feature 167)

`FinancialIngestionDbContext`, migration `Feature167OptionMarket`.

| Table | Key | Content |
|---|---|---|
| `OptionContracts` | `Id`; unique `TradingInstrumentId` | Side, underlying instrument, strike, expiry, begin date, contract size, open interest, previous open interest, observation times. Check constraints on side and terms. |
| `OptionOrderBookLevels` | (`TradingInstrumentId`, `Level`) | Latest bid and ask price, volume and order count per level; provider time; time of last change. No history. |

Market pulse leaves known option contracts out of its instrument set.

## Adjusted Prices, Price Band and Trading Status (Feature 169)

Spec: `specs/169-options-analytics/`. Everything here ships dark (switches off).

### Methods

| Method | Flows | Content | Used for |
|---|---|---|---|
| `AdjPrice(Flow)` | 1 TSE, 2 IFB, 3 futures, 4 IFB base market (numbering differs from `Instrument`) | Whole adjustment history of the flow: `InsCode`, `DEven` (Gregorian `yyyyMMdd`, no time), `PClosing` (adjusted), `PClosingNoAdj` (unadjusted). Flow 1 had 8,805 rows for 648 instruments on 2026-11-29. | `PriceAdjustmentEvents` |
| `StaticThresholds(Flow)` | `InstrumentStateFlows` (default 1–4) | Daily price band. The WSDL does not list result columns; read as `PSGelStaMax`, `PSGelStaMin`, `DEven`, `HEven`. | `InstrumentTradingStates` |
| `InstrumentsState(Flow)` | same | Trading status code `CEtaval` (`A` allowed; `AR`/`AS`/`AG` allowed but reserved/suspended/blocked; `I`, `IR`, `IS`, `IG` prohibited), `DEven` of the last change. | `InstrumentTradingStates` |

The column names of the last two are TSETMC's documented names, not yet seen in a live response: a row
without them is counted as malformed in the sync result, so the first production run shows whether
they hold. The WSDL also has `ShareChange(Flow)` (capital changes) and `InstrumentsStateChange(DEven,
InsCode)`; neither is used yet.

### `AdjPrice` sync

Each flow is read in full and reconciled with the stored events of that flow in one save
(`PriceAdjustmentReconciliation`): rows are grouped by instrument code and date; exact duplicates count once;
a group with the same prices is unchanged; changed prices create a new revision and supersede the old
rows; a group the response no longer has is marked `MissingFromSource`. An empty response, or one more
than 20% smaller than the stored active rows, is refused and nothing changes. A failed flow keeps its
events and watermark (`Tsetmc_AdjPrice_Flow{n}`); the other flows still run. Raw trade rows are never
written. Factor = adjusted ÷ unadjusted (12 significant digits). New rows start `Pending`.

**Date rule (OQ-203, H3, decided 2026-11-29).** `DEven` is a day the instrument does not trade (the assembly or
suspension day). `PClosingNoAdj` is the close of the last trading day before it and `PClosing` the base price
(PriceYesterday) of the first trading day after it, which is the ex-date.

**Evaluation (stage 2).** After every sync with at least one applied flow, every stored row that is neither
superseded nor missing is evaluated (`PriceAdjustmentEventRules`, `EfCorePriceAdjustmentEvaluator`): exact
cross-flow duplicates count once; rows before one ex-date that chain are one event; rows of one date that do
not chain are `Conflict` unless the trades single one out; both prices matching the trades within max(1 rial,
0.1%) is `Verified`, one is `PartiallyVerified`, none is `Mismatch`; an event before the stored price history
is `Unverified` without ex-date; a factor outside [0.01, 20], or above 1 without `Verified`, is `Rejected`.
`Verified`, `PartiallyVerified` and `Unverified` events with an ex-date are applied. The sync result carries
the evaluation counts; a failed evaluation keeps the earlier statuses and returns 503.

**Adjusted prices.** `IAdjustedPriceService` returns raw closes adjusted backward as of a date: a close on day t
is multiplied by every applied event with t < ex-date ≤ as-of, so no figure uses a later event or later data.
At most 750 trading days per request. Within the last 10 trading days, a base price more than 0.5% below the
previous close that no event explains gives a flagged provisional factor until the event is stored. Feature
168's historical volatility reads these closes.

### Tables

| Table | Key | Content |
|---|---|---|
| `PriceAdjustmentEvents` | `Id`; unique (`Source`, `Flow`, `InsCode`, `SourceDate`, `GroupOrdinal`, `Revision`) | Adjusted and unadjusted price, factor, status, revision chain, instrument link (null until the catalog knows the code), `ExDate` (null until the date rule is coded). Rows are never deleted. |
| `InstrumentTradingStates` | `Id`; unique (`TradingInstrumentId`, `TradingDate`) | Lower and upper limit, status code and status, provider dates, observation time. Unexpired option contracts and their underlyings only; two-year retention. |
| `OptionContractTermChanges` | `Id` | Old and new strike, contract size and expiry when the contract sync sees a change. |
| `RiskFreeRates` | `Id` | Append-only rate history (effective date, annual effective rate 0–2, source, who set it). Seeded with 0.415 from 2026-11-28. |
| `DailyInstrumentTrades` (+3) | — | `PriceFirst`, `PriceMin`, `PriceMax`, nullable; rows written before Feature 169 stay null. |

### Worker switches (`TsetmcPolling`, all default off)

| Key | Env variable | Runs |
|---|---|---|
| `AdjPriceEnabled` | `TSETMC_ADJPRICE_ENABLED` | Once after the end-of-day datasets |
| `InstrumentStateEnabled`, `InstrumentStateIntervalSeconds` (300) | `TSETMC_INSTRUMENT_STATE_ENABLED`, `TSETMC_INSTRUMENT_STATE_INTERVAL_SECONDS` | Inside the intraday window on its interval, and once after the end-of-day datasets |
| `OptionAnalyticsSnapshotEnabled` (Feature 172) | `TSETMC_OPTION_ANALYTICS_SNAPSHOT_ENABLED` | Last in the end-of-day block, after the instrument states: the daily option analytics snapshot (`docs/option-contract-analytics.md`); reads stored data only, no provider call |

### DataAdmin endpoints

| Method | Route | Description |
|---|---|---|
| POST | `/api/v1/admin/tsetmc/adjprice/sync?flow=` | One flow or every configured flow; per-flow counts and outcome. 200 when all applied, 503 with the same body when one failed, 400 for an unknown flow. |
| GET | `/api/v1/admin/market/price-adjustments/boundary-check` | Read-only record of checkpoint 1.7: how many events fit H1 (`DEven` = last day before the event) and H2 (`DEven` = ex-date). Neither holds on production (H3 is the rule); each event's own verification is in the list below. |
| GET | `/api/v1/admin/market/price-adjustments?status=&symbol=&insCode=&limit=` | Stored events, newest source date first, with counts per status (`limit` 1–500, default 50). `status=Mismatch` or `Conflict` lists the rows that need attention. |
| POST | `/api/v1/admin/market/price-adjustments/evaluate` | Re-evaluates every stored event (the sync does this after each run); for use after a deploy or a backfill. |
| GET | `/api/v1/admin/market/prices/{symbol}/adjusted?asOf=&days=` | Raw and adjusted closes, factor per day, events and provisional factors applied (`days` 1–750, default 120; `asOf` default today in Tehran). |
| GET | `/api/v1/admin/market/price-history/coverage` | Read-only: per option underlying, stored trading days, first and last date, active events, whether HV 30/60/90 is possible. |
| POST | `/api/v1/admin/tsetmc/instrument-states/sync` | Band and status of option contracts and underlyings for today; 503 with the body when a flow failed. |
| GET | `/api/v1/admin/options/risk-free-rate?date=` | Rate in force on a date (default today in Tehran). |
| PUT | `/api/v1/admin/options/risk-free-rate` | `{ rate, effectiveFrom, source, note }`; appends a row with the caller as `SetBy`. |

Checkpoint 1.7 (owner, production, done 2026-11-29): deploy with the switches off; call the `adjprice` sync once; call the
boundary check and the coverage report and send the results; call the instrument-state sync once and check
that `rowsMalformed` is 0. After the stage 2 deploy: call `price-adjustments/evaluate` once (or the sync),
then check the counts of `price-adjustments` and a few `prices/{symbol}/adjusted` series against tsetmc.com.

## Market Watch (Feature 177)

Spec: `specs/177-tsetmc-market-watch-feed/`. A second, public TSETMC source read **beside** the web service. Slice 1 ships dark
(switches off) and stores no price, order-book level or price band: it compares, and it stores the share count.

The endpoint is the data service of the old site's market watch page. It is unofficial: no contract, no credentials, and its
format can change without notice. Field names below are those of the page's own script.

### Calls

| Call | Answer |
|---|---|
| `MarketWatchInit.aspx?h=0&r=0` | Full read: every instrument (26 fields) and every order-book level. About 1.4 MB, cached by the provider for up to 99 seconds. |
| `MarketWatchPlus.aspx?h=<time>&r=<refid>` | Delta read: instruments whose figures changed (10 fields) and changed order-book levels. |
| `MarketWatchPlus.aspx?i=<InsCode>` | One instrument. The only answer with a date (`yyyyMMdd`, field 4). |

Text format: sections split by `@`, rows by `;`, fields by `,`. Sections: 0 message counters, 1 market summary (full read only),
2 prices, 3 order-book levels, 4 `refid`.

| Row | Fields |
|---|---|
| Price, full (26) | `inscode, iid, l18, l30, heven, pf, pc, pl, tno, tvol, tval, pmin, pmax, py, eps, bvol, visitcount, flow, cs, tmax, tmin, z, yval, predtran, buyop, cgrvalcot` |
| Price, delta (10) | `inscode, heven, pf, pc, pl, tno, tvol, tval, pmin, pmax` |
| Order-book level (8) | `inscode, level 1..5, zo (sell orders), zd (buy orders), pd (bid), po (ask), qd (bid volume), qo (ask volume)` |

| Market watch | Web service | Stored as |
|---|---|---|
| `heven` | `HEven` | `TradingTime` |
| `pc`, `pl`, `py` | `PClosing`, `PDrCotVal`, `PriceYesterday` | `ClosingPrice`, `LastTradedPrice`, `PriceYesterday`; `PriceChange = pl − py` |
| `tno`, `tvol`, `tval` | `ZTotTran`, `QTotTran5J`, `QTotCap` | `TotalTransactions`, `Volume`, `TotalCapital` |
| `tmax`, `tmin` | `PSGelStaMax`, `PSGelStaMin` | price band (full read only) |
| `z` | `ZTitad` of `Instrument` | `TradingInstruments.TotalShares`; for options and futures `z` is the contract size and is not stored |

Not in the market watch: daily history, indices, trading status, option terms, adjusted prices. These stay on the web service.

### Session rules

- The cursor (`heven`, `refid`, newest row per instrument) lives in memory, one per worker process. A restart starts with a full read.
- A full read is made on the first read of a day, after a failed or refused read, when the last accepted read is older than
  `ReinitAfterSeconds`, and every `FullReadIntervalSeconds`. Otherwise a delta read with `h` rounded down to 5 and `r` to 25.
- The rows carry no date. After each full read the instrument with the newest `heven` is asked for its date. The full answer may be
  cached, so the date answer may be newer but not older; otherwise the read is refused. When the date is not today in Tehran the
  session stops for the day.
- An answer is refused whole when it does not have five sections, `refid` is not a number, more than 1% of its rows are unreadable,
  or a full read has fewer than `MinimumFullReadInstruments` instruments. A single unreadable row, a traded row with `pmin > pmax`
  and a traded row outside its band are skipped and counted.
- No retry inside a read; the next poll is the retry. Time limits: 30 s full, 10 s delta. Answers above `MaxResponseBytes` fail.

### Worker (`TsetmcMarketWatchWorker`)

Its own background service, so the market watch cannot delay `TsetmcPollingWorker`.

- Saturday to Wednesday, 09:00 to the close + `TsetmcMarketWatchWorker:SessionEndMinutesAfterClose` (default 15: 12:45, from 1405/10/08 13:15): one read per `PollIntervalSeconds`.
- Until 12:30, while the web service is polling: a shadow comparison every `ShadowCompareIntervalSeconds`.
- Thursday and Friday: one full read with its date check after 09:00 (at most three attempts), and one comparison row.
- With only `TotalSharesEnabled` on, only full reads are made.

### Shadow comparison

`MarketWatchShadowComparisons`, one row per comparison, kept `ShadowRetentionDays` (30). Per instrument the web service's newest
row of today is compared with the session: same time gives `Matched` (`Equal` or `Different`); otherwise `MarketWatchNewer` or
`WebServiceNewer`; instruments on one side only are counted. Stored option order-book levels and today's price bands are compared too.
`SampleDifferences` holds at most 20 differences. Queries: `docs/sql-queries/177-market-watch-shadow.sql`.

### Share count

`TradingInstruments.TotalShares` and `TotalSharesObservedAt`, written after every full read when `TotalSharesEnabled` is on: for
stored instruments that are not option or futures contracts, when the value is a positive whole number and differs from the stored
one. A change of an existing value is logged. The end-of-day `Instrument` sync logs how many stored values differ from the web
service's `ZTitad` ("TSETMC share count check"); it writes nothing. Registered capital is not available: neither source has the par value.

### Configuration (all default off)

```json
"TsetmcMarketWatch": {
  "Enabled": false,
  "ShadowEnabled": false,
  "TotalSharesEnabled": false,
  "BaseUrl": "https://old.tsetmc.com/tsev2/data/",
  "PollIntervalSeconds": 10,
  "FullReadIntervalSeconds": 600,
  "ReinitAfterSeconds": 120,
  "ShadowCompareIntervalSeconds": 60
},
"TsetmcMarketWatchWorker": { "SessionEndMinutesAfterClose": 15 }
```

Start-up refuses: an interval below 10 seconds, a base URL that is not absolute `https` ending in `/`, `ShadowEnabled` or
`TotalSharesEnabled` without `Enabled`, and a session end outside 0–300 minutes after the close.

### Runbook

1. Deploy with the switches off; the migration `Feature177MarketWatch` adds two columns and one table.
2. Shadow: set `TsetmcMarketWatch__Enabled=true` and `TsetmcMarketWatch__ShadowEnabled=true` in the worker's environment and restart
   the worker. Check the log for "Market watch shadow comparison" and for warnings "Market watch ... read Failed/Refused".
3. Share count: add `TsetmcMarketWatch__TotalSharesEnabled=true`. Check a few symbols with the query file.
4. Stop: set `Enabled=false` and restart the worker. Nothing else depends on the market watch in this slice.

Sync state: dataset `Tsetmc_MarketWatch` (physical source `TsetmcMarketWatch`), shown in the admin data activity list.

## Major Shareholders (Feature 181)

Spec: `specs/181-tsetmc-major-shareholders/`. Holders of 1% or more of each ordinary share, read from the public TSETMC CDN API
(the source the old `AAICCOFetchData` `PersistAndProvideMainShareHolders` used). Like the market watch it is unofficial: no
contract, no credentials, and its format can change without notice. Ships dark (both switches off).

### Calls

| Call | Answer |
|---|---|
| `GET Shareholder/GetInstrumentShareHolderLast/{insCode}` | `{"shareHolder":[…]}`: the current list. No date (`dEven` is 0). |
| `GET Shareholder/{insCode}/{yyyyMMdd}` | `{"shareShareholder":[…]}`: the list of the session on or before the date **and** the list of the next session, each row with its `dEven`. |

Row fields used: `shareHolderName`, `numberOfShares`, `perOfShares`, `dEven`. `shareHolderShareID` is a row id, not a holder id, and `shareHolderID` is 0 on every row (checked on all 1,151 ordinary shares, 2026-12-13): there is no holder id. Every natural person is named «شخص حقیقی», often several in one list (416 shares that day, up to 24); each such row is stored apart and rows of two lists are paired by share count (BUG-149, change `unnamed-individuals`). Named duplicates are still summed (OQ-328). `POST /api/v1/admin/tsetmc/shareholders/repair-individuals` `{dryRun}` rewrites snapshots stored before that fix.
Names use Arabic `ي`/`ك`; the key folds them (and ZWNJ, repeated spaces) and rows with the same key are merged.

Date convention (checked 2026-12-03): the `Last` list equals the newest dated list. A dated list is published with the date of the
**next** session and holds the holders **after** the session before it; asked for 20261202 the API returned 20261202 and 20261205.
The page shows the stored data as «پس از معاملات <AfterSession>».

Lag (found 2026-12-05, خزامیا): the `Last` list can lag behind the dated one for hours after a publication, so it may still
hold the previous session's list. Since change `dated-daily-read` an all-symbols run with a publication reads
`Shareholder/{insCode}/{PublishedFor}` and uses only the rows dated `PublishedFor`; a share without them is «منتظر انتشار»
(Waiting): not stored, not confirmed. An answer with no rows at all is an empty list. The single-symbol read keeps `Last`.

### Storage

- Scope: active `TradingInstruments` whose ISIN starts with `IRO1`, `IRO3`, `IRO5` or `IRO7` (ordinary shares; about 1,140 on
  2026-12-03). `IRO9`, `IROA`, `IROB`, `IROF` are options; `IRO4`, `IRO6` other types.
- `MajorShareholderSnapshots` (one per instrument and day, `ObservedOn`: the session the list follows (`AfterSession`) for a run
  with a publication, otherwise the Tehran date of the read) with `MajorShareholderHoldings`.
  A list is stored only when its fingerprint (sorted key and shares) differs from the instrument's latest snapshot of an earlier
  day; the snapshot holds the whole list of that day. A second read on the same day replaces that day's snapshot, or removes it
  when the list is back to the earlier day's.
- Not stored: an empty list (`Empty`), a list whose percentages add up to more than 100.5 (`Refused`). Rows without a name, with
  shares ≤ 0 or a percent outside (0, 100] are dropped and counted (`RowsDropped`).
- Confirmed session (`ConfirmedThrough`, date, nullable; change `latest-session-date`, BUG-102): the latest session after which
  the list of a snapshot was read and found the same. An all-symbols run that checked the publication sets it on the snapshot it
  stores, or on the snapshot it found unchanged; a single-symbol run and a run without a checked session leave it as it is. It
  never moves backward. A same-day read that removes the day's snapshot hands its session to the snapshot before it; a
  backfill that removes a redundant stored snapshot hands its session to the newest backfilled one. Rows stored before the
  change start empty and are filled by the next all-symbols run (OQ-356): after the release, start one all-symbols run by hand.
  The admin page dates a list by the later of the day it started and this session (the as-of day) and, when the session left it
  unchanged, shows no change and one line naming the last change (OQ-355).
- `MajorShareholderSyncRuns`: every run and every scheduled attempt. A partial unique index allows one queued or running
  all-symbols run; a unique `SlotAt` makes each scheduled attempt run once.

### Worker (`MajorShareholdersSyncWorker`)

Every 15 seconds, when `Enabled` is on:

1. Marks runs whose lease (5 minutes, renewed while running) expired as `Abandoned`.
2. Runs a queued manual all-symbols run.
3. At a due slot of `ScheduleTehran` (a missed slot of the last 6 hours runs once after a restart), when `ScheduleEnabled` is on:
   reads the dated endpoint for the probe instruments (فولاد, فملی, شستا). The newest `dEven` is the published date; when it is not
   later than the `PublishedFor` of the last completed all-symbols run the attempt is recorded as `NoNewData`; when no probe answers,
   as `CheckFailed`; otherwise an all-symbols run starts. The Wednesday 22:00 slot and the four slots after it are the retries for
   the late Wednesday publication.
4. Change «schedule-retry» (owner, 2026-12-05): every slot is followed by a try every `ScheduleRetryMinutes` (default 30) until
   24:00 Tehran of its day — Saturday 19:00 → 19:30, 20:00 … 23:30. A follow-up is handled like a slot and recorded under its own
   time; it is skipped (no request, no row) once a scheduled all-symbols run of that slot or a later moment has `Completed`. A
   `Failed`, `Aborted` or `Abandoned` run does not stop the follow-ups. After a restart past midnight only the slot itself
   catches up, not its follow-ups. The admin page's «نوبت بعدی» shows the next follow-up while one is pending.
5. Change «dated-daily-read»: a `Completed` run that left shares Waiting does not stop the follow-ups. While the publication is
   the same, each follow-up starts a run over only the shares with no snapshot held through `AfterSession`; one with no share
   waiting stops them. A halted share stays Waiting and keeps its last list.
   BUG-138 (2026-12-09): a follow-up reads only shares that have at least one stored snapshot (a share with no list on TSETMC
   is left to the next full read), and a follow-up whose last run was itself a follow-up of the slot that resolved no share
   (`Changed + Unchanged = 0`) records `NoNewData` and reads nothing; a late list is picked up by the next 08:00 re-read.
6. Change «partial-publication» (BUG-126, owner 2026-12-08): TSETMC writes a session's dated lists **row by row** over a while
   (the rows of one list carry increasing `shareHolderShareID`s); a list read right after the new `dEven` first shows can hold
   only the rows written so far (1405/09/15: شگل without «گروه صنایع بهشهر», خزامیا without سایپا and نیوان), and the next
   session then shows the missing holders as «ورود». So:
   - **Settle time.** A newer published date seen less than `PublicationSettleMinutes` (default 60) ago is recorded as
     `Settling` (no read); the first sighting is the earliest `Settling` row of that `PublishedFor`. With 30-minute follow-ups a
     list first seen at 21:30 is read at 22:30.
   - **Morning re-read.** `VerifyTehran` (default Sunday–Thursday 08:00) are slots too. At one of them, when no newer list is out,
     the session the last completed run read is read again for all shares (trigger `Verify`, once per `PublishedFor`): a
     different list replaces the day's snapshot (`ReplaceDay`), one equal to the earlier day's removes it (`RemoveDay`), an equal
     one is confirmed. When a newer list is out, the moment is an ordinary scheduled run.
   - **No list while publishing.** In a run with a publication, a share whose stored list has holders and that gets no dated list
     at all is `Waiting` (the follow-ups read it again), not `Empty`.
7. Change «no-trading-day-retries» (BUG-144, owner 2026-12-10): a moment, slot or follow-up, is skipped (no probe, no row)
   when the last completed all-symbols run's `AfterSession` is on or after the latest closed session at that moment: the
   latest Saturday–Wednesday whose 12:30 Tehran close has passed (`TehranTradingSession`; official holidays are not known).
   Two moments still run: a follow-up that may re-read Waiting shares of its slot's run (the item 5 chain, until it goes
   idle), and a verify moment until the `Verify` run of the stored publication completed. So once Wednesday's lists are
   stored, Thursday has only the 08:00 re-read (and at most one Waiting re-read after it) and Friday nothing; the Thursday and
   Friday moments still check while Wednesday's lists are missing. «نوبت بعدی» skips such moments too. When a slot and another
   slot's follow-up fall on the same moment (Thursday 08:00), the moment counts as the slot's own.
8. Change «lists-from-1900» (BUG-148, owner 2026-12-13): TSETMC never publishes a session's lists before 19:00 Tehran, so
   item 7 counts a session as expected from 19:00 of its day (`TehranTradingSession.LatestPublishableAt`), not from its
   12:30 close. Once the 08:00 re-read (and its Waiting re-read) has the previous session, nothing is checked until the
   evening moment; follow-ups still check all day while the previous session's lists are missing.

A run reads one instrument at a time with `DelayBetweenRequestsMilliseconds` between them; one instrument's failure never stops
it, `MaxConsecutiveFailures` failures in a row stop it as `Aborted` (what it stored stays). A worker shutdown leaves it `Abandoned`.
Per read: `RequestTimeoutSeconds`, up to `MaxRetries` retries with jittered back-off on a timeout, 5xx, 429 or transport error
only, answers above 1 MB fail.

### Admin

Page «سهامداران عمده» (`/admin/data/shareholders`, «عملیات داده» → «منابع داده»), API
`api/v1/admin/tsetmc/shareholders` (`DataAdmin`):

| Method | Route | Does |
|---|---|---|
| POST | `/sync` with `{}` | Queues an all-symbols run for the worker (202), or returns the active one (200). |
| POST | `/sync` with `{"instrumentCode":"…"}` | Reads one share now (200; 503 when TSETMC fails, 404 when not an ordinary share). |
| POST | `/repair-sessions` with `{"sessions":["2026-12-05","2026-12-06"],"dryRun":true,"checkInstrumentCodes":["…"]}` | Change «partial-publication»: queues a re-read of 1–5 sessions (oldest first) for all shares (202; 409 while an all-symbols run is active). For each session the list dated after it is read and the storage rule applied to that session's day; `dryRun` (default `true`) writes nothing. Per-session counts (inserted, replaced, removed, unchanged, waiting, empty, failed) and the read lists of up to 5 check shares are on the run's `repair` in `/status`. |
| GET | `/status` | Switches, schedule, next attempt, last published data, active run, 20 recent runs. |
| GET | `/instruments?query=فولا` | Symbol search over ordinary shares. |
| GET | `/{instrumentCode}` | The stored list, the changes against the snapshot before it, and the stored dates. |

With `Enabled` off every request to TSETMC is refused (409); the stored data can still be read. Instrument codes are JSON strings.

### Configuration (both switches default off)

```json
"TsetmcShareholders": {
  "Enabled": false,
  "ScheduleEnabled": false,
  "ScheduleTehran": [ "Saturday 19:00", "Sunday 19:00", "Monday 19:00", "Tuesday 19:00", "Wednesday 22:00",
                      "Thursday 00:00", "Thursday 08:00", "Thursday 20:00", "Friday 20:00" ],
  "BaseUrl": "https://cdn.tsetmc.com/api/",
  "RequestTimeoutSeconds": 10,
  "DelayBetweenRequestsMilliseconds": 300,
  "MaxRetries": 2,
  "RetryDelayMilliseconds": 1000,
  "MaxConsecutiveFailures": 20,
  "BackfillMaxDays": 400,
  "ScheduleRetryMinutes": 30,
  "VerifyTehran": [ "Sunday 08:00", "Monday 08:00", "Tuesday 08:00", "Wednesday 08:00", "Thursday 08:00" ],
  "PublicationSettleMinutes": 60
}
```

Optional: `ProbeInstrumentCodes` (default the three above), `MaxResponseBytes`. A list in the environment replaces the default
list (`TsetmcShareholders__ScheduleTehran__0=…`). Start-up refuses a base URL that is not absolute `https` ending in `/`, a slot
that is not `<English day> HH:mm`, a timeout outside 1–60 s, a pause below 100 ms, more than 3 retries, a failure limit below 5, a `BackfillMaxDays` outside 1–400, a `ScheduleRetryMinutes` other than 0 (off) or 5–180, and a `PublicationSettleMinutes` outside 0 (off)–240.

### Runbook

1. Deploy; the API applies the migration `Feature181MajorShareholders` (three new tables) at start-up.
2. Set `TsetmcShareholders__Enabled=true` in the server `.env` (API and worker read it) and run `docker compose up -d api worker`.
3. On the page, read one symbol («دریافت این نماد»), then «دریافت برای همه نمادها». Check the worker log for
   "Major shareholders run … ended Completed" and for the warnings "Major shareholders: <symbol> … failed".
4. Scheduled runs: add `TsetmcShareholders__ScheduleEnabled=true` and run step 2's command again.
5. Stop: set `Enabled=false` and run step 2's command again. Nothing else depends on this data yet.

### Chat answer (Feature 182)

Spec: `specs/182-major-shareholders-answers/`. «سهامداران عمده فولاد» in chat is answered from the stored snapshots only; no
request goes to TSETMC at answer time, so it works with `TsetmcShareholders:Enabled` off as long as lists are stored. Switch:
`MajorShareholdersAnswers:Enabled` (default false; `MajorShareholdersAnswers__Enabled=true` in the server `.env`, then
`docker compose up -d api`). A snapshot is shown as «پس از معاملات <day>» with the `AfterSession` of its run, or its `ObservedOn`
when it was backfilled; a daily snapshot whose run recorded no session is shown as «دریافت‌شده در <ObservedOn>». Values use the
newest stored daily closing price on or before that day (not older than 7 days). Before switching on, check capital increases
on real data (AC-16 of the spec). Since change 181 `latest-session-date` (BUG-102) the card (schema version 2) is dated by the
as-of day (the later of that day and the snapshot's `ConfirmedThrough`), the 7-, 30- and 90-day bases count back from it, and
the latest set is «آخرین روز معاملاتی»: empty, with «بدون تغییر از <day>» in the header and a sentence naming the last change,
when the latest session left the list unchanged (OQ-354). Version-1 cards stored before the change keep their wording.

### History backfill (change `history-backfill`)

Spec: `specs/181-tsetmc-major-shareholders/changes/history-backfill/`. Reads the lists of earlier days once, so a share has its
history before the first daily read. Started by an admin only; no switch of its own (needs `Enabled`).

**The dated call as a source of lists** (probed 2026-12-03, فولاد and شستا). An answer holds the list dated on or before the asked
date and the next list; at or after the newest list it holds that list alone; before a share's first list it holds none
(`{"shareShareholder":[]}`). The service answers back to 2010 in 0.1 – 0.3 s with 1 – 12 KB.

**The walk** (`ShareholderHistoryWalk`). Ask for the start date, then always for the day after the newest list date seen: the
answer brings that date again or the next one or two, so no list date is skipped and consecutive sessions cost one request for
two lists. Before the first list the walk steps 7 days at a time. It ends at the newest list, at the end of the period, or — as a
failure — after more requests than days in the period + 5.

**Dating** (`ShareholdingHistoryRule`, OQ-345). Of two neighbouring list dates (P, X) the list dated X is the list after the trades
of P. It is stored with `ObservedOn` = P (the day the daily read would have stored it) and `ProviderDate` = X (the provider's own
date, null for daily snapshots). The first list of a walk has no known predecessor and is not stored. This reading is verified
for 2024-12 – 2026-12, where list dates are sessions; in 2020 and 2022 TSETMC dated lists on Thursdays, so a backfill asks for at
most `BackfillMaxDays` (400) days.

**Storing.** Only days before the instrument's oldest snapshot; the usual list rules (key, merged rows, refused above 100.5%);
a list equal to the one before it is not stored. When the newest backfilled list equals the oldest stored snapshot, that
snapshot is removed in the same transaction (OQ-346): the list was in force since the earlier day. An instrument is stored whole
or not at all.

**The run.** Scope `Backfill` in `MajorShareholderSyncRuns` (all symbols, or one when `InstrumentCode` is set) with `BackfillFrom`,
the cursor `LastInstrumentCode`, `Attempts` and `SnapshotsStored`; one queued or running backfill at a time (second partial
unique index). The worker runs it as the third step of its cycle, in instrument-code order, one request at a time with
`DelayBetweenRequestsMilliseconds` between requests, saving the cursor after each instrument.

- Daily work first: before each instrument the backfill goes back to `Queued` when a scheduled moment is due and not recorded, or
  an all-symbols run is queued or running; it continues on a later cycle.
- A worker shutdown re-queues it. A lease that ran out (a crash) re-queues it with `Attempts` + 1; at 10 it is `Abandoned`.
- `MaxConsecutiveFailures` failed instruments in a row end it as `Aborted`; those instruments are taken off its progress, so
  «ادامه» reads them again.
- «توقف» sets it to `Aborted`; the worker ends at its next save and never overwrites that status.
- Starting a backfill of the same depth again reads only the instruments that do not reach back that far yet.
- Counts: `Changed` / `Unchanged` / `Empty` / `Failed` are instruments (got snapshots / already reached back / no list in the
  period / failed), `Refused` skipped lists, `SnapshotsStored` snapshots.

| Method | Route | Does |
|---|---|---|
| POST | `/backfill` with `{"days":45}` or `{"days":45,"instrumentCode":"…"}` | Queues a backfill (202), or returns the active one (200). 400 depth outside 1 – `BackfillMaxDays`, 404 not an ordinary share, 409 switched off. |
| POST | `/backfill/{runId}/stop` | Stops a queued or running backfill (200; 409 already ended). |
| POST | `/backfill/{runId}/resume` | Queues a stopped or abandoned backfill again (202; 409 otherwise or when another is active). |
| GET | `/status` | Also `backfill` (the active or latest one), `ordinaryShares`, `delayBetweenRequestsMilliseconds`, `backfillMaxDays`. |

Cost for about 700 shares at 300 ms: 45 days ≈ 12 – 23 thousand requests, 1.5 – 3 hours; 90 days about twice that; 365 days
≈ 90 – 170 thousand requests, 11 – 21 hours. The page shows the estimate before a start.

Runbook: after the migration `Feature181ShareholderBackfill`, on the page choose a symbol and «دریافت گذشتهٔ <نماد>» with 45 days,
then run the first query of `docs/sql-queries/major-shareholders-backfill-check.sql` and compare three days with TSETMC's site.
Then start «شروع دریافت برای همه نمادها» in the evening; when it ends `Completed`, the second query must return no row. Worker log:
"Major shareholders backfill … ended Completed".

## Migration Phases (spec 054)

| Phase | Status | Description |
|-------|--------|-------------|
| 1 — Bridge Stabilization | ✅ Complete | StockMarketDb = MigrationBridge, provenance columns, ITsetmcDirectFeedSyncService stub |
| 2 — Direct TSETMC Provider | ✅ Complete | TsetmcWebServiceClient SOAP adapter, full normalizers, DataAdmin endpoints |
| 2b — Scheduled Worker | ✅ Complete | TsetmcPollingWorker with IRST market-hours schedule |
| 3 — Parallel Validation | ✅ Complete | MarketQuoteMismatches table, TsetmcValidationService, mismatch DataAdmin endpoints |
| 4 — Cutover | ✅ Complete | PersistedMarketDataProvider uses IMarketQuoteSourcePriority; set `MarketQuoteSourcePriority:PrimarySourceName` = `TsetmcWebService` to cut over, `StockMarketDb` to roll back |

### Phase 4 Cutover Runbook

1. Verify Phase 3 mismatch rate is acceptable via `GET /api/v1/admin/tsetmc/mismatches`.
2. Confirm `POST /api/v1/admin/tsetmc/status` shows `IsOperational=true`.
3. Set `MarketQuoteSourcePriority:PrimarySourceName` = `"TsetmcWebService"` in config (already set in `appsettings.json`).
4. Optionally set `StockMarketDbPolling:Enabled` = `false` to stop the bridge polling.
5. To roll back: set `PrimarySourceName` = `"StockMarketDb"` and re-enable polling. No code change required.
