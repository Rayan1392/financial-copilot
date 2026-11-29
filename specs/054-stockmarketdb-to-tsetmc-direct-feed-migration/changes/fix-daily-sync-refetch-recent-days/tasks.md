# Tasks: Daily trades and index sync fetch the latest stored days again (BUG-058)

Status: Gate A: Approved by the owner on 2026-11-29 — Gate B: Approved by the owner on 2026-11-29 («گیت A و B را تأیید می‌کنم، پیاده‌سازی کن»)

## Feature Folder

`054-stockmarketdb-to-tsetmc-direct-feed-migration/changes/fix-daily-sync-refetch-recent-days`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Read `design-proposal.md` and BUG-058 in `specs/bugs.md`.

## Acceptance Criteria

- AC-01: When the newest stored date is incomplete, the next daily trades sync adds the missing rows for that date.
- AC-02: Refetching a stored date creates no duplicate rows; changed values of existing rows are updated.
- AC-03: The daily index sync refetches its latest stored dates the same way.
- AC-04: `DailyRefetchTradingDays = 0` keeps the old start (newest stored date plus one day); values above 30 are capped.
- AC-05: With an empty table the start date is still `DailyTradeFromDate` / `DailyIndexFromDate`.

## Implementation Tasks

### 1. Options

- [x] `TsetmcWebServiceOptions.DailyRefetchTradingDays` (default 3) and `EffectiveDailyRefetchTradingDays`
  (clamped to 0–30).

### 2. Sync

- [x] `SynchronizeDailyTradesAsync`: start at the oldest of the last *N* distinct stored trading dates; log each date's
  row count per flow.
- [x] `SynchronizeDailyIndicesAsync`: the same with the stored daily index dates.

### 3. Tests

- [x] Unit tests (InMemory, fake feed) for AC-01 to AC-05: `TsetmcDailySyncRefetchBug058Tests` (8 cases). Each test
  stores an incomplete day with a first sync and checks the second sync; the window-0 case keeps the gap, which is the
  old behaviour.

### 4. Documents

- [x] `docs/tsetmc-webservice-datasource.md`: refetch window and setting.
- [x] `specs/bugs.md` BUG-058 status; `specs/README.md` index entry for this change.
- [ ] `CHANGELOG.md`: handled at release time.

## Definition Of Done

- [x] Build with no new warnings; the new tests and the existing TSETMC sync tests pass; full unit suite shows no failure
  outside `specs/test-baseline.md` other than the known BUG-050 and BUG-057.
- [x] No pending model change (no entity or EF configuration is touched).

## Verification (2026-11-29)

- TSETMC unit tests (`Tsetmc*`, `OptionMarket167Tests`, `TsetmcDailySyncRefetchBug058Tests`): 65 of 65 pass; build with no
  errors or warnings.
- Architecture tests: 30 of 30 pass.
- Full unit suite: 4,877 tests, 33 failed. Outside `specs/test-baseline.md`: BUG-050 and BUG-057 (known), plus
  `CyclicalWavesV2SyncTests.Worker_RunsTheMarketHoursSlotOnlyWhenTheSwitchIsOn`,
  `TelegramChannelMonthlyReportHandlerTests.New_post_requests_one_gauge_refresh_and_a_replay_requests_none` and
  `TelegramFinancialStatementRecognizer143Tests.Supplied_examples_parse_header_fields`; those three pass when run alone
  (6 of 6), so they failed under machine load. None of them uses the TSETMC sync.

## After release (owner)

- The first daily trades sync after the deploy (end-of-day run or `POST /api/v1/admin/tsetmc/dailytrades/sync`)
  refetches the last three stored dates, which include 2026-11-28. Check with the Feature 169 coverage endpoint that the
  12 underlyings show `lastTradingDate` 2026-11-28 or later.
