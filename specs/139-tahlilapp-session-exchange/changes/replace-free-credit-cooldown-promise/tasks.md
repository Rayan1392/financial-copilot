# Tasks: Replace the obsolete Free-credit cooldown promise

Status: Gate B: Approved by the owner on 2026-12-01

## Feature Folder

`139-tahlilapp-session-exchange/changes/replace-free-credit-cooldown-promise`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 139 dependencies are complete; the parent feature declares none.
- [x] Read the approved change proposal and Feature 139's credit rules.
- [x] No open question blocks this presentation-only correction.

## Implementation Tasks

### 1. Replace the stale cooldown copy

- [x] In `src/frontend/src/lib/subscription-cooldown.ts`, replace the cooldown-end date/time and Free-credit promise with fixed Persian purchase guidance and a Markdown link to `https://tahlilapp.com/sapio#pricing`.
- [x] Apply identical purchase guidance when the cooldown timestamp is missing, invalid, or formatting fails; do not show a future Free allowance or date in any branch.
- [x] Preserve the existing subscription-cooldown message prefix and classification behavior used by frontend recovery logic.
- [x] Update existing assertions in `src/frontend/src/lib/__tests__/subscription-cooldown.test.ts` to expect the fixed purchase guidance, including the no-timestamp case.
- [x] Review the final source copy and confirm the Markdown link text and destination match the approved proposal.
- [x] Replace the Markdown link with a real link in `chat-error-notice.tsx` and `chat-error-card.tsx`, with tests (owner, 2026-12-01; see the deviation in `design-proposal.md`).

## Coordination

- [x] Ask the `release-manager` to add the required Persian user-facing line under `## [Unreleased]` in `CHANGELOG.md` when preparing the user-visible change for merge; do not create a release or tag. Added under 1.45.0, as the owner asked on 2026-12-01.

## Definition Of Done

- [x] All acceptance criteria in `design-proposal.md` are met.
- [x] Only the approved frontend copy changes; no API, billing, credit eligibility, or database behavior changes.
- [x] The user-facing change is documented in `CHANGELOG.md` (1.45.0) before merge.
- [x] Verification for the release (2026-12-01): focused Vitest of the formatter, both components and `chat-errors` green; no new type error; eslint clean on the touched files.
