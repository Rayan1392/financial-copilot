# User Story: Feature 199 Phase 0 — Technical Analysis Data Foundation

## Feature Folder

`199-technical-analysis/phase-0-data` (phase 0 of Feature 199; later phases get their own folders and Gate B)

## Layers / Area

Layers: database, backend, frontend (admin only), ops
Area: FinancialData, Administration

## Priority

P1

## Complexity

L

## Depends On

169-options-analytics (adjusted prices, `PriceFirst/Min/Max`, `InstrumentTradingStates`), 177 (`TradingInstruments.TotalShares`)

## References

- `specs/199-technical-analysis/design-proposal.md` (Gate A approved 2026-12-11), sections §3, §4, §13, §13.1, §14 phase 0
- `specs/169-options-analytics/design-proposal.md` §5.6 (backward adjustment), `docs/stockmarketdb-*.md` (bridge rows)
- Code: `AdjustedPriceService` / `IRawDailyPriceReader` / `IPriceAdjustmentEventStore` (`Application/FinancialData/MarketPrices/AdjustedPriceContracts.cs`), `BackwardAdjustment` (`Domain/Financial/MarketPrices/Adjustments/`), `TsetmcDirectFeedSyncService.SynchronizeDailyTradesAsync`, `ITsetmcWebServiceClient.GetDailyTradesAsync` (`TradeOneDay`, flows 0–7) and `GetDailyIndicesAsync` (`IndexB2`), `ITsetmcOptionWebServiceClient.GetBestLimitsAsync` (`BestLimitsAllIns`), `ITsetmcInstrumentStateWebServiceClient`
- Data model: `FinancialIngestionDbContext` — `TradingInstruments`, `DailyInstrumentTrades`, `DailyIndexSnapshots`, `PriceAdjustmentEvents`, `InstrumentTradingStates`
- Open questions: OQ-476 (history depth), OQ-477 (universe/eligibility), OQ-485 (EOD book capture), OQ-486 (base-volume periods), OQ-493 (phase-1 scope checkpoint)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As Sapio's owner and the technical-analysis engine,
I want a verified, versioned and adjusted daily price history (shares, ETFs incl. gold funds, and market indices) with
explicit data-quality flags, plus a coverage report,
so that phase 1 can compute TradingView-style ratings, crossovers and screeners on data we can trust, and the owner can
fix phase-1 scope from real coverage numbers.

## Business Context

No user-visible feature ships in this phase. Every later phase (gauges, screeners, structure, divergences, patterns,
radar) reads these bars. The owner named history depth and adjusted-data quality as the main project risk (design §0.1
note 2); this phase measures it before scope is fixed.

## Scope

- Depth probe of TSETMC `TradeOneDay` (each flow) and `IndexB2` back to 5+ years; report.
- Resumable historical backfill of daily bars and index values to the depth the owner approves from the probe.
- Adjusted daily bars (open, high, low, close, last, volume) precomputed and stored, using the single F169 rule.
- Data and bar versioning (`DataVersion`, bar revisions) per design §13.1.
- Bar flags: fact flags and defect flags (design §4.3); the per-indicator requirement matrix as a domain artifact with
  tests (consumed from phase 1).
- End-of-day level-1 order-book capture for shares and ETFs (queue evidence from now on).
- Base volume stored daily if TSETMC publishes it in a service we already call (verified in the probe).
- `InsCode` continuity check for symbol renames and market transfers.
- Universe classification (share, equity ETF, leveraged ETF, gold/commodity ETF, index; excluded kinds) and the
  eligibility policy (config hypotheses).
- Admin coverage tab and the phase-0 coverage report for the owner's scope checkpoint (OQ-493).

## Out Of Scope

- Any indicator, rating, signal, screener, card or chat route (phase 1+).
- Intraday history.
- Base-volume rule periods (OQ-486): stored as config later; this phase only stores the per-day base volume value.
- Changes to the option analytics consumers of `IAdjustedPriceService` beyond keeping their contract.

## Functional Requirements

1. **Probe.** An admin-triggered, read-only probe calls `TradeOneDay(date, flow)` for flows 0–7 and `IndexB2(date)` for
   sample dates (e.g. first trading Saturday of each quarter back to 1398 or as far as data exists) and reports per
   year and flow: rows, instruments, share of rows with positive `PriceFirst/Min/Max`, failures. It also reports whether
   the `Instrument` or `InstrumentsState` responses we already call carry a base-volume column. No data is written.
2. **Backfill.** A resumable job fills `DailyInstrumentTrades` and `DailyIndexSnapshots` for every trading date from a
   configured start (owner-approved after the probe) to the existing feed's first date, one date at a time, flows
   0–7, with the existing client timeouts/retries, a stored cursor, pacing (configurable delay between calls), a
   maximum calls per run, and dry-run mode (counts only). It never overwrites a row the direct feed already stored; a
   value differing from an existing row is logged as a discrepancy, not written. Weekend skipping uses Thursday/Friday
   (existing `IsWeekend`); holidays are detected as dates with no rows in any flow and recorded.
3. **Adjusted bars.** A stored adjusted daily bar per (instrument, trading date): adjusted open/high/low/close/last,
   raw values, factor, adjusted volume, flags, `DataVersion`. Built with the same as-of backward adjustment as F169
   (`AdjustedPriceService` and the new store must give the same adjusted close for every day; a test enforces it).
   Rebuilt for an instrument when a new or changed `PriceAdjustmentEvents` row or a bar revision arrives. Earlier
   bar generations are kept.
4. **Volume adjustment.** Volume is divided by the factor only when `TotalShares` changed around the event's ex-date;
   otherwise unadjusted with `volume-unadjusted` for 20 trading days after the event (design §4.5).
5. **Versioning.** `DataVersion` per instrument = hash of its applied adjustment events + bar revision counter.
   Corrections to a stored raw bar create a revision row with the old value; nothing is deleted.
6. **Flags.** Each adjusted bar carries fact flags (`limit-close`, `queue-evidence`, `post-halt`, `below-base-volume`,
   `zero-trade-day`) and defect flags (`missing-ohlc`, `missing-last`, `close-outside-range`, `volume-unadjusted`,
   `provisional-adjustment`, `limit-unknown`) by the rules of design §4.2–§4.5. `limit-close` uses the stored band when
   one exists for that day, otherwise the band-in-force table from config; with neither, `limit-unknown`.
7. **Requirement matrix.** A domain type maps each planned indicator family to the fields it needs and the defect flags
   that invalidate it, with per-consumer tolerances as config (design §4.3). Unit-tested; not yet used by any answer.
8. **EOD order book.** After the session ends, one `BestLimitsAllIns` read per relevant flow stores level 1 (best bid/ask
   price, volume, order count, time) for shares and ETFs in a new table; `queue-evidence` is set when the close is at a
   band limit and the opposite side is empty while the limit side has volume.
9. **Base volume.** If the probe finds a base-volume column in a service we already call, store it per instrument per
   day; otherwise record "not available" in the report and open a question.
10. **InsCode continuity.** A check lists symbols whose `InsCode` changed (same Persian symbol, disjoint date ranges,
    price continuity within the band) and stores confirmed links for the engine to join histories. Links are proposed
    by the check and confirmed by the owner in the admin tab.
11. **Universe and eligibility.** Instrument classification (share / equity ETF / leveraged ETF / gold-commodity ETF /
    index / excluded) from TSETMC instrument kind, group and market codes plus F187 category where available; unknown
    kinds are listed for review, never guessed. Eligibility per design §4.8 with thresholds as config, evaluated daily.
12. **Coverage report and admin tab.** «پوشش داده تکنیکال» tab in the admin data section (tabs, compact, filters, per the
    owner's admin UI rule): per universe class, symbols with ≥ 1, 2, 4, 5 years of usable bars, O/H/L completeness,
    defect-flag rates, adjustment verification rate, holidays found, backfill cursor and run status, InsCode links
    awaiting confirmation, and the count of the 26 rating votes computable daily and weekly. Exportable as the report
    for OQ-493.
13. **`IAdjustedPriceService`.** Keeps its contract; `MaxTradingDays` raised to cover the approved depth; it reads the new
    store where present.

## Data / Schema

`FinancialIngestionDbContext`, one migration (names final at implementation, following existing conventions):

- `AdjustedDailyBars` (TradingInstrumentId, TradingDate, Generation, DataVersion, raw O/H/L/C/Last/Volume,
  Factor, adjusted O/H/L/C/Last/Volume, FactFlags, DefectFlags, ComputedAt, SupersededAt). Unique (instrument, date,
  generation); index (instrument, date) where current.
- `DailyBarRevisions` (DailyInstrumentTradeId, RevisedAt, Field, OldValue, NewValue, Source).
- `EndOfDayBestLimits` (TradingInstrumentId, TradingDate, BidPrice, BidVolume, BidOrders, AskPrice, AskVolume,
  AskOrders, ObservedAt). Unique (instrument, date).
- `InstrumentBaseVolumes` (TradingInstrumentId, TradingDate, BaseVolume) — only if the probe finds a source.
- `InstrumentIdentityLinks` (FromInstrumentId, ToInstrumentId, LinkDate, Evidence, Status, ConfirmedBy, ConfirmedAt).
- `TechnicalUniverseMemberships` (TradingInstrumentId, Class, Eligible, Reasons, EvaluatedOn).
- `HistoricalBackfillRuns` (Id, Kind, From, To, Cursor, DryRun, Calls, Rows, Discrepancies, Status, StartedAt,
  FinishedAt, Error).
- Config: band-in-force table, eligibility thresholds, defect tolerances, pacing.

Retention: none of these tables is purged (event study and reproducibility need full history).

## API (if any)

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/admin/technical-data/probe` | sample plan (optional) | probe report | Admin only; read-only to the database |
| POST | `/api/v1/admin/technical-data/backfill` | from, to, dryRun | run id | Admin only; one run at a time |
| GET | `/api/v1/admin/technical-data/backfill/{id}` | — | run status | |
| GET | `/api/v1/admin/technical-data/coverage` | class filter | coverage report | Exportable |
| GET/POST | `/api/v1/admin/technical-data/identity-links` | confirm/reject | links | Admin only, audited |

## AI Query Path (if any)

None in this phase.

## UI (if any)

Admin only: tab «پوشش داده تکنیکال» under the admin data pages, with sub-tabs «پوشش», «اجرای بک‌فیل», «پیوند نمادها»,
filters by universe class and years of history. No user-facing screen.

## Non-Functional Requirements

- Outbound TSETMC calls reuse the existing client (timeouts, bounded retries, error mapping); the backfill runs one call
  at a time, paced, stoppable, restartable from its cursor, and never runs during market hours by default (config).
- The probe and backfill never block the live feed; a live-feed run takes precedence (the backfill yields).
- Rebuild of adjusted bars is per instrument and idempotent; failures are isolated and counted.
- Logs: per date and flow row counts, discrepancies, rebuilds, durations; no secrets.
- Admin endpoints require the existing admin permission; identity-link confirmations are audited.

## Acceptance Criteria

- [ ] The probe report lists, per year and flow, rows, instruments and O/H/L completeness, without writing data.
- [ ] A dry-run backfill reports counts only; a real run resumes from its cursor after a stop and never overwrites a
      stored row (differences are listed as discrepancies).
- [ ] For every instrument and day, the stored adjusted close equals `AdjustedPriceService`'s adjusted close for the
      same as-of date (test over fixtures with capital increases, dividends and provisional events).
- [ ] A new adjustment event creates a new generation for that instrument; the previous generation is unchanged and
      still readable.
- [ ] Volume is adjusted only where `TotalShares` changed; otherwise `volume-unadjusted` is set for 20 trading days.
- [ ] `limit-close` never implies `queue-evidence`; `queue-evidence` appears only with an end-of-day book row showing it.
- [ ] Bars missing O/H/L carry `missing-ohlc`; no stored raw value is altered by any phase-0 code.
- [ ] The requirement matrix test shows: `missing-ohlc` invalidates H/L consumers and not close-only consumers;
      `limit-close` invalidates nothing.
- [ ] Every instrument in the backfill has a universe class or appears in the "unknown kind" list.
- [ ] The admin coverage tab shows the report fields of requirement 12 and exports them.
- [ ] Existing option analytics tests that use `IAdjustedPriceService` pass unchanged.

## Assumptions

- `TradeOneDay` and `IndexB2` accept historical dates (the client's default `DailyTradeFromDate` of 2020-01-01 suggests
  so; unverified until the probe).
- Delisted instruments appear in `TradeOneDay` for dates they traded; they are kept (`IsActive = false`) for
  survivorship-safe studies.
- Implementation note (B2, 2026-12-11): codes unknown to `TradingInstruments` are stored in `HistoricalOrphanDailyBars`
  instead of new catalog stubs, because several catalog readers (fund portfolio symbol matching) look symbols up without
  an `IsActive` filter and old duplicate symbols would make them ambiguous. B10 (identity links) and the coverage report
  read the orphan table. Backfilled rows use the direct-feed provider name and id, and are inserted beside any
  StockMarketDB bridge row of the same day (readers already handle several providers per day); the bridge row is never
  changed, differences are listed as discrepancies.
- The band-in-force history (percent by market and period) is supplied by the owner or analyst as config; until then
  old bars get `limit-unknown` (OQ-486 covers base-volume periods; band history is listed in the same request).
