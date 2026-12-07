# Design proposal: financial statement answers as images in Telegram

Status: Gate A: Approved by Kamran on 2026-12-07
Feature folder (after Gate A): `specs/191-telegram-statement-images`
Layers / Area: backend, frontend (build only), ops · Telegram

## Problem

In Telegram the three «صورت‌های مالی» answers (عملکرد مالی فصلی، صورت وضعیت مالی، جریان وجه نقد) fall through to the
generic text path in `TelegramAssistantResponseRenderer`: the markdown table text (`TextAnswer`) is sent as is. Telegram
has no tables, so the user sees `|` pipes and raw `<br>` tags split over several messages.

The web already shows these answers as typed cards and has a «دانلود تصویر» button that draws a branded PNG on a canvas:

| Answer | Typed result in `FinancialStatementTableResult` | Web image code |
|---|---|---|
| Quarterly income statement (incl. banks) | `QuarterlyResult` | `quarterly-financial-table-image.ts` (329 lines) |
| Balance sheet | `BalanceSheetReport` | `balance-sheet-report/balance-sheet-report-image.ts` (598 lines) |
| Cash flow | `CashFlowReport` | `cash-flow-report/cash-flow-report-image.ts` (567 lines) |

## How the monthly sales trend does it today

`TelegramMonthlyTrendChartRenderer` (C#, SkiaSharp) redraws the chart on the server to match the web export, then
`MonthlyTrendBrowserText` runs the API container's `chromium-headless-shell` on a generated local HTML page (CSP, no
network, 2 parallel slots, 20 s timeout, PNG checks) to draw the Persian text, because Skia cannot shape mixed RTL text.
The PNG goes out as a Telegram photo with a short caption (`TelegramAssistantRenderedMessage.Media`).

## Proposed design (recommended): run the web's own image code in the server's headless Chromium

1. **Frontend: split "draw" from "download".** Each of the three `*-image.ts` modules gets a pure
   `renderXCanvas(result, options) → HTMLCanvasElement`; the existing `downloadX…Image` calls it and then
   `downloadCanvasPng`. The web button behaves exactly as today (tests unchanged).
2. **Frontend: a small browser bundle.** A new entry `src/telegram-image/entry.ts` exposes
   `window.sapioRenderStatementImage(kind, result, options)` → PNG data URL, built with Vite library mode into one
   self-contained `statement-images.js` (no React, no network). Fonts (Dastkhat) are embedded as data URLs.
3. **API image build.** `docker/api.Dockerfile` gets a Node build stage that builds the bundle; the runtime copies it
   next to the API (`/app/telegram-images/`). Chromium is already installed there.
4. **Backend: one renderer for the three statements.** `TelegramFinancialStatementImageRenderer` (Infrastructure)
   serializes the typed result with the same JSON contract the web receives, writes a local HTML page (bundle + fonts +
   data inline, strict CSP), and runs Chromium with `--dump-dom`; the page writes the PNG data URL into the DOM. The
   shared browser runner (slots, timeout, kill, PNG validation, 5 MB / Telegram 10000 px sum limit) is extracted from
   `MonthlyTrendBrowserText` so both use one owner.
5. **Telegram renderer.** `RenderCore` gets a branch for `FinancialStatementTableResult` with a renderable typed result
   (same rules the web uses: quarterly General/Banking with periods; balance sheet renderable; cash flow present). It
   sends one photo with a short caption: title, symbol, period, unit, then the suggested actions, like the monthly trend.
   The quarterly chart follows the same `QuarterlyFinancialTable:ShowChart` setting the web uses (banks always show it).
   The balance sheet image is the default (no comparison column), as the web's first view.
6. **Failure path.** If the bundle is missing, Chromium is busy/times out, or the PNG is invalid, log a warning with the
   statement kind and fall back to a clean text answer (the current text with `<br>` replaced by spaces and the markdown
   table turned into "label: value" lines) instead of the broken table.

Why this one: the picture is the web picture, pixel for pixel, and there is one owner of each layout. A future change to
the web image appears in Telegram with no C# change (Pragmatic Programmer: one representation of each fact).

## Alternative: port the three images to C# SkiaSharp (as the monthly trend did)

About 1,500 lines of TypeScript layout rewritten in C#, plus browser text for Persian shaping. Every later web change has
to be made twice, and the two pictures drift. Not recommended.

## Risks and how they are handled

- Chromium is ~0.5–1.5 s per image: same budget as the monthly trend; 2 shared slots, finite wait, text fallback.
- Bundle and API version must match: both built from the same commit in the same Docker build.
- Very tall balance sheets: the canvas height is checked against Telegram photo limits; above them the image is sent as
  a document (file) instead of a photo. (Question 2 below.)
- Worker container has no Chromium: the Telegram reply is rendered in the API (as the monthly trend is today); verified
  during the plan.

## Out of scope

Other text-table answers (financial ratios, value search, statement comparison between companies) and the web UI.

## Owner's decisions (2026-12-07)

1. Caption under the image: title + period + unit only, with the suggested buttons (as the monthly trend).
2. An image too large for a Telegram photo is sent as a file (document).
