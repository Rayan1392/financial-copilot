# Tasks: Financial statement answers as images in Telegram

Status: Gate B: Approved by Kamran on 2026-12-07

## Feature Folder

`191-telegram-statement-images`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (none).
- [x] Read `user-story.md` and the references it lists.
- [x] No open question in `specs/open-questions.md` blocks this spec.

## Implementation Tasks

### 1. Frontend: one drawing function per picture (no behavior change)

- [x] `quarterly-financial-table-image.ts`: extract `renderQuarterlyFinancialTableCanvas(model, showChart)`; the download
      function calls it, then `downloadCanvasPng`.
- [x] `balance-sheet-report-image.ts`: reuse the existing `renderBalanceSheetCanvas`; make sure the download path only
      adds the file save.
- [x] `cash-flow-report-image.ts`: extract `renderCashFlowReportCanvas(result)` the same way.
- [x] Export `quarterlyFinancialTableModelFromTypedResult` / `isRenderableBalanceSheet` where the entry needs them, so the
      "is this renderable" rule has one owner on the web side.

### 2. Frontend: Telegram image bundle

- [x] `src/frontend/src/telegram-image/entry.ts`: `window.sapioRenderStatementImage({ kind, result, showChart })` waits for
      fonts, calls the matching render function, returns a PNG data URL (or throws a typed error).
- [x] `vite.telegram-image.config.ts` (library mode, IIFE, one file, no external imports) and script
      `npm run build:telegram-image` → `dist-telegram-image/statement-images.js`.
- [x] Vitest: the entry chooses the right function per kind and rejects unknown kinds.

### 3. Backend: shared headless browser runner

- [x] Extract from `MonthlyTrendBrowserText` an internal `HeadlessChromiumRunner` (2 slots, 20 s wait/timeout, kill tree,
      temp folder cleanup, `TELEGRAM_CHART_BROWSER` lookup) with two modes: screenshot (monthly trend, unchanged) and
      dump-DOM (new). Monthly trend tests stay green.

### 4. Backend: statement image renderer

- [x] `ITelegramFinancialStatementImageRenderer` (Application/Telegram) + `TelegramFinancialStatementImageRenderer`
      (Infrastructure): build the page (bundle + Dastkhat fonts as data URLs + JSON result with web casing, CSP
      `default-src 'none'; script-src 'unsafe-inline'; font-src data:; img-src data:`), run dump-DOM with
      `--force-device-scale-factor=2`, read the PNG data URL, validate PNG header/size, return
      `TelegramAssistantMediaAttachment` with `Kind = "photo"` or `"document"` per the AC5 limits, render version
      `statement-image-v1-<kind>`.
- [x] Bundle/font paths from options (`TelegramStatementImages:BundlePath`, default `telegram-images/statement-images.js`
      next to the app); missing file = renderer unavailable (logged once at startup, fallback at runtime).

### 5. Backend: Telegram renderer branch

- [x] In `TelegramAssistantResponseRenderer.RenderCore`, before the generic text path: when
      `FinancialStatementTableResult` holds a renderable typed result (same rules as the web), render the image and send
      one message with caption (title, period, unit) + suggested actions; caption over 1024 → the actions go in a second
      message (as the monthly trend).
- [x] Quarterly `showChart` from `QuarterlyFinancialTable:ShowChart` (one setting for web and Telegram).
- [x] Fallback text: the statement as "label: value" lines per period, no `|`, no `<br>`.

### 6. Gateway and adapter: send as file

- [x] `TelegramGatewayClient` + gateway `send-photo` endpoint: when `Kind == "document"`, the gateway calls
      `sendDocument` (multipart field `document`), with the same validation (PNG, 10 MB… → 50 MB cap for documents,
      SHA-256).

### 7. Build and deploy

- [x] `docker/api.Dockerfile`: Node 22 stage runs `npm ci` + `npm run build:telegram-image`; runtime copies
      `statement-images.js` and the two Dastkhat fonts into `/app/telegram-images/`.
- [x] Note for the release: the gateway image on Linode must be rebuilt for the file path (AC5); then set
      `TelegramStatementImages__DocumentDeliveryEnabled=true` in the API `.env`.

## Tests

- [x] Unit: renderer branch picks the image for each of the three kinds, caption text, actions, fallback with a fake
      image renderer that throws; photo vs document decision at the limits.
- [x] Unit: gateway `sendDocument` multipart for `Kind = "document"`.
- [x] Browser check (opt-in, `TELEGRAM_STATEMENT_IMAGE_BUNDLE` + `TELEGRAM_CHART_BROWSER`): the three C# results, serialized
      as the API serializes them, draw through the real bundle at 2x. Deviation: no byte comparison with the web PNG; both
      paths call the same render function, so the check is that the C# JSON draws (reviewed by eye, 2026-12-07).
- [x] Frontend: existing Vitest + `test:quarterly-png`, `test:balance-sheet-browser`, `test:cash-flow-browser` unchanged.
- [~] Manual: the three questions in the Telegram bot after deploy; screenshots to the owner.

## Definition Of Done

- [x] `dotnet test src/backend/FinancialCopilot.sln --configuration Release` green: no failure outside `specs/test-baseline.md`.
- [x] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build`, `npm run build:telegram-image` green; typecheck adds no new error.
- [~] Acceptance criteria in `user-story.md` all checked (AC1–AC3 and AC5 in production after deploy).
- [x] `specs/README.md` index entry; Telegram doc section updated.
- [x] Persian line under `## [Unreleased]` in `CHANGELOG.md`.
