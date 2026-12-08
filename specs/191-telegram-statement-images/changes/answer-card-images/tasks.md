# Tasks: The other answer cards as images in Telegram

Status: Gate B: Approved by Kamran on 2026-12-08

## Feature Folder

`191-telegram-statement-images/changes/answer-card-images`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The gauge change (PR 70) is on develop.
- [x] Read `user-story.md` and the references it lists.

## Implementation Tasks

### 1. Frontend: one owner of each card's share picture

- [x] New `src/components/app/answer-card-pictures.tsx`: per card kind, the share content and width for a given screen
      state (`fundPortfolioPicture(card)`, `majorShareholdersCardPicture(card, view, window)`, …). `message-list.tsx`
      uses them (major shareholders keeps `major-shareholders-pictures.tsx` as its owner; the new function picks from
      it, to avoid an import cycle); no visual change on the web.
- [x] `src/telegram-image/answer-picture.tsx`: request `{ kind, card }` for the seven kinds; the raw API JSON goes
      through the web parser (`parseFundPortfolioCard`, …); the opening state as in the story; `NotRenderable` when
      the parser returns null. Gauges unchanged.
- [x] Bundle: `answer-pictures.js` carries the seven cards (still one IIFE, no network).

### 2. Backend

- [x] `ITelegramAnswerPictureRenderer.Render(AnswerPictureCard)` in Application/Telegram, where `AnswerPictureCard` is
      the kind + the typed card; the gauge interface folds into it. Same renderer class, runner, limits and switch.
- [x] Caption per card in one Telegram text owner (`TelegramAnswerCardCaption`): title + date line; holdings: other
      holders line (`MoreHolders` + extra holders).

### 3. Telegram renderer

- [x] One branch before the generic text path: when the response carries one of the seven cards (with rows), send
      the photo + caption + usage + suggestions; failure → the current text path, untouched.

## Tests

- [x] Vitest: each kind parses and picks the opening state; parser rejection → `NotRenderable`; web pictures unchanged
      (existing share-picture tests).
- [x] Unit: per card, photo + caption; holdings other-holders line; failure → today's text; no card → no picture.
- [x] Opt-in browser test: each card drawn from a C# test result through the real bundle; PNGs kept for review.

## Definition Of Done

- [x] Build and tests green: no failure outside `specs/test-baseline.md` / clean develop.
- [x] Lint (new files), typecheck no new error, `npm run build:telegram-image` green.
- [~] Acceptance criteria checked (AC2–AC7 by tests and the real-bundle run; AC1 in production after deploy).
- [x] `specs/README.md` entry; Persian line under `## [Unreleased]` in `CHANGELOG.md`.

## Notes (implementation)

- Reliability fix found while testing (also covers the gauges from PR 70): under `--virtual-time-budget` the dump could
  come before the asynchronous capture ended (gauges 7/8, fund portfolio 1/6 in a loop here). Answer pictures now run in
  real time: `HeadlessChromiumRunner.Evaluate` opens DevTools on a local port (`--remote-debugging-port=0`) and awaits
  `window.sapioAnswerPictureDone` (same slot, 20 s limit, process-tree kill). Three full real-bundle runs passed.
- No `--force-device-scale-factor` for answer pictures: it made the capture clone wrap text (fund category list
  change percent under the row line); the capture draws at 2x itself.
- Statement pictures (canvas) keep the `--dump-dom` path.
- Evidence PNGs: `/mnt/project-files/statement-images/answer-card-images/card-*.png`. The fund portfolio picture of a
  large fund is tall (1120×5698 for the 104-share sample): within the photo limits, but Telegram shows it scaled down.
