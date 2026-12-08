# Tasks: The other answer cards as images in Telegram

Status: Gate B: Proposed — not approved

## Feature Folder

`191-telegram-statement-images/changes/answer-card-images`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The gauge change (PR 70) is on develop.
- [ ] Read `user-story.md` and the references it lists.

## Implementation Tasks

### 1. Frontend: one owner of each card's share picture

- [ ] New `src/components/app/answer-card-pictures.tsx`: per card kind, the share content and width for a given screen
      state (`fundPortfolioPicture(card)`, `majorShareholdersCardPicture(card, view, window)`, …). `message-list.tsx`
      and `major-shareholders-pictures.tsx` use them; no visual change on the web.
- [ ] `src/telegram-image/answer-picture.tsx`: request `{ kind, card }` for the seven kinds; the raw API JSON goes
      through the web parser (`parseFundPortfolioCard`, …); the opening state as in the story; `NotRenderable` when
      the parser returns null. Gauges unchanged.
- [ ] Bundle: `answer-pictures.js` carries the seven cards (still one IIFE, no network).

### 2. Backend

- [ ] `ITelegramAnswerPictureRenderer.Render(AnswerPictureCard)` in Application/Telegram, where `AnswerPictureCard` is
      the kind + the typed card; the gauge interface folds into it. Same renderer class, runner, limits and switch.
- [ ] Caption per card in one Telegram text owner (`TelegramAnswerCardCaption`): title + date line; holdings: other
      holders line (`MoreHolders` + extra holders).

### 3. Telegram renderer

- [ ] One branch before the generic text path: when the response carries one of the seven cards (with rows), send
      the photo + caption + usage + suggestions; failure → the current text path, untouched.

## Tests

- [ ] Vitest: each kind parses and picks the opening state; parser rejection → `NotRenderable`; web pictures unchanged
      (existing share-picture tests).
- [ ] Unit: per card, photo + caption; holdings other-holders line; failure → today's text; no card → no picture.
- [ ] Opt-in browser test: each card drawn from a C# test result through the real bundle; PNGs kept for review.

## Definition Of Done

- [ ] Build and tests green: no failure outside `specs/test-baseline.md` / clean develop.
- [ ] Lint (new files), typecheck no new error, `npm run build:telegram-image` green.
- [ ] Acceptance criteria checked (AC1 in production after deploy).
- [ ] `specs/README.md` entry; Persian line under `## [Unreleased]` in `CHANGELOG.md`.
