# Tasks: Name the change period on the major shareholders card (BUG-103)

Status: Gate B: Approved by Kamran on 2026-12-04 (Gate A and Gate B together, «تأیید هر دو گیت A و B»)

## Feature Folder

`182-major-shareholders-answers/changes/card-period-label`

## Acceptance Criteria

- AC-01: In the «همهٔ سهامداران» view, on screen and in the «کل کارت» picture, a line above the tiles names the period
  and the base list of the changes shown («تغییرها در ۳۰ روز اخیر · نسبت به فهرست …»), including a partial period, the
  latest set of version 1 and 2, and an unchanged latest session.
- AC-02: The «تغییرها» view and its picture are unchanged (no second period line); a card without a change set shows no
  line.
- AC-03: The browser check draws the owner's case («اخابر», 30 days) through the real renderer with the line above the
  tiles, and the BUG-098 one-line step stays green.
- AC-04: The owner sees the period on a copied «کل کارت» picture after release.

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 182 is done and released (v1.51.0); BUG-102 released in v1.53.1.
- [x] Read `design-proposal.md` of this change.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

- [x] 1. `lib/chat/major-shareholders.ts`: `periodLine(card, set)`, with unit tests.
- [x] 2. `components/app/major-shareholders-card.tsx`: the line above the tiles in the list view
  (`data-testid="major-shareholders-period"`), with card tests (AC-01, AC-02).
- [x] 3. `scripts/major-shareholders.browser.mjs`: BUG-103 step for «akhaber» (d30, latest, changes picture); PNG saved
  as evidence (AC-03).
- [x] 4. Records: BUG-103 row in `specs/bugs.md`, `CHANGELOG.md` `[Unreleased]` Fixed line.

## Tests

- [x] Major shareholders Vitest files green (48 tests); full Vitest run: 3 failures, all also failing on unmodified
  `develop` `cd2dd05` (fa-terminology, markdown-message quarterly table, monthly-product-trend; quarterly PNG scripts are
  BUG-027).
- [x] Full browser check green, including the BUG-098 one-line step and the new BUG-103 step.
- [x] ESLint on touched files clean; `tsc` errors only outside the touched files (`specs/test-baseline.md`); `vite build`
  green.
- [~] Backend `dotnet test -c Release`: not run, the .NET SDK is not available in this environment (its download host is
  blocked). The change touches no backend code.

## Definition Of Done

- [x] AC-01 – AC-03 checked; AC-04 by the owner after release (open).
- [x] Records updated (task 4).

## Deviations From The Plan

- None.
