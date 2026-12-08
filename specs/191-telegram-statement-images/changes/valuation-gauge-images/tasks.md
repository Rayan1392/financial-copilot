# Tasks: Valuation gauge answers as images in Telegram

Status: Gate B: Approved by Kamran on 2026-12-08

## Feature Folder

`191-telegram-statement-images/changes/valuation-gauge-images`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] Feature 191 is done (released in v1.72.0).
- [x] Read `user-story.md` and the references it lists.

## Implementation Tasks

### 1. Frontend: one owner of the gauge picture

- [x] Export `gaugePictureWidth(data)` (800 for several cards, 480 for one) and use it in `message-list.tsx`.
- [x] `src/telegram-image/answer-picture.tsx`: `renderAnswerPicture({ kind: "valuationGauges", data })` mounts
      `AnswerSharePicture` + `ValuationGaugeCards` with React into the page (light theme class on `<html>`), waits for fonts
      and two frames, captures with `renderNodeToPngBlob`, returns a PNG data URL; typed errors for unknown kind / no
      displayable card.
- [x] Entry `answer-picture-entry.tsx` (same `#result` protocol as the statement entry).
- [x] Build: `npm run build:telegram-image` also emits `answer-pictures.js` + `answer-pictures.css` (app `styles.css` via
      the Tailwind plugin), still no network imports; `modern-screenshot` bundled, not loaded on demand.

### 2. Backend: web picture renderer

- [x] Generalise `TelegramFinancialStatementImageRenderer` into one web-picture renderer with a second page kind (React
      bundle + CSS + fonts inline); kinds `Quarterly`, `BalanceSheet`, `CashFlow`, `ValuationGauges`. Same runner, limits,
      photo/file decision and switch. Keep the statement path unchanged.
- [x] `ITelegramWebPictureRenderer` (or extended interface) in Application/Telegram; DI unchanged otherwise.

### 3. Telegram renderer

- [x] Gauge branch: when `ValuationGaugeCards.HasDisplayableData()`, render the picture; caption = title + data date
      (+ usage, suggestions); failure → current `ValuationGaugeTextComposer` text.

### 4. Build and deploy

- [x] `api.Dockerfile` already copies `dist-telegram-image/`; check the new files land in `/app/telegram-images/`.

## Tests

- [x] Vitest: answer-picture entry picks the gauge card, width rule, rejects unknown kind / empty data.
- [x] Unit: gauge branch photo + caption, text fallback on failure, selection only with displayable data.
- [x] Opt-in browser test (`TELEGRAM_STATEMENT_IMAGE_BUNDLE`): a C# gauge result draws through the real bundle; PNG kept
      for review.
- [x] Existing gauge, answer-image and F191 tests unchanged.

## Definition Of Done

- [x] Build and tests green: no failure outside `specs/test-baseline.md` / clean develop.
- [x] Frontend lint (no new errors in touched lines), typecheck no new error, `npm run build:telegram-image` green.
- [~] Acceptance criteria checked (AC3–AC7 by tests and the real-bundle run; AC1–AC2 in production after deploy).
- [x] `specs/README.md` entry updated; Persian line under `## [Unreleased]` in `CHANGELOG.md`.

## Notes

- Headless Chromium under `--virtual-time-budget` draws no frames, so `requestAnimationFrame` never fires there; the
  page waits with timers instead (found while testing; the first run ended with an empty result).
- The page allows `connect-src data: blob:` because the capture library reads the inline fonts through fetch.
- Evidence: `gauges-all.png` and `gauges-pe.png` from the opt-in browser test (copies in the project files).
