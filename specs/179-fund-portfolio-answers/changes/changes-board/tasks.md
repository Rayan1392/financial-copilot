# Tasks: Changes Board On The Fund Portfolio Card

Status: Gate A and Gate B: Approved by Kamran on 2026-12-02 (mockup https://claude.ai/artifact/ACZAmtSdZXzNg1WNxrz3Sj)

## Feature Folder

`179-fund-portfolio-answers/changes/changes-board`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (Feature 179 released in v1.48.0).
- [x] Read `user-story.md`, the card and its tests.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

- [x] 1. Counters with colour and icon (requirement 1).
- [x] 2. Entries and exits board with the six-symbol limit and empty columns (requirement 2).
- [x] 3. Purchases and sales rows on one scale (requirement 3).
- [x] 4. Filtered view with the same buttons (requirement 4).
- [x] 5. Details panel: open, close, Esc, one at a time, closed by a filter or month change (requirement 5).
- [x] 6. Answer picture without buttons, panel or limit (requirement 6).
- [x] 7. `specs/179-fund-portfolio-answers/user-story.md` UI item 4 points to this change; `CHANGELOG.md` line under `[Unreleased]` → `### Changed`.

## Tests

- [x] Card tests: board and counts (AC-01), shared scale (AC-02), details open and close (AC-03), six-symbol limit (AC-04), picture (AC-05), 360 px rules (AC-06); existing card tests updated.

## Definition Of Done

- [x] `npx vitest run` for the card green; type check and lint clean for the touched files.
- [x] Acceptance criteria AC-01 – AC-06 checked; AC-07 by the owner (open).
- [x] `CHANGELOG.md` line under `[Unreleased]`.
