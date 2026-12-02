# Tasks: Top movers from the latest session only (BUG-082)

Status: Gate B: Approved by Kamran on 2026-12-02 (Gate A and Gate B approved together, parts A and B, OQ-289 = A)

## Feature Folder

`033-frontend-usage-watchlist-market-summary/changes/top-movers-latest-session`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (none).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-289 answered).

## Implementation Tasks

### 1. Mover ranking (part A)

- [x] 1.1 Pure ranking policy in Application (`MarketMoverRanking`): latest session only, first-day listings out,
  gainers/losers ordered and capped.
- [x] 1.2 `MarketSummaryService` loads candidates (with instrument id and trading date), asks
  `DailyInstrumentTrades` which candidates traded before the latest session, and uses the policy.

### 2. Latest-quote projection (part B)

- [x] 2.1 One replacement rule (`LatestMarketQuoteReplacement`) used by `StockMarketDbSyncService` and
  `TsetmcDirectFeedSyncService`.

## Tests

- [x] 3.1 Unit tests for the ranking policy (AC-01, AC-02, AC-03).
- [x] 3.2 `MarketSummaryTopMoversTests` updated with earlier trade history; new cases for an older-session company and
  a first-day listing.
- [x] 3.3 Unit tests for the replacement rule and a sync test where a later daily row replaces an earlier intraday
  row (AC-04, AC-05).
- [x] 3.4 `MarketViewEndpointTests`: its movers were seeded only in `Companies`, so the summary test had failed since
  top movers moved to `NoavaranEligibleCompanies` (e315aeff); the seed now adds them there. No trade history is seeded:
  the ranking then skips the first-trading-day rule (FR-3), which this test also covers.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside
  `specs/test-baseline.md`.
  2026-12-02 on a clean worktree at 3d363327 plus this session's files: unit 5597/5600 (the two baseline Feature 141
  tests and one option-practice worker test that passes alone 3/3 and fails only under full-suite load); architecture
  41/41; the market-view, sync and AI integration classes green.
- [x] Acceptance criteria AC-01 – AC-06 checked; AC-07 is the owner's production check.
- [x] `specs/bugs.md` BUG-082 status updated.
- [x] Persian, user-facing line under `## [Unreleased]` in `CHANGELOG.md`.
