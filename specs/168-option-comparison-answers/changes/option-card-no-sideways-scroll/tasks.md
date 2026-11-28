# Tasks: Option Comparison Card Without Sideways Scroll

Status: Gate B: Approved by the owner on 2026-11-29 (Gate A and Gate B approved together: «گیت A و B تأیید»)

## Feature Folder

`168-option-comparison-answers/changes/option-card-no-sideways-scroll`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done: Feature 168 is implemented and released dark in v1.41.0 (AC-23 open; not needed here).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Frontend

- [x] 1.1 Per-view field lists (columns, main tiles, detail lines) with one owner for labels.
- [x] 1.2 Table without minimum width or inner scroll; stale-book four-column table.
- [x] 1.3 Contract-card list; container-query switch at 40rem; compact density always cards.

### 2. Tests

- [x] 2.1 `option-comparison-card.test.tsx`: query inside each layout; card content per view; stale-book table.
- [x] 2.2 `scripts/option-comparison-card.browser.mjs`: no sideways scroll inside the card, layout per width; refreshed screenshots.

### 3. Docs

- [x] 3.1 `docs/option-comparison-answers.md`, `specs/README.md`.

## Verification Record (2026-11-29)

- Vitest `option-comparison-card.test.tsx`: 17 passed (5 new tests for the contract cards, the phone workspace, the put view and the stale-book table).
- Browser check `npm run test:option-comparison-browser`: 28 cases passed (calls and stale fixtures; dark and light; 1280, 700, 390, 360 and 320px; phone-workspace density at 1280 and 390px). No sideways scroll on the page or inside the card, also with every row open; min text contrast 4.80:1 (dark) and 6.59:1 (light). Screenshots refreshed in `specs/168-option-comparison-answers/evidence/browser/`.
- Vitest over `src/components/app` and `src/lib/chat`: 424 passed, 2 failed in `markdown-message.test.tsx` and `monthly-product-trend-chart.test.tsx`, the same two failures recorded for change `option-starter-card-switch`; neither touches this code. `account-menu.test.tsx` failed once under load and passed when rerun alone.
- ESLint (with `endOfLine: auto`) clean and no type error in the touched files.
- Not done: a check on a real phone.

## Definition Of Done

- [x] Vitest for the card green; browser check green; lint clean on touched files; no new type error.
- [x] Acceptance criteria in `user-story.md` checked.
- [x] Reference docs updated.
- [x] No `CHANGELOG.md` line: option answers are not announced to users yet (flag off on production).
