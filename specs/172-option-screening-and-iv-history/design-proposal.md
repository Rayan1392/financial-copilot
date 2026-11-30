# Design Proposal: Option Screening and IV History (Feature 172, options analytics P3)

Status: Gate A: Approved by the owner on 2026-11-29 («Gate A فیچر ۱۷۲ تأیید، با پیشنهادهای OQها موافقم»; OQ-211, OQ-212: agent's proposals), with the frontend requirements in `ux-requirements.md`

## Feature Folder   `172-option-screening-and-iv-history`
## Layers / Area    database, backend, frontend, telegram-gateway (text only) · FinancialData, AI, Scanner
## Priority         P2
## Complexity       L
## Depends On       169-options-analytics (kernel, adjusted prices, rate history, trading states), 170-option-contract-analytics (price basis, contract calculator, `OptionAnalytics` payload)
## References       `specs/169-options-analytics/design-proposal.md` (sections 2 G11, 5.9, 6, 7, 8, 9, 10, 11, 12 — approved at Gate A on 2026-11-29), `specs/170-option-contract-analytics/design-proposal.md`, `docs/tsetmc-webservice-datasource.md`, `docs/domain-glossary.md`

## Request

Owner, 2026-11-29: «کارهای بخش 4 را انجام بده». Phase P3 of the umbrella design: screen and rank contracts across
underlyings on value, volatility, Greeks and liquidity, and keep a daily history so today's IV can be compared with
its own past (IV rank, percentile) — «اختیار خریدهای اخابر با اسپرد کمتر از ۵٪ و دلتای بالای ۰٫۵». Screening stays
neutral (OQ-193): filters and sorting, no signals.

## 1. Why it depends on 170

Every screen row is a per-contract analytics result. The calculator built in 170 is the single owner of those
figures; the snapshot job calls it for each contract instead of repeating the formulas. P3 stays independent of P2
(171).

## 2. Scope

1. **Daily snapshot table** `OptionDailyAnalytics` (169 §6, additive migration): per contract and trading date —
   S, price basis and value, bid/ask, relative spread, level-1 depth, OI, volume, trade value, IV (bid/mid/ask),
   HV 30/60/90, theoretical, Δ Γ Θ ν ρ, r and its date, flags, `ModelVersion`, `Source` (`EndOfDay` or `Backfill`).
   Unique (TradingInstrumentId, TradingDate). Retention 3 years with a cleanup job (bounded growth: about 2,000
   contracts × 240 days ≈ 0.5 million rows a year).
2. **Snapshot job** (`OptionDailyAnalyticsSnapshotJob`, Worker): after the end-of-day sync and on demand by DataAdmin
   (`POST /api/v1/admin/options/analytics/snapshot?date=`); one underlying per batch; idempotent per (contract, date);
   restartable; switch `TsetmcPolling:OptionAnalyticsSnapshotEnabled` (default off); metrics: contracts, IV
   failures, duration.
3. **IV history per underlying**: ATM IV per expiry bucket from the snapshots; **IV rank** = (IV − min) ÷ (max − min)
   and **IV percentile** over the last 240 trading days, shown only with at least 60 snapshot days (OQ-212). The
   volatility answer of 170 gains these two figures when available.
4. **Screener** (`OptionScreenerUseCase`; `GET /api/v1/market/options/screener?…&sort=&limit=`):
   - Universe (OQ-202, answered): all underlyings with listed options; not expired, not halted, with a current book or
     a trade today; optional single underlying.
   - Filters (all optional, bounded): side, days to expiry, moneyness, delta, minimum OI, minimum trade value today,
     maximum relative spread, minimum level-1 depth, IV range, IV ÷ HV90 range, theoretical-vs-market difference.
   - Sort keys: difference %, IV ÷ HV90, effective leverage, theta ÷ price, relative spread, OI, days to expiry;
     tie-breaker symbol; limit ≤ 50 (default 20).
   - Data: the latest snapshot plus the current book under the 168 freshness rule (intraday screen), never IV solving
     for the whole market per request; p95 < 500 ms.
   - Liquidity shown as separate columns (OI, trade value, spread, depth); no composite score in v1.
5. **Chat**: capability `option_screen` behind `OptionAnalytics:ScreenEnabled` (default off); intent rules for
   filters and sort words; the LLM may propose filters for free text, validated against the filter catalogue before
   running.
6. **Card**: table at ≥ 40rem, one card per contract below; sort tabs; top 20 with "show more"; the filters used are
   listed above the table.
7. **Text** (Telegram and fallback): the filters and the first ten rows.
8. **Billing**: 1 credit per screen that returned rows (OQ-196).

## 3. Backfill of the history (OQ-211)

The stored data allows a first history without waiting 60 sessions: daily option closes (flow 3) and underlying
adjusted closes exist since 2026-06-01 (about 118 trading days). A backfill can compute close-basis snapshots for
those days: IV at the option's closing price, HV as of each date, Greeks. What it cannot recover: the order book of
past days (no spread or mid), and a rate for days before the first `RiskFreeRates` row (2026-11-28). Proposal: backfill
with the first rate applied to earlier dates, `Source = Backfill`, flagged in the answer ("history before ‹date›
computed from closing prices"). Without a backfill, IV rank appears about three months after release.

## 4. Not in scope

Full order-book history (OQ-197: not needed; spread kept in the snapshot), IV surface interpolation, IV alerts and
saved screens (backlog), screening inside the company scanner (`ScannerCondition` stays company-metric based),
answer image share.

## 5. Acceptance criteria (draft; finalised after Gate A)

- AC-01: The snapshot job stores one row per contract per trading date; rerunning a date changes nothing; a failed
  underlying does not stop the others.
- AC-02: A screen returns at most the limit, filtered and sorted as asked, with liquidity and spread columns; halted
  and expired contracts are excluded (umbrella AC-08).
- AC-03: Each filter, sort key and tie-breaker is deterministic; invalid filters give 422 (API) or a clarifying
  answer (chat).
- AC-04: IV rank and percentile appear only with at least 60 snapshot days and state the window used.
- AC-05: Backfilled rows are marked and the answer says from which date the history is computed from closing prices.
- AC-06: Screener p95 < 500 ms over the full market from snapshots (performance test on PostgreSQL).
- AC-07: The capability answers the example questions, is hidden while its switch is off, and charges one credit only
  when rows were returned.
- AC-08: No sideways scroll at 320 px; contrast ≥ 4.5:1; banned words absent; no wording that ranks a contract as
  better.

## 6. Risks

- **Screening read as signals**: neutral wording, no "top picks", the disclaimer, and tests on the wording module.
- **Snapshot load**: about 2,000 IV solves after the close; bounded batches per underlying and a duration metric.
- **Backfill quality**: close-basis IV of a rarely traded contract may reflect a stale trade; the flag says so, and
  rows whose last trade is not on that date are skipped.
- **Storage growth**: bounded by the 3-year retention job.

## 7. Questions for the owner

| ID | Question | Agent's proposal |
|---|---|---|
| OQ-211 | Backfill the IV history from stored daily closes since 2026-06-01? | Yes, as described in section 3, with the first rate applied to earlier dates and the rows marked `Backfill` |
| OQ-212 | Minimum history before IV rank and percentile are shown, and their window | At least 60 snapshot days; window = the last 240 trading days or all available if fewer |

## 8. Delivery (after Gate A, detailed in `tasks.md` for Gate B)

1. Snapshot table and migration (disclosed at release: deploy takes no database backup), job, admin endpoint,
   retention cleanup, integration tests (idempotent, restartable).
2. Backfill command (if OQ-211 is yes), run once by DataAdmin.
3. IV rank and percentile in the volatility answer of 170.
4. Screener use case, API, performance test.
5. Chat capability, payload kind `Screen`, text composer, billing, E2E tests.
6. Card (Vitest, browser check), docs, README index; CHANGELOG line when the switch is turned on.

## 9. Found while planning (2026-11-29, after Gate A)

- **Backfill coverage is narrower than section 3 assumed.** `Option()` returns no expired contract (Feature 167 live
  check, 2026-11-28), so contracts that expired before the first contract sync have no stored strike or expiry and
  cannot be backfilled. Stored strikes are also the current ones: after a corporate action of the underlying, earlier
  days cannot be computed from them. The option daily history start is also unverified (the repository setting is
  `20260804`, not 2026-06-01). Handling: OQ-220.
- **Details section 2 left open:** the daily value behind IV rank (OQ-221), default sort and direction (OQ-222).
- The plan for these and the other fixed details is in `user-story.md` and `tasks.md`, for Gate B.
