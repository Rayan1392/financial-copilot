# Tasks: One-line labels in the major shareholders pictures (BUG-098)

Status: Gate B: Approved by Kamran on 2026-12-04 (Gate A and Gate B together: «با گیت A و B پیشنهادات موافقم»)

## Feature Folder

`182-major-shareholders-answers/changes/picture-one-line-labels`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 182 is done and released (v1.51.0).
- [x] Read `design-proposal.md` and `user-story.md` of this change.
- [x] No open question in `specs/open-questions.md` blocks this change.

## Implementation Tasks

- [x] 1. `major-shareholders-card.tsx`: `whitespace-nowrap` on the labels listed in AC-01.
- [x] 2. `major-shareholders-poster.tsx`: `whitespace-nowrap` on the tile label, the row figure and the row meta line.
- [x] 3. Vitest guard for AC-01 in `major-shareholders-card.test.tsx`.
- [x] 4. Browser check (`scripts/major-shareholders.browser.mjs`, fixture `data=khazamia`): draw the whole-card picture
  through `renderNodeToPngBlob` with a wider text layout in the clone and assert AC-02; save the PNG as evidence.
- [x] 5. Records: BUG-098 row in `specs/bugs.md` (status), backlog row for a renderer-wide fix, `CHANGELOG.md` Fixed line.

## Tests

- [x] Card and poster Vitest files green; the full browser check green (AC-02, AC-03).
- [x] Frontend lint (touched files), `tsc` adds no error beyond `specs/test-baseline.md`, `vite build` green.

## Definition Of Done

- [x] AC-01 – AC-03 checked; AC-04 by the owner after release (open).
- [x] Records updated (task 5).

## Deviations From The Plan

- The poster also keeps its date, its two total labels and figures and its source line on one line, not only the tile
  label, row figure and meta line: the wider-layout check found the date «۱۱ آذر ۱۴۰۵» and the source line wrapping too.
- AC-02 measures the library's clone in the page instead of the PNG pixels (lines cannot be counted in a PNG); the
  wording of AC-02 in `user-story.md` was corrected to say so. The PNG of the Khazamia case is drawn through
  `renderNodeToPngBlob` and kept as evidence (`evidence/browser/bug-098-*.png`).

## Verification Notes (2026-12-04)

- Reproduced first: with the old card and poster, the clone laid out 2 px wider wrapped «۳ سهامدار بالای ۱٪ · ۴۹٪»,
  «۸٫۷ میلیارد سهم» and the other share counts, «ورود به فهرست», the change row's second line and the poster's date —
  the owner's two cases among them; with no extra spacing nothing wrapped, as in desktop Chrome.
- After the fix: `npm run test:major-shareholders-browser` 40/40 (the 24 earlier checks unchanged, AC-03; 16 new: four
  pictures × four fixtures at 0, 2 and 4 px). Against the old code the new step fails («picture-card khazamia word
  spacing 2px: labels on two lines»).
- Vitest: `major-shareholders-card.test.tsx` and `lib/chat/__tests__/major-shareholders.test.ts` 31/31; the three
  BUG-098 tests fail on the old code.
- ESLint (`endOfLine: auto`) clean on the five touched files.
- `tsc --noEmit`: 37 errors, the list in `specs/test-baseline.md`; `vite build` green.
- Whole Vitest run under load (another session was running tests): 28 failures in 27 files, none in a major
  shareholders file; rerun alone, 12 remain. `markdown-message`, `monthly-product-trend-chart`, `fa-terminology` and the
  quarterly browser scripts fail the same way on `develop`; `user-analytics-panel`, `account-menu`,
  `option-answer-refresh-analytics` and `mobile-answers` pass 38/38 in a smaller run both with and without this fix;
  `option-practice-panel` and `install-card` passed alone on 2026-12-03.
- Not checked: the device and browser that drew the owner's picture (unknown, AC-04).

