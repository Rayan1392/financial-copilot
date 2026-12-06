# Tasks: Buyers Of All-Green Shares

Status: Gate A: Approved by Kamran on 2026-12-05. Gate B: Approved by Kamran on 2026-12-05 (decision card «تأیید برنامه»)

## Feature Folder

`184-green-valuation-buyers`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done.
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Shared: rule and screen (slice 1 PR)

- [x] Domain `ValuationVerdict` + `GaugeVerdict` enum; `ValuationGaugeProjector.PositionFor` and the verdict share one
      status mapping.
- [x] (Deviation, see user-story Implementation Notes) Extract the vendor ticker ↔ company rule from `ValuationGaugeTickerMatcher` into one function usable for one
      company and in bulk.
- [x] Application port `IGreenValuationScreen` + result records; Infrastructure `EfCoreGreenValuationScreen` (one query
      over gauge details, availability, equilibrium ranges, tickers, companies; bulk price read with
      `ValuationGaugeQuoteSelection`); 10-minute memory cache; log line.

### 2. Slice 1: funds (PR 1)

- [x] Application port `IGreenValueFundBuyersQuery` (latest month, filers, per fund × green company net buy, month-end
      weight, unresolved count); Infrastructure `EfCoreGreenValueFundBuyersQuery` reusing Feature 180's company →
      instruments and governed-mapping rules (extract shared parts, no copy).
- [x] `GreenValueBuyersCardBuilder` (both views, ordering, limits, tiles, coverage) and `GreenValueBuyersTextComposer`.
- [x] Capability `green_value_fund_buyers`: registry entry, aliases/examples, `GreenValueBuyersIntentRules` fallback,
      executor, availability switch `GreenValueBuyers:FundsEnabled` (default false), billing (1 credit / free),
      completion status, askable-question catalog example.
- [x] Wire card through V2 workflow messages, persistence, API contracts/mapper, admin chat history, Telegram renderer.
- [x] Frontend: `lib/chat/green-value-buyers.ts` mapper and `components/app/green-value-buyers-card.tsx` (tiles, two
      tabs, expandable rows, coverage and no-advice lines), message-list hookup.

### 3. Slice 2: major shareholders (PR 2, after PR 1 merges)

- [ ] Application port `IGreenValueMajorHolderBuyersQuery` (window base and newest list per green main-board instrument,
      `ShareholdingComparison`, `capitalChanged` rule, price value) over `EfCoreMajorShareholdersReader` data, bounded reads.
- [ ] Card builder and text composer for `buyerKind = MajorHolders` (same card, holder grouping by folded key).
- [ ] Capability `green_value_major_holder_buyers`: registry, window words, fallback rules, executor, switch
      `GreenValueBuyers:MajorHoldersEnabled` (default false), billing, catalog example.
- [ ] Frontend: holder labels and window line on the same card.

## Tests

- [x] Unit (slice 1): AC-01, AC-02, AC-05, AC-07, AC-08, AC-10. Slice 2: AC-06 (domain part), AC-07 holders.
- [x] Integration (PostgreSQL, slice 1): AC-03, AC-04. Slice 2: AC-06 (reader part).
- [x] Architecture tests unchanged and green (Domain has no outward reference).
- [x] Frontend (Vitest): AC-09.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md` (unit: the 4 baseline/env failures; integration: the same 44 env failures as a clean worktree of 4607ee85).
- [x] No migration expected; if an index is added (user-story Assumptions), `dotnet ef migrations has-pending-model-changes` clean.
- [~] In `src/frontend`: `npm run build` green; `npm run typecheck` adds no error (37 = baseline); the touched files are lint-clean; `npm run lint` (1 118 problems) and `npm run test` (3 tests + 3 browser scripts) fail the same on develop.
- [ ] Acceptance criteria in `user-story.md` checked (AC-11 by the owner on production, switch then turned on).
- [x] `specs/README.md` index entry; `docs/` capability list updated.
- [~] (slice 1 done) Persian user-facing line under `## [Unreleased]` in `CHANGELOG.md` per slice.
- [x] OQ-377 and «green at month end» rows in `specs/backlog.md`.
