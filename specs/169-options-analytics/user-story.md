# User Story: Options Analytics Foundation — Adjusted Prices and Pricing Kernel (Phase P0)

## Feature Folder   `169-options-analytics`
## Layers / Area    database, backend · FinancialData
## Priority         P1
## Complexity       XL
## Depends On       167-option-chain-data-and-exercise-ranking, 168-option-comparison-answers
## References       [design](design-proposal.md) (Gate A approved 2026-11-29; sections 2, 3, 4, 5.1–5.6, 6, 7, 8, 11, 12), `docs/domain-glossary.md` (Option Market), `docs/tsetmc-webservice-datasource.md`, `docs/option-comparison-answers.md`, `docs/architecture.md`, `specs/054-stockmarketdb-to-tsetmc-direct-feed-migration` (provider-agnostic price readers), `FinancialIngestionDbContext` (`DailyInstrumentTrades`, `TradingInstruments`, `StockMarketSyncStates`, `OptionContracts`)

Phases P1 (contract analytics, Feature 170), P2 (scenarios, 171) and P3 (screening, 172) get their own folders
and gates later (OQ-195).

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As the Sapio analytics platform (and, through it, investors reading option answers),
I want one trusted adjusted price history and one deterministic option pricing kernel,
so that volatility, theoretical values and every later options analysis rest on correct, reproducible figures.

## Business Context

Feature 168 already shows a Black–Scholes price and implied volatility, but its 90-day historical volatility uses
raw closes, so a capital increase or cash dividend inside the window inflates it. The coming option analytics
(Greeks, scenarios, screening) need adjusted prices, HV over 30/60/90 days and a single tested kernel. Adjusted
prices are also useful to every other Sapio analysis, so they are built as a shared service.

## Scope

1. TSETMC `AdjPrice` ingestion: client method on the existing SOAP client, `PriceAdjustmentEvents` table,
   idempotent per-flow sync (flows 1, 2, 4), admin sync endpoint, Worker job behind a switch (default off).
2. Read-only diagnostics: boundary check of `DEven` (H1/H2 match counts) and price-history coverage per option
   underlying (admin endpoints; run by the owner on production).
3. Shared `AdjustedPriceService`: backward adjustment as of a date, no look-ahead, event rules of design 5.6
   (duplicates, chained rows, conflicts, factors above 1, revisions, missing rows, provisional factor), admin
   read endpoints.
4. Pricing kernel in the Domain: Black–Scholes–Merton with dividend yield, the five Greeks, implied volatility
   (Newton with bisection fallback), HV over 30/60/90 returns, double-precision normal CDF.
5. Feature 168 moved onto the kernel and the adjusted series (OQ-199).
6. Market data completeness: open/low/high on `DailyInstrumentTrades`; daily price band and trading status;
   option contract term-change log; dated risk-free rate history with an admin endpoint.

## Out Of Scope

- New chat capabilities, cards, APIs for end users (Features 170–172).
- Cash dividend forecasts and Codal corporate-action ingestion (only if contracts turn out not to be adjusted for
  dividends; OQ-189).
- Trading holiday calendar, writer margin, order-book history.

## Functional Requirements

1. `AdjPrice` rows are stored as events with factor PClosing ÷ PClosingNoAdj; raw trade rows are never modified.
2. A repeated sync with the same response changes nothing; changed values create a revision; a missing key is
   marked `MissingFromSource` unless the response shrank by more than 20% or is empty, in which case the sync fails
   visibly and nothing is marked.
3. The `DEven` boundary rule is the one that the production check confirms with ≥ 99% matches; otherwise work on
   items 3–5 stops and the owner decides.
4. Adjusted close(t | A) = RawClose(t) × Π f_e over applied events with t < b_e ≤ A; no event with b_e > A and no
   data dated after A is used.
5. Event statuses and their effect follow design 5.6 exactly.
6. HV windows of 30, 60 and 90 log returns on the adjusted series, × √240; a short window yields no figure.
7. The kernel is pure (no I/O, no clock, no AI dependency) and deterministic.

## Data / Schema

`FinancialIngestionDbContext`, one migration, all additive:

- New `PriceAdjustmentEvents` (design section 6).
- New `InstrumentTradingStates` (band, status per instrument and day).
- New `OptionContractTermChanges`.
- New `RiskFreeRates`, seeded with 0.415 effective from 2026-11-28, source "OQ-178 fixed-income fund yield".
- `DailyInstrumentTrades`: nullable `PriceFirst`, `PriceMin`, `PriceMax`.
- `StockMarketSyncStates`: new dataset keys `Tsetmc_AdjPrice_Flow1|2|4`.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| POST | `/api/v1/admin/tsetmc/adjprice/sync` | `flow` optional | counts per status per flow | DataAdmin; 503 on provider failure |
| GET | `/api/v1/admin/market/price-adjustments/boundary-check` | — | H1 and H2 match counts, samples of mismatches | DataAdmin; read-only |
| GET | `/api/v1/admin/market/price-history/coverage` | — | per option underlying: trading days stored, first date, HV windows possible | DataAdmin; read-only |
| GET | `/api/v1/admin/market/prices/{symbol}/adjusted` | `from`, `to`, `asOf` | raw, factor, adjusted, events per day | DataAdmin; ≤ 750 days |
| GET | `/api/v1/admin/market/price-adjustments` | `status`, page | events needing attention | DataAdmin; ≤ 200 per page |
| PUT | `/api/v1/admin/options/risk-free-rate` | rate, effectiveFrom, source, note | stored row | DataAdmin; audited; 0 ≤ rate ≤ 2 |

## AI Query Path

None. Feature 168's answer path keeps its route; only its HV input and pricing kernel change.

## UI

None.

## Non-Functional Requirements

- Outbound calls reuse the TSETMC client's timeout, retry and error mapping; the sync is restartable and a failed
  flow leaves stored events and its watermark untouched.
- Each sync logs per flow: rows read, new, revised, missing, conflicts, mismatches, rejected, duration.
- Bounded reads: adjusted series ≤ 750 trading days per request; admin lists paginated.
- No credentials, server addresses or `.env` values in code, tests, fixtures or docs.

## Acceptance Criteria

- [x] AC-01: `AdjPrice` events for flows 1, 2 and 4 are stored in `PriceAdjustmentEvents`; `DailyInstrumentTrades` rows are never modified; a repeated sync with the same response changes nothing.
  Fixtures, PostgreSQL and the owner's production run (2026-11-29: 12,451 rows, 0 malformed).
- [x] AC-02: Duplicate, chained, conflicting, revised, missing and greater-than-one events follow design 5.6 and are listed by the admin endpoint when they need attention.
  Stage 1: duplicates, revisions, missing groups. Stage 2: chains (also across dates before one ex-date), conflicts, factor bounds; `GET …/price-adjustments?status=`.
- [x] AC-03: The boundary check reports H1 and H2 match counts on production; the coded rule is the one with ≥ 99% matches.
  Neither H1 nor H2 was testable (no trade on any `DEven`); the owner decided H3 and the SQL check agreed (OQ-203, design 5.6). Coded as `AdjustmentBoundaryRule`.
- [ ] AC-04: The adjusted series of each reference symbol (OQ-205) matches TSETMC's adjusted history within 1 rial or 0.1% on every fixture day.
- [x] AC-05: A series as of date A never uses an event with ex-date after A or data dated after A (property tests).
- [x] AC-06: Black–Scholes–Merton price and the five Greeks match reference values within 1e-4 (price) and 1e-3 (Greeks); put–call parity and finite-difference checks hold on a grid.
- [x] AC-07: Implied volatility round trip recovers σ within 1e-4 on the test grid; no figure and a reason when no solution exists.
- [x] AC-08: HV 30, 60 and 90 use adjusted closes; a capital increase or cash dividend inside the window does not change HV.
- [x] AC-09: Feature 168 uses the kernel and the adjusted series; its outputs are unchanged on fixtures without adjustments (apart from the documented normal-CDF precision), and its 90-day HV no longer jumps across an adjustment.
- [x] AC-10: Open, low and high, the daily price band and trading status are stored for underlyings and option contracts; an option contract's term change is logged.
  Production run 2026-11-29: 0 malformed band/status rows, 1,841 instruments updated (column names confirmed).
- [x] AC-11: The risk-free rate is read from the dated history; Feature 168 uses the rate effective at its valuation date.
- [x] AC-12: The kernel and adjustment logic have no dependency on infrastructure or AI packages (architecture test).

## Assumptions

- `AdjPrice`'s full response per flow stays small (flow 1: 8,805 rows on 2026-11-29), so a full reconcile per sync
  is affordable.
- TSETMC web-service methods for the price band and trading status exist in `TsePublicV2`: confirmed from the WSDL
  on 2026-11-29 (`StaticThresholds(Flow)`, `InstrumentsState(Flow)`). The WSDL does not describe their result
  columns; they are read as `PSGelStaMax`, `PSGelStaMin`, `CEtaval`, `DEven`, `HEven` (TSETMC's documented names).
  Rows without them are counted as malformed; the first production run (2026-11-29) had 0 malformed rows, so the
  names hold.
- Implied volatility at or below the no-arbitrage floor is reported as the solver's lower bound (0.01) instead of
  the bisection midpoint the old Feature 168 code returned; on the 168 test grid this changed 15 deep
  in-the-money points. The rest of 168's pinned outputs are unchanged apart from one IV rounding step
  (0.7024 → 0.7025, normal-CDF precision).
- Reference symbols and their adjusted history (OQ-205) come from the owner; until then AC-04 cannot be checked.
