# Tasks: Financial statement answers as images in Telegram

Status: Gate A: Approved by Kamran on 2026-12-07 — plan proposed, Gate B not approved

## Feature Folder

`191-telegram-statement-images`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [ ] The features in `Depends On` are done (none).
- [ ] Read `user-story.md` and the references it lists.
- [ ] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Frontend: one drawing function per picture (no behavior change)

- [ ] `quarterly-financial-table-image.ts`: extract `renderQuarterlyFinancialTableCanvas(model, showChart)`; the download
      function calls it, then `downloadCanvasPng`.
- [ ] `balance-sheet-report-image.ts`: reuse the existing `renderBalanceSheetCanvas`; make sure the download path only
      adds the file save.
- [ ] `cash-flow-report-image.ts`: extract `renderCashFlowReportCanvas(result)` the same way.
- [ ] Export `quarterlyFinancialTableModelFromTypedResult` / `isRenderableBalanceSheet` where the entry needs them, so the
      "is this renderable" rule has one owner on the web side.

### 2. Frontend: Telegram image bundle

- [ ] `src/frontend/src/telegram-image/entry.ts`: `window.sapioRenderStatementImage({ kind, result, showChart })` waits for
      fonts, calls the matching render function, returns a PNG data URL (or throws a typed error).
- [ ] `vite.telegram-image.config.ts` (library mode, IIFE, one file, no external imports) and script
      `npm run build:telegram-image` → `dist-telegram-image/statement-images.js`.
- [ ] Vitest: the entry chooses the right function per kind and rejects unknown kinds.

### 3. Backend: shared headless browser runner

- [ ] Extract from `MonthlyTrendBrowserText` an internal `HeadlessChromiumRunner` (2 slots, 20 s wait/timeout, kill tree,
      temp folder cleanup, `TELEGRAM_CHART_BROWSER` lookup) with two modes: screenshot (monthly trend, unchanged) and
      dump-DOM (new). Monthly trend tests stay green.

### 4. Backend: statement image renderer

- [ ] `ITelegramFinancialStatementImageRenderer` (Application/Telegram) + `TelegramFinancialStatementImageRenderer`
      (Infrastructure): build the page (bundle + Dastkhat fonts as data URLs + JSON result with web casing, CSP
      `default-src 'none'; script-src 'unsafe-inline'; font-src data:; img-src data:`), run dump-DOM with
      `--force-device-scale-factor=2`, read the PNG data URL, validate PNG header/size, return
      `TelegramAssistantMediaAttachment` with `Kind = "photo"` or `"document"` per the AC5 limits, render version
      `statement-image-v1-<kind>`.
- [ ] Bundle/font paths from options (`TelegramStatementImages:BundlePath`, default `telegram-images/statement-images.js`
      next to the app); missing file = renderer unavailable (logged once at startup, fallback at runtime).

### 5. Backend: Telegram renderer branch

- [ ] In `TelegramAssistantResponseRenderer.RenderCore`, before the generic text path: when
      `FinancialStatementTableResult` holds a renderable typed result (same rules as the web), render the image and send
      one message with caption (title, period, unit) + suggested actions; caption over 1024 → the actions go in a second
      message (as the monthly trend).
- [ ] Quarterly `showChart` from `QuarterlyFinancialTable:ShowChart` (one setting for web and Telegram).
- [ ] Fallback text: the statement as "label: value" lines per period, no `|`, no `<br>`.

### 6. Gateway and adapter: send as file

- [ ] `TelegramGatewayClient` + gateway `send-photo` endpoint: when `Kind == "document"`, the gateway calls
      `sendDocument` (multipart field `document`), with the same validation (PNG, 10 MB… → 50 MB cap for documents,
      SHA-256).

### 7. Build and deploy

- [ ] `docker/api.Dockerfile`: Node 22 stage runs `npm ci` + `npm run build:telegram-image`; runtime copies
      `statement-images.js` and the two Dastkhat fonts into `/app/telegram-images/`.
- [ ] Note for the release: the gateway image on Linode must be rebuilt for the file path (AC5).

## Tests

- [ ] Unit: renderer branch picks the image for each of the three kinds, caption text, actions, fallback with a fake
      image renderer that throws; photo vs document decision at the limits.
- [ ] Unit: gateway `sendDocument` multipart for `Kind = "document"`.
- [ ] Integration (skipped when no Chromium): render the three fixtures from the frontend browser tests through the real
      bundle and compare the PNG to the web download PNG from the same fixture (byte-equal or pixel-diff ≤ 0.1 %).
- [ ] Frontend: existing Vitest + `test:quarterly-png`, `test:balance-sheet-browser`, `test:cash-flow-browser` unchanged.
- [ ] Manual: the three questions in the Telegram bot after deploy; screenshots to the owner.

## Definition Of Done

- [ ] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build`, `npm run build:telegram-image` green; typecheck adds no new error.
- [ ] Acceptance criteria in `user-story.md` all checked.
- [ ] `specs/README.md` index entry; Telegram doc section updated.
- [ ] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
