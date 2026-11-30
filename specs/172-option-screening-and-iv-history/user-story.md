# User Story: Option Screening and IV History (options analytics P3)

## Feature Folder

`172-option-screening-and-iv-history`

## Layers / Area

Layers: backend | database | frontend | telegram-gateway (text only)
Area: FinancialData | AI | Scanner

## Priority

P2

## Complexity

L

## Depends On

169-options-analytics, 170-option-contract-analytics

## References

- `specs/172-option-screening-and-iv-history/design-proposal.md` (approved at Gate A on 2026-11-29; section 9 records
  what planning found)
- `specs/172-option-screening-and-iv-history/ux-requirements.md` (owner, 2026-11-29)
- `specs/169-options-analytics/design-proposal.md` (sections 5.9, 6, 7, 8, 9, 10), `specs/170-option-contract-analytics/`
- `docs/domain-glossary.md` (Option Market), `docs/option-contract-analytics.md`, `docs/tsetmc-webservice-datasource.md`
- Data model: `FinancialIngestionDbContext` (`OptionContracts`, `OptionOrderBookLevels`, `DailyInstrumentTrades`,
  `LatestMarketQuotes`, `InstrumentTradingStates`, `RiskFreeRates`, `PriceAdjustmentEvents`)

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As an options trader or investor,
I want to filter and sort listed contracts across underlyings and to compare an underlying's implied volatility with
its own past,
so that I can find the contracts that match my criteria and read today's volatility in context.

## Business Context

Features 168–171 answer questions about one underlying or one contract. This feature answers questions across
contracts («اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵») in the web chat, the phone workspace and
Telegram. It stays neutral: filters and sorting, never a signal or a recommendation (OQ-193).

## Scope

- Daily per-contract analytics snapshot, its job, retention and admin endpoint.
- Backfill of the history from stored daily closes, with a dry run (OQ-211, OQ-220).
- IV rank and IV percentile in Feature 170's volatility answer (OQ-212, OQ-221).
- Screener use case and API; chat capability `option_screen`; Telegram text; billing.
- Screen card and the IV history part of the volatility card, to `ux-requirements.md`.

## Out Of Scope

Full order-book history, IV surface interpolation, IV alerts, saved screens, screening inside the company scanner,
answer image share, a dedicated screener page, editing filters inside the card, follow-up questions on a screen,
a starter card or menu item for the screener (→ `specs/backlog.md`).

## Functional Requirements

### Snapshot

1. One row per contract and trading date in `OptionDailyAnalytics`, computed by Feature 170's calculator. No formula
   is repeated.
2. `Source = EndOfDay` uses Feature 170's price basis (mid, else the day's last trade, else none) and the book at the
   time of the run. `Source = Backfill` uses the option's closing price of that date and stores no bid, ask, spread or
   depth.
3. Rerunning the latest trading date with unchanged inputs changes nothing; changed inputs update the row. For an
   earlier date the job only inserts missing rows. A backfill never replaces an `EndOfDay` row.
4. One underlying per batch, one transaction each; a failed underlying is logged and counted and does not stop the
   others.
5. Rows older than three years are deleted in a bounded batch per run.

### Backfill

6. For each date from the first stored option daily trade up to the day before the first snapshot: only contracts that
   have stored terms, traded on that date and were listed then (`BeginDate` ≤ date ≤ `ExpiryDate`).
7. A (contract, date) is skipped when the underlying has an applied price adjustment with an ex-date after that date,
   because the stored strike may be the adjusted one (OQ-220).
8. The rate is the one in force on the date; before the first `RiskFreeRates` row, that first rate (OQ-211). HV uses
   the adjusted series as of the date (no look-ahead).
9. A dry run writes nothing and reports, per underlying, the days that would get rows and the days that would get an
   at-the-money IV value.

### IV history (OQ-221)

10. Per underlying and side (calls and puts separately), one value per day: the IV of the contract with the nearest
    expiry at least 14 calendar days away whose strike is nearest the underlying price and within 10% of it. A day
    without such a contract or IV has no value.
11. Window: the last 240 snapshot trading days up to the latest one. With fewer than 60 values, no rank or percentile;
    the answer states how many exist.
12. Rank = (latest − min) ÷ (max − min); no figure when max = min. Percentile = share of the window's values strictly
    below the latest one.
13. The answer states the latest value and its date, window dates, value count, how many values are backfilled and the
    date up to which the history is computed from closing prices.

### Screener

14. Universe (OQ-202): contracts of the latest `EndOfDay` snapshot that are not expired, neither contract nor
    underlying halted, and have a current book or a trade today. Optional single underlying.
15. Two time bases, always stated apart: market price, theoretical value, difference, IV, IV ÷ HV90, Greeks, effective
    leverage, volume and trade value come from the snapshot; bid, ask, relative spread and level-1 depth from the
    current book (Feature 168 freshness rule); open interest from the latest contract sync. No IV is solved per request.
16. Filters, all optional and bounded: side; days to expiry; moneyness (in, at, out of the money, side-aware, ±2%
    band); absolute delta; minimum open interest; minimum trade value; maximum relative spread; minimum level-1 depth
    (both sides); IV range; IV ÷ HV90 range; theoretical-vs-market difference range. A row without the filtered figure
    is excluded.
17. Sort keys and default direction: difference (desc), IV ÷ HV90 (desc), effective leverage (desc), theta ÷ price
    (desc, by absolute value), relative spread (asc), open interest (desc), days to expiry (asc). `direction`
    overrides. Without a sort: open interest, descending (OQ-222). Rows without the sort figure come last in both
    directions; the tie-breaker is the contract symbol.
18. Limit 1–50, default 20. The result carries the total number of matches.
19. Missing figures are null with a reason code, never 0.

### Chat, text and billing

20. Capability `option_screen` on the V2 path, behind `OptionAnalytics:ScreenEnabled` (default off): deterministic
    rules for filter and sort wordings; the model may only propose filters for free text, validated against the filter
    catalogue before anything runs. No figure comes from a model.
21. Invalid or out-of-range filters give a clarifying answer. No matches and no snapshot give their own plain answers.
22. The chat answer asks for up to 50 rows; the card shows 20 and reveals the rest. Telegram and the text fallback
    list the filters, both data times and the first ten rows.
23. 1 credit when rows were returned (OQ-196); otherwise nothing.

## Data / Schema

New table `OptionDailyAnalytics` (`FinancialIngestionDbContext`, additive migration):
`Id`, `TradingInstrumentId`, `UnderlyingInstrumentId`, `TradingDate`, terms as of the date (`Side`, `StrikePrice`,
`ContractSize`, `ExpiryDate`), `UnderlyingPrice`, `PriceBasisKind`, `Price`, `Bid`, `Ask`, `RelativeSpread`,
`BidDepth`, `AskDepth`, `OpenInterest`, `Volume`, `TradeValue`, `ImpliedVolatility`, `ImpliedVolatilityBid`,
`ImpliedVolatilityAsk`, `HistoricalVolatility30/60/90`, `TheoreticalValue`, `Delta`, `Gamma`, `ThetaPerDay`,
`VegaPerPoint`, `RhoPerPoint`, `RiskFreeRate`, `RiskFreeEffectiveFrom`, `Flags`, `ModelVersion`, `Source`,
`ComputedAt`. Unique (`TradingInstrumentId`, `TradingDate`); indexes (`TradingDate`) and
(`UnderlyingInstrumentId`, `TradingDate`). Backfilled open interest is null (no history of it exists). Deploy takes no
database backup; the release notes must say a migration runs.

## API

| Method | Route | Request | Response | Notes |
|---|---|---|---|---|
| GET | `/api/v1/market/options/screener` | filters, `sort`, `direction`, `limit` | versioned result | `MarketSummaryRead`; 422 invalid, 503 switched off |
| GET | `/api/v1/market/options/volatility` | as today | adds IV history | optional members only |
| POST | `/api/v1/admin/options/analytics/snapshot` | `date?` | counts | DataAdmin |
| POST | `/api/v1/admin/options/analytics/backfill` | `from?`, `to?`, `underlying?`, `dryRun` | counts and next cursor | DataAdmin; bounded per call, restartable |

Payload `OptionAnalytics` becomes version 4: optional `Screen` body and optional IV history on `Volatility`. Versions
1–3 still read.

## AI Query Path

V2 only. Screen rules run before the Feature 168 comparison rules and match only wordings that carry a filter or sort
word, so existing option questions keep their routes. Advice wording is excluded.

## UI

Web `/` chat and phone `/m`, Persian, RTL. Requirements: `ux-requirements.md`. Design decisions fixed here:

- **Width.** The card lives in the chat column (about 800px at most, also at 1920px). The table uses two-line cells
  and row expansion; it never scrolls sideways. Below the table breakpoint (container query) each contract is a card.
- **Table columns:** contract (type, underlying, strike), market price (basis), theoretical, difference, IV (IV ÷ HV90
  under it), delta, spread (depth under it), open interest, days to expiry. Everything else is in the expanded row.
- **Phone card:** the nine items of UX section 3 always visible; the rest expandable.
- **Sorting:** column headers (`aria-sort`) on wide cards, a labelled sort control with a direction toggle on narrow
  ones. It reorders only the rows already in the answer, and says so when more contracts matched.
- **Filters:** read-only chips above the results.
- **Difference:** signed, with words (theoretical above or below market), in neutral colour; no gain/loss colouring.
- **Term help:** tap or hover popover (existing Radix popover and tooltip).
- **IV history:** per side, a min–latest–max range bar for rank and a separate percent bar with a plain sentence for
  percentile.
- **Loading and request errors** use the chat's existing progress and error notice: the card renders a stored answer
  and fetches nothing.
- Wording lives in one Persian module; no new dependency.

## Non-Functional Requirements

Screener p95 < 500 ms over about 2,000 contracts on PostgreSQL. Bounded result, bounded history window (240 days),
bounded batches. Correlation id and counts logged for jobs and screens. Admin endpoints are DataAdmin only. No new
outbound call.

## Acceptance Criteria

- [ ] AC-01: The snapshot stores one row per contract per trading date; a rerun with the same inputs changes nothing;
  a failed underlying does not stop the others; retention is bounded.
- [ ] AC-02: The backfill dry run writes nothing and reports coverage per underlying; the real run is restartable,
  marks rows `Backfill`, never replaces `EndOfDay` rows and follows requirements 6–8.
- [ ] AC-03: IV rank and percentile follow requirements 10–13 and appear only with at least 60 values.
- [ ] AC-04: A screen returns at most the limit, filtered and sorted as asked, with liquidity and spread columns and
  the total match count; halted and expired contracts are excluded.
- [ ] AC-05: Each filter, sort key, direction and tie-breaker is deterministic; invalid input gives 422 or a
  clarifying answer.
- [ ] AC-06: Screener p95 < 500 ms over the full market (performance test on PostgreSQL).
- [ ] AC-07: The capability answers the example questions, is hidden while its switch is off, charges one credit only
  when rows were returned, and existing option and non-option routes are unchanged.
- [ ] AC-08: Snapshot data and current book data are labelled with their own times; missing figures show a reason,
  never zero; banned and ranking words are absent.
- [ ] AC-09: No sideways scroll at 320, 375, 390, 414, 430, 768, 1024, 1280, 1440 and 1920px, light and dark, with 50
  rows, long symbols, large numbers and missing figures.
- [ ] AC-10: Text contrast ≥ 4.5:1, touch targets ≥ 44px on phone widths, keyboard operable sorting and expansion,
  and no serious or critical axe-core finding in the new components.
- [ ] AC-11: Every state of UX section 7 has a designed rendering (loading and request errors through the chat's
  existing ones) and a test.
- [ ] AC-12: Screenshots are saved as evidence, reviewed, found issues fixed, and the delivery report of UX section 11
  written.
- [ ] AC-13 (owner, production): after the snapshot switch and backfill, «نوسان اخابر» shows the IV history and a
  screen question returns rows that match the screener API at the same moment.

## Assumptions

- Contracts expired before the first option contract sync have no stored terms, so older days of the history rest only
  on the contracts that survived (OQ-220).
- The option daily history start date is whatever the dry run finds; the repository setting is `20260804`.
- The phone workspace and the web chat share the card; real-device checks are the owner's.
