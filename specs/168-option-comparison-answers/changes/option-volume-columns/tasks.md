# Tasks: Order volume and traded volume in the option comparison

Status: Gate A: Approved by the owner on 2026-12-01 («Gate A تأیید»). Gate B: Approved by the owner on 2026-12-01 (chose «ستون‌های حجم» when asked which plans to approve)

## Feature Folder

`168-option-comparison-answers/changes/option-volume-columns`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] No open question blocks this spec (there is none).
- [x] Other sessions' files are in the tree: stage own hunks only, build and test in a clean worktree.

## Implementation Tasks

- [x] 1. Failing tests first: AC-01 to AC-04 in the policy, text and card tests.
- [x] 2. `OptionMarketContract.TradedVolume`, `OptionFill.TopVolume`, row members, version 2, policy.
- [x] 3. Snapshot reader: daily row of the session and newest intraday row per contract.
- [x] 4. Text composer, wording, alert note and evidence.
- [x] 5. Card: columns, version 1 labels, note, measured table threshold; browser fixture.
- [~] 6. AC-09: compare with the source. Production rows are read by the owner with a read-only query prepared here; without the
  result AC-09 stays open and is said so.
- [x] 7. 168 `user-story.md` (pointer), `docs/domain-glossary.md` (two terms), `specs/README.md`, BUG-078, `CHANGELOG.md` under
  `## [Unreleased]`: `Fixed`.

## Tests

- [x] Unit: policy, text, alert, version 1 deserialization.
- [x] PostgreSQL: reader (daily wins, falling total, other session, no row, two contracts), query count and time.
- [x] Vitest: the card in both versions, all three views, phone density, wording list.
- [x] Browser: AC-07.
- [x] No live model call; the source is read only for AC-09.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release`: no failure outside `specs/test-baseline.md`; PostgreSQL tests with Docker on.
- [x] `dotnet ef migrations has-pending-model-changes --context FinancialIngestionDbContext` reports none.
- [x] In `src/frontend`: lint, test and build green; typecheck adds nothing beyond the baseline.
- [~] Acceptance criteria checked; AC-09 and AC-10 wait for the owner.
- [x] Docs and CHANGELOG updated; questions, deferred work and defects recorded.

## Expected Files

Backend: the five named in the story. Frontend: card, `lib/chat/option-comparison.ts`, fixture. Tests and docs. No new file except tests.

## Risks

- **Width.** If the threshold must rise above the card's usual desktop width, the plan stops and the owner is asked.
- **Rollback.** The previous image ignores the two members; saved version 2 answers open with the old header.

## Rollout (owner)

With the next version after the owner's word. No `.env` change, no migration.

## Result (2026-12-01)

- **Deviation from task 2:** the top volume is `OptionComparisonPolicy.TopVolume`, not a member of `OptionFill`, so the released tests of
  the fill stay unchanged.
- **Width:** the table starts at 46rem (736px) and its cells have 4px side padding instead of 6px. Twelve columns then fit with
  seven-digit strikes and six-digit premiums in the 746px the desktop chat gives the card; with 6px they needed up to 783px. Cards from
  640 to 736px of width, such as the one of a small tablet, show contract cards instead of the table. `test:option-comparison-browser`:
  76 cases pass.
- **Cost:** 1.9 ms on the server for 200 contracts among 1,000 instruments and 400,000 intraday rows. The first form (`SelectMany`
  with `Take(1)`) became `ROW_NUMBER` over every instrument's session; the PostgreSQL test now checks the plan.
- **AC-09:** `docs/sql-queries/option-traded-volume-check.sql`, run by the owner. It returned the reader's values on a migrated test database.
- **Tests:** architecture 41/41. Unit 5,434 of 5,465 and integration 1,040 of 1,450 (159 skipped) pass; against the run before this change four tests differ (`OptionPractice174WorkerTests`
  ×2, `RequirementsExtraction_EnforcesTypedPerCallTimeoutWhenProviderIgnoresCancellation`, `RollbackMode_KeepsTodaysTextAndStatus_AndCoverageReaderIsNeverCalled`); all four pass
  when run alone. Frontend: 1,022 of 1,025 pass; the three failures and the three browser suites without tests are the known ones. Type errors 37,
  as in the baseline. The changed files are lint clean; `eslint .` still reports errors in other files.
- **Found:** BUG-080 (figure tiles on the narrowest phones, older than this change).
