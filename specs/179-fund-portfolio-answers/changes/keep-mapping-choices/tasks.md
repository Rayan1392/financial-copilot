# Tasks: Keep The Admin's Mapping Choices (BUG-093)

Status: Gate A and Gate B: Approved by Kamran on 2026-12-02

## Feature Folder

`179-fund-portfolio-answers/changes/keep-mapping-choices`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (Feature 179 released in v1.48.0).
- [x] Read `user-story.md`, the admin page and the confirm refusals.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

### 1. Choices

- [x] 1.1 `import-choices.ts`: `buildMappings` (moved out of the page), `restoreChoices` (carry saved choices onto a new unresolved list).
- [x] 1.2 `choice-draft.ts`: save, load (shape and age checked) and clear the draft of a file in `localStorage`.

### 2. Page

- [x] 2.1 A new preview restores the draft of its file and says how many choices were restored.
- [x] 2.2 Every line choice change saves the draft; a successful confirm clears it.
- [x] 2.3 Confirm refused with `PREVIEW_EXPIRED` or `PREVIEW_NOT_FOUND`: preview the same file again, carry the choices, confirm once more.

### 3. Records

- [x] 3.1 BUG-093 in `specs/bugs.md`; `CHANGELOG.md` line under `[Unreleased]` → `### Fixed`.

## Tests

- [x] Page: expired preview → re-upload, new preview id, earlier choice sent (AC-01).
- [x] Page: same file again → choices restored and counted (AC-02); successful confirm clears the draft (AC-03).
- [x] Draft: broken and old drafts ignored (AC-04).

## Definition Of Done

- [x] `npx vitest run` for the fund portfolio page and lib green; type check and lint clean for the touched files.
- [x] Acceptance criteria AC-01 – AC-04 checked; AC-05 by the owner after release.
- [x] `CHANGELOG.md` line under `[Unreleased]`.
