# Tasks: Feature 199 Phase 0 — Technical Analysis Data Foundation

Status: Gate B: Approved by Kamran on 2026-12-11

## Feature Folder

`199-technical-analysis/phase-0-data`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner (see `specs/FEATURE_DEVELOPMENT_WORKFLOW.md`, "Recording Approval").
- [ ] The features in `Depends On` are done (169, 177).
- [ ] Read `user-story.md`, design §3, §4, §13, §13.1, and the F169 adjustment design §5.6.
- [x] OQ-485 (EOD book capture) answered — approving this plan at Gate B answers it "yes, in phase 0".

## Implementation Order and Checkpoints

The work runs in three steps with an owner checkpoint between them. Nothing after step A writes historical data until
the owner approves the depth.

### A. Probe (read-only)

- [x] A1. `TechnicalHistoryProbe` (was `TechnicalDataProbe`) use case + admin endpoint: sample dates per quarter back to the earliest date that returns rows; flows 0–7 via `GetDailyTradesAsync`; `GetDailyIndicesAsync`; per year/flow rows, instruments, O/H/L completeness, errors; bounded calls, paced.
- [x] A2. Inspect the raw `Instrument` / `InstrumentsState` responses for a base-volume column; record the result in the report. (Column listing of `Instrument` flows 1–2, `InstrumentsState`, `StaticThresholds`; volume-named columns highlighted.)
- [x] A3. Run the probe on production (via the owner, admin endpoint) and send the report. **Checkpoint 1:** owner fixes the backfill start date (OQ-476). Done 2026-12-11: probe ran on prod (393 calls); owner chose 1395 (2016-03-20); flows 1,2,3,4,6,7 only.

### B. Storage, backfill and adjusted bars

- [~] B1. Migration in `FinancialIngestionDbContext`: `AdjustedDailyBars`, `DailyBarRevisions`, `EndOfDayBestLimits`, `InstrumentIdentityLinks`, `TechnicalUniverseMemberships`, `HistoricalBackfillRuns` (+ `InstrumentBaseVolumes` only if A2 found a source). EF configurations and indexes per user story.
  - [x] B1a (2026-12-11, migration `Feature199TechnicalBackfill`): `HistoricalBackfillRuns`, `HistoricalBackfillDiscrepancies`, `HistoricalOrphanDailyBars`, `MarketCalendarDays`. The other tables come with B3–B11.
- [x] B2. `HistoricalDailyBackfill` job: cursor per kind, dry-run, pacing, max calls per run, yields to the live feed, no overwrite, discrepancy log, holiday detection; admin start/status endpoints; one run at a time.
  Done 2026-12-11: `TsetmcHistoricalBackfillService` + Worker `HistoricalBackfillWorker`, admin `POST/GET/DELETE api/v1/admin/technical-data/backfill[/{id}]`. Deviations, see user story Assumptions: unknown InsCodes go to `HistoricalOrphanDailyBars` instead of catalog stubs; flows from config (default 1,2,3,4,6,7 per the probe); a date is all-or-nothing and is retried, then listed as failed.
  2026-12-12: `fillMissingOhlc` request switch completes empty open/high/low on stored direct-feed rows (prod rows 2026-06-01..2026-11-23 have close only); stored values never change. Run view shows retry state (`currentDateAttempts`, `retryAfter`).
- [x] B3. Domain: `OhlcvBar` value object (raw + adjusted fields, validation), `BarFactFlags` / `BarDefectFlags`, flag rules (§4.2–§4.5) as pure functions; band-in-force config type.
- [x] B4. Domain: extend `BackwardAdjustment` to adjust open/high/low/close/last with the same factor; volume rule by `TotalShares` change; `volume-unadjusted` window.
  Done 2026-12-13 (`Domain/Financial/MarketPrices/Technical`): `RawDailyBar` (0 = missing, never clamped), `BarFactFlags` / `BarDefectFlags`, `BarFlagRules`, `PriceBandPeriod` / `BandOnDay` (stored band first, configured percent second, else `limit-unknown`), `TechnicalBarBuilder` (uses `BackwardAdjustment.Adjust` itself, so adjusted close is identical to F169 by construction; O/H/L/Last get the same factor). Clarifications: `limit-close` is judged on the last trade (the weighted closing price can sit below the ceiling on a limit day), the close when no last exists; `volume-unadjusted` covers the 20 bars from the ex-date of an event without a share-count change (and of a provisional factor); `post-halt` = ≥ 5 missed market trading days (config hypothesis); `below-base-volume` stays unset until a base-volume source exists (OQ-486); `queue-evidence` stays unset (B8 deferred).
- [x] B5. `AdjustedDailyBarBuilder` (application) + store: build per instrument, `DataVersion` hash, generations, rebuild on new/changed `PriceAdjustmentEvents` or bar revision; bar revisions recorded instead of overwrites.
  Done 2026-12-13 (migration `Feature199AdjustedBars`): `AdjustedBarRefresher` (application) over ports `IAdjustedBarInputs` / `IAdjustedBarStore`; tables `AdjustedBarGenerations` (one current per instrument, filtered unique index) and `AdjustedDailyBars` (raw + adjusted + flags per generation, never edited). Same adjustment and unchanged stored days → new days are appended to the current generation; a new/changed event, provisional factor, changed or back-filled raw bar, or `force` → a new generation, the old one marked superseded and kept. Worker `AdjustedBarRefreshWorker` nightly at `TechnicalBars:RunAtTehran` (21:30) when `TechnicalBars__Enabled=true` (default off); admin `GET adjusted-bars`, `GET adjusted-bars/{insCode}`, `POST adjusted-bars/{insCode}/rebuild[?force=true]`.
  Deviations: keyed by instrument code (`InsCode`, provider-agnostic like F169), not `TradingInstrumentId`; a day stored by several sources takes close and base price by the F169 rule (higher value) and open/high/low/last/volume from the direct TSETMC row first. No `DailyBarRevisions` table: a changed raw bar starts a new generation, so the superseded generation is the revision record (old raw values kept). No share-count history exists (F177 stores only the current `TotalShares`), so no event adjusts volume yet; volume is flagged `volume-unadjusted` for 20 bars from each ex-date, as design §4.5 expects for older data. Band periods for `limit-close` before stored bands come from `TechnicalBars:BandPeriods` (empty → `limit-unknown`).
- [~] B6. `IAdjustedPriceService`: raise `MaxTradingDays` to the approved depth; read from the store when present; contract unchanged.
  2026-12-13: `MaxTradingDays` 750 → 3000 (1395 to date is about 2,450 trading days). Reading from the store is not wired: the store is built with the same `BackwardAdjustment` as the service (a test enforces equal closes), so it would only save computation; it also could not serve an as-of date earlier than the store's build without recomputing. Left for when a consumer needs the speed.
- [x] B7. `IndicatorDataRequirements` matrix (domain) with per-consumer tolerances from config.
  Done 2026-12-13: six families (close-based, high/low/close, volume, money flow, structure, last-price confirmation) with their invalidating defects per design §4.3; `Evaluate` → ok / degraded / unreliable with reasons; a provisional factor counts only when it splits the window. Tolerances from `TechnicalBars:Tolerances:<Family>` (default ok 0, degraded ≤ 1 bar or 2% of the window). Not used by any answer yet.
- [x] B8a. Read-only probe of the public CDN's per-day order book (`BestLimits/{ins}/{yyyyMMdd}`) and price limits (`MarketData/GetStaticThreshold/{ins}/{yyyyMMdd}`) before deciding B8 (owner's card, 2026-12-11: probe first). Admin `POST/GET/DELETE api/v1/admin/technical-data/book-probe`; samples ages 0–3650 days for فولاد/فملی/شستا, rebuilds the book at 12:30 and flags buy/sell queues against that day's limits; nothing stored. Report → owner decides B8 scope (historical «صف» evidence, limits for limit-unknown days).
  Result (2026-12-13, prod): book and limits served back to 2016-12-14; 0.5–4.5 MB per symbol-day, 50–350 ms per call; 13 queues found in 36 samples, all with the best order exactly on the limit and the book at 12:29:56–12:30.
- [ ] B8. **Deferred by the owner 2026-12-13 (OQ-485 changed: queues are not a priority); not part of phase 0.** EOD best-limits capture: Worker step after the session using `GetBestLimitsAsync` per flow for shares/ETFs; `queue-evidence` rule.
- [x] B9. Base-volume store. **Owner 2026-12-14 (OQ-486): no history; the latest value is the yardstick.**
  Done 2026-12-14: the Instrument sync reads `BaseVol` into `TradingInstruments.BaseVolume` (+ `BaseVolumeObservedAt`, set when the value changes; a missing value keeps the stored one). The bar builder sets the fact flag `below-base-volume` when a trading day's volume, in today's share terms, is below that value; zero-trade days are not flagged. The base volume is part of `DataVersion`, so a new value rebuilds the flags as a new generation. Older days are judged against today's base volume by the owner's choice (known approximation).
- [x] B10. InsCode continuity check + admin confirm/reject (audited).
  Done 2026-12-14: rule in `Domain/.../Technical/InsCodeContinuity.cs`: same normalized symbol (Arabic ي/ك, ZWNJ), disjoint date ranges, gap ≤ `TechnicalInsCodeLinks:MaxGapCalendarDays` (180), and either the new code's first base price within `BaseTolerancePercent` (0.5%) of the old last close or its first close within `MaxPriceJumpPercent` (10%). Only neighbouring spans of a symbol are compared (A → B → C gives two links). Spans come from catalogue trades and backfill orphans. Tables `InsCodeLinks` + append-only `InsCodeLinkDecisions` (migration `Feature199InsCodeLinksBaseVolume`). Admin `POST inscode-links/scan`, `GET inscode-links[?status=]`, `GET inscode-links/{id}`, `POST inscode-links/{id}/confirm|reject {note}`; a code may continue into one code and receive one predecessor (409 otherwise); a scan never changes a decision. Not done yet: using confirmed links to join histories (the adjusted-bar inputs read one code); planned with phase 1. Symbols renamed together with the code are not found by this rule.
- [x] B11. Universe classification + eligibility policy (config thresholds), daily evaluation; unknown kinds listed.
  2026-12-14 change (owner, option A): one halt (≥ `HaltMarketDays` 5 untraded market days) is left out of the traded-day count; the minimum scales to the remaining days, not below `MinimumTradedDaysAfterHalt` 20; eligible instruments carry the halt length as a warning («توقف N روزه»).
  Done 2026-12-14 from the production census and the owner's answers (OQ-477): domain `TechnicalUniverseRules` (normal board `NO` only; IRO1/IRO3/IRO7 shares; IRT1/IRT3/IRTK/IRTE funds by Feature 187 category → equity/leveraged, gold/silver/other commodity, unclassified listed not analysed, the rest out; market code `ID`/kind `I` → index) and `TechnicalEligibilityRules` (window of the newest 60 market days = days with ≥ 50 instruments trading; ≥ 45 traded days; a trade in the last 5; median daily value with untraded days as 0 ≥ floor, floor 0 = off). Config section `TechnicalUniverse`. Application `TechnicalUniverseService` (evaluated on request, nothing stored; the phase-1 snapshot job stores it per day); admin `GET technical-data/universe[?asOf&includeInstruments]` with per-class counts, ineligibility reasons, median value percentiles and exclusion reasons; admin sub-tab «دامنهٔ نمادها». The coverage report now carries the class and eligibility per instrument and skips excluded instruments (`analysedOnly`, default true).
  - 2026-12-13 groundwork (no rule decided yet): read-only census `GET api/v1/admin/technical-data/instrument-kinds?minimumBars=200&examples=5&recentDays=30` groups the stored catalogue by raw TSETMC market code (YMarNSC), instrument kind (CGdSVal) and ISIN prefix (4 chars), with active / with bars / ≥ minimumBars / traded recently counts and the largest examples. The classification table (share, fund, index, right, bond, option, unknown) is written from its production output, then shown to the owner before eligibility thresholds are fixed. CGrValCot (group code) is not stored on the catalogue row; added only if the census cannot separate kinds without it.
- [x] B13. Historical price bands from TSETMC `MarketData/GetStaticThreshold/{insCode}/{deven}`.
  Done 2026-12-14. Reading every analysed symbol every day would be about 2.2 million calls, so the owner chose sampling per market on a card (2026-12-14 13:00 UTC). For each market (ISIN prefix IRO1, IRO3, IRO7, IRT1, IRT3, IRTK, IRTE, normal board), `BandSampler` samples the two reference instruments with the most stored days every 20 market days; the second one confirms the first on coarse samples. It then finds each change day by bisection. `BandPercentRules` turns a sample into a nominal percent: 0.5 steps, symmetric, within 0.3 of the observed value (tick rounding only narrows the band). Event days with irregular bands have no percent. The last period stays open.
  Admin endpoints: `POST/GET/DELETE technical-data/band-sampling` (in memory, API background, call-limited and paced) and `GET technical-data/band-periods`. `POST technical-data/band-periods/apply` stores the periods of the latest finished report in the new table `TechnicalBandPeriods` (migration `Feature199TechnicalBandPeriods`); old rows are superseded, never deleted.
  The adjusted-bar build reads the periods of the instrument's market (falling back to `TechnicalBars:BandPeriods`). The periods are part of the data version, so the nightly build re-evaluates `limit-close` once after an apply. Sub-tab «دامنهٔ نوسان».
- [ ] B12. Dry-run backfill on production → owner reviews counts → real run (owner starts it from the admin tab).

### C. Coverage report

- [x] C1. Coverage query + admin endpoint (requirement 12), including the 26-vote computability count per timeframe.
  Done 2026-12-14: `POST api/v1/admin/technical-data/coverage` builds the report in the API background (batches of 200 instruments, current generations only), `GET …/coverage[?includeInstruments=true]` reads it (in memory, summary logged). Per raw code group (market code, kind, ISIN prefix; replaced by the B11 universe class once decided): instruments, active, ≥ 1/2/4/5 years, bars, O/H/L completeness, every defect and fact flag as % of bars, instruments with all 26 votes and with the gauge rule (≥ 80% of each vote group, OQ-487 hypothesis) daily and weekly, median votes. Also per vote: instruments having it daily/weekly; adjustment events by status (verification rate); market calendar (weekdays read, trading days, holidays); InsCode links by status; last 5 backfill runs. Vote minimum bars (`TechnicalRatingVotes`) are warm-up estimates per design §4.4, checked against golden references in phase 1. Weekly = Saturday–Friday weeks, O/H/L only when every day of the week has them. Indices are not in the adjusted-bar store, so they are not in this report yet.
- [x] C2. Admin tab «پوشش داده تکنیکال» with sub-tabs «پوشش», «اجرای بک‌فیل», «پیوند نمادها»; filters; export.
  Done 2026-12-14: `/admin/data/technical` (menu «منابع داده»). «پوشش»: build button + progress, summary tiles, inner tabs «گروه‌ها» (years, O/H/L, flag badges, gauge rule daily/weekly), «رأی‌ها» (26 votes), «نمادها» (search, "only without daily gauge rule", first 300 rows), JSON export. «اجرای بک‌فیل»: run list (starting a run stays on the API). «پیوند نمادها»: status filter, rescan, confirm/reject with a note. Vitest `technical-data-page.test.tsx`.
- [ ] C3. Produce the coverage report after the real backfill. **Checkpoint 2:** owner fixes phase-1 scope (OQ-493).
  Prepared 2026-12-14: the report's calendar lists long closures (≥ 5 Saturday–Wednesday holidays in a row, e.g. the war closure) and weekdays without a calendar row; `coverage-summary.py` (this folder) turns the JSON into the per-class tables for the checkpoint.

## Tests

- [ ] Unit: flag rules (limit-close vs queue-evidence, limit-unknown, missing-ohlc, close-outside-range), OHLC backward adjustment, volume rule, `DataVersion` hashing, requirement matrix, eligibility, classification, InsCode continuity heuristics.
- [ ] Unit: adjusted close from the store equals `AdjustedPriceService` for fixtures with capital increase, cash dividend, provisional event.
- [ ] Integration (PostgreSQL): backfill resume after cancellation, no-overwrite + discrepancy, generation on new event with the old generation intact, EOD book capture with a fake client.
- [ ] Architecture tests: domain types have no infrastructure dependencies.
- [ ] Existing option analytics tests unchanged and green.
- [ ] Frontend (Vitest): coverage tab renders report fields, filters, sub-tabs.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond `specs/test-baseline.md`.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/README.md` index entry for Feature 199; `docs/` note on adjusted bars, flags and versioning; `docs/handoff.md` §4 updated.
- [ ] No CHANGELOG line (admin/data only, no user-visible change) unless the owner asks for one.
- [ ] New questions → `specs/open-questions.md`; deferred work → `specs/backlog.md`.
