# Design proposal — Illustrated «اتصال تلگرام» steps on /guide

Status: Approved — Gate A and Gate B approved together by the owner on 2026-12-08 (card «تأیید طرح و برنامه (A+B)»)
Feature: 186-sapio-product-guide (change) · Layers: backend, frontend · Area: Telegram, cross-cutting

## Request (owner, 2026-12-08)
Add a step-by-step picture guide for connecting Telegram to the existing «تلگرام» section of https://sapioai.ir/guide
(it has text steps, no images), and make a direct link (#…) land exactly on that section.

## Findings
- The section already has `id="telegram"` (server content `ProductGuideContent`, section `telegram`), and the chips
  at the top use `#telegram`. But the page fetches the guide (`GET /api/ai/v1/guide`) after load, so when a visitor
  opens `/guide#telegram` the element does not exist yet at the moment the browser tries to scroll. The link most
  likely lands at the top of the page. (Prod could not be opened from Claude's environment to confirm.)
- Steps are plain strings owned by the server (also used by the LLM guide answer). The market guide already ships
  pictures from `public/market-guide/`.
- The owner's 5 screenshots show his name, email and credit (menu); the other three are free of personal data.
  They are 1x, light theme only.

## Proposal
1. **Anchor**: after the guide data renders, if `location.hash` names a section, scroll it into view once (and on
   later `hashchange`). Add a small «پیوند این بخش» (copy link) button beside each section title, so any section can
   be shared. Official link: `https://sapioai.ir/guide#telegram`.
2. **Steps text** (server, one owner for web page and LLM answer), section `telegram`:
   1. روی نام خودتان در نوار کناری بزنید تا منوی حساب باز شود (در گوشی: صفحهٔ «حساب»).
   2. «اتصال تلگرام» را انتخاب کنید.
   3. دکمهٔ «اتصال به تلگرام» را بزنید.
   4. «باز کردن ربات تلگرام» را بزنید. این پیوند یک‌بارمصرف است و چند دقیقه اعتبار دارد؛ اگر منقضی شد «ساخت پیوند جدید» را بزنید.
   5. اگر مرورگر اجازهٔ باز کردن تلگرام را خواست «Open» را بزنید، سپس در ربات @financialcopilot_bot دکمهٔ «START» را بزنید.
   6. پس از اتصال، پرسش را مستقیم در ربات بفرستید؛ دستور /help فهرست کوتاه پرسش‌ها را نشان می‌دهد.
3. **Pictures**: an optional `images` list on a guide section: `{ step, src, srcDark?, alt }` (contract field, empty
   for other sections). The page shows each picture under its step, framed, lazy-loaded, with width/height, and the
   dark file in dark theme. Files under `public/guide/telegram/`. A frontend test checks every image path exists.
4. **Picture source (recommended)**: recreate the Sapio screens (menu with «اتصال تلگرام» highlighted, the connect
   card, the one-time link card) as clean HTML using the app's own colors and font, rendered at 2x in light and
   dark with a neutral user («کاربر ساپیو»). No personal data, crisp on phones. Telegram step: the owner's screenshot
   (public bot, no personal data), cropped, one version.
   Alternative: crop/blur the owner's screenshots (faster, light only, 1x).

## Out of scope
Changing the Telegram link flow itself; pictures for other sections.

## Implementation plan (Gate B)
1. Backend: `ProductGuideImage` + `Images` on `ProductGuideSection` (validates step number and `/guide/` path), API
   contract field, new telegram steps + images, bump `ProductGuideContent.Version`; unit tests.
2. Frontend: types, render images under steps (light/dark), hash scroll after load, copy-link button; tests incl.
   image files exist.
3. Pictures: HTML replicas → Playwright 2x PNG → WebP, light + dark; Telegram crop.
4. Build + backend/frontend tests, screenshots (desktop/phone, light/dark) to the owner.
5. CHANGELOG [Unreleased] line, PR → develop, merge, release (MINOR) to prod; owner pushes tag.
