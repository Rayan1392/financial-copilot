# Design proposal: valuation gauge answers as images in Telegram

Status: Gate A: Approved by Kamran on 2026-12-08
Change folder (after Gate A): `specs/191-telegram-statement-images/changes/valuation-gauge-images`
Layers / Area: backend, frontend (build only) · Telegram

## Problem

«گیج‌های ارزش‌گذاری X» (P/E, P/S, equilibrium price band) reaches Telegram as long text from
`ValuationGaugeTextComposer` (owner screenshot 2026-12-08). On the web the same answer is a set of gauge cards, and the
answer's share button makes a picture of them.

## How the web picture is made (different from F191)

The statement pictures of F191 are drawn on a canvas by hand-written code. The gauge picture is not: the web mounts
`<AnswerSharePicture width={800 or 480}><ValuationGaugeCards data={…} /></AnswerSharePicture>` off-screen and captures
that DOM with `modern-screenshot` (`lib/chat/answer-image.ts`, `renderNodeToPngBlob`, 2x). It needs React, the app's
Tailwind CSS and the theme class (`light`/`dark`) on `<html>`.

## Proposed design (recommended): a second entry in the F191 Telegram bundle

1. **Frontend:** a new entry `src/telegram-image/answer-picture-entry.tsx` renders
   `<AnswerSharePicture>` + `<ValuationGaugeCards>` (the same components and width rule as `message-list.tsx`) into the
   page and captures it with the same `renderNodeToPngBlob`, so the picture is the web share picture. The width rule
   moves into one exported helper used by both. The build (`npm run build:telegram-image`) emits a second script
   `answer-pictures.js` and its CSS (the app's `styles.css` through the Tailwind plugin).
2. **Backend:** `TelegramFinancialStatementImageRenderer` is generalised to a "web picture" renderer: same Chromium
   runner, same page shape (inline script, CSS and fonts, CSP without network, `--dump-dom`), same photo/file limits and
   switch. A new kind `ValuationGauges` takes `response.ValuationGaugeCards`.
3. **Telegram:** the gauge branch in `TelegramAssistantResponseRenderer` sends one photo with the caption
   «📊 گیج‌های ارزش‌گذاری {نماد}» + the data date line, then usage and suggestions. On any failure the current text is
   sent unchanged.
4. **Theme:** the picture is drawn in one fixed theme (question 1).

Why: the same reasons as F191 — one owner for the picture (the web card), no second drawing in C#. The mechanism is
generic, so the other cards that already have a web share picture can follow with one small change each.

## Alternative

Draw the three gauges again in C# SkiaSharp + browser text (as the monthly trend). Rejected: duplicates the gauge
geometry (`ps-gauge-geometry.ts`) and drifts from the web.

## Risks

- Bundle grows (React + CSS, about 300–400 KB) — read once and kept in memory; still one local page, no network.
- `modern-screenshot` inside headless Chromium: proven by the web; the F191 page shape already reads the result from
  the DOM. Fonts are inlined so the capture does not fall back.
- Container queries in the cards settle after layout: the entry waits two frames, as `useAnswerImage` does.

## Owner's decisions (2026-12-08)

1. The Telegram picture is drawn in the light theme.
2. Only the valuation gauges in this change; the other share-picture cards follow in a later change.
