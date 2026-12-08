# Tasks: Valuation gauge answers as images in Telegram

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`191-telegram-statement-images/changes/valuation-gauge-images`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] Feature 191 is done (released in v1.72.0).
- [ ] Read `user-story.md` and the references it lists.

## Implementation Tasks

### 1. Frontend: one owner of the gauge picture

- [ ] Export `gaugePictureWidth(data)` (800 for several cards, 480 for one) and use it in `message-list.tsx`.
- [ ] `src/telegram-image/answer-picture.tsx`: `renderAnswerPicture({ kind: "valuationGauges", data })` mounts
      `AnswerSharePicture` + `ValuationGaugeCards` with React into the page (light theme class on `<html>`), waits for fonts
      and two frames, captures with `renderNodeToPngBlob`, returns a PNG data URL; typed errors for unknown kind / no
      displayable card.
- [ ] Entry `answer-picture-entry.tsx` (same `#result` protocol as the statement entry).
- [ ] Build: `npm run build:telegram-image` also emits `answer-pictures.js` + `answer-pictures.css` (app `styles.css` via
      the Tailwind plugin), still no network imports; `modern-screenshot` bundled, not loaded on demand.

### 2. Backend: web picture renderer

- [ ] Generalise `TelegramFinancialStatementImageRenderer` into one web-picture renderer with a second page kind (React
      bundle + CSS + fonts inline); kinds `Quarterly`, `BalanceSheet`, `CashFlow`, `ValuationGauges`. Same runner, limits,
      photo/file decision and switch. Keep the statement path unchanged.
- [ ] `ITelegramWebPictureRenderer` (or extended interface) in Application/Telegram; DI unchanged otherwise.

### 3. Telegram renderer

- [ ] Gauge branch: when `ValuationGaugeCards.HasDisplayableData()`, render the picture; caption = title + data date
      (+ usage, suggestions); failure → current `ValuationGaugeTextComposer` text.

### 4. Build and deploy

- [ ] `api.Dockerfile` already copies `dist-telegram-image/`; check the new files land in `/app/telegram-images/`.

## Tests

- [ ] Vitest: answer-picture entry picks the gauge card, width rule, rejects unknown kind / empty data.
- [ ] Unit: gauge branch photo + caption, text fallback on failure, selection only with displayable data.
- [ ] Opt-in browser test (`TELEGRAM_STATEMENT_IMAGE_BUNDLE`): a C# gauge result draws through the real bundle; PNG kept
      for review.
- [ ] Existing gauge, answer-image and F191 tests unchanged.

## Definition Of Done

- [ ] Build and tests green: no failure outside `specs/test-baseline.md` / clean develop.
- [ ] Frontend lint (no new errors in touched lines), typecheck no new error, `npm run build:telegram-image` green.
- [ ] Acceptance criteria checked (AC1–AC2 in production after deploy).
- [ ] `specs/README.md` entry updated; Persian line under `## [Unreleased]` in `CHANGELOG.md`.
