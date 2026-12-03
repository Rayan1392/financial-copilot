# Tasks: Fund Card Picture Shows The Top Part And The Change Boxes

Status: Gate A: Approved by Kamran on 2026-12-03. Gate B: Approved by Kamran on 2026-12-03

## Feature Folder

`179-fund-portfolio-answers/changes/picture-top-part`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (changes board released in v1.49.0).
- [x] Read `user-story.md` and the two card components.

## Implementation Tasks

- [x] 1. `fund-portfolio-changes.tsx`: in the picture, draw the counters, then one `FilteredColumn` per kind with symbols (requirement 2); no board, no flow.
- [x] 2. `fund-portfolio-card.tsx`: in the picture, leave out the holdings section (requirement 3).
- [x] 3. Update the component comments that describe the picture.
- [x] 4. `CHANGELOG.md` line under `[Unreleased]` → `### Changed`.

## Tests

- [x] Vitest: picture with four kinds (AC-01), with an empty kind (AC-02), without buttons; the existing card and changes-board tests pass (AC-03).

## Definition Of Done

- [x] In `src/frontend`: touched files lint and type-check clean; card tests pass; `npm run build` green.
- [x] AC-01 – AC-03 checked; AC-04 by the owner after release.
- [x] `CHANGELOG.md` updated.
