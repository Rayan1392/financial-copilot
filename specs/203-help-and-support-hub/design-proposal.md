# Design Proposal — Feature 203: «راهنما و پشتیبانی» hub in the account menu

Status: Gate A: Approved by Kamran on 2026-12-11 (recommended options: practice inside the hub, title «نمونه پرسش‌ها و پاسخ‌ها», hint lines; BUG-146 folded in)
**Layers / Area:** frontend (+ two label strings in backend) · cross-cutting (Navigation, ProductGuide, Support)
**Depends On:** None · touches F166 (market guide), F186 (product guide), F192 (support), F174 (option practice), F194 (help assistant)

## Problem

The phone account page (`routes/m.account.index.tsx`) lists eight flat rows. Three of them are help destinations
side by side («راهنمای ساپیو»، «پشتیبانی و ارتباط با ما»، «راهنمای تحلیل و رصد بازار») and one is a learning tool
(«تمرین اختیار معامله»). The options guide (`/options-guide`), the hedge guide (`/hedge-guide`) and the funds guide
(`/funds-guide`) are not linked from the menu at all. «راهنمای تحلیل و رصد بازار» does not say what the page is: it is a
gallery of example questions with their answers (`/market-guide`, hero text «نمونهٔ پاسخ‌های ساپیو را ببینید…»).
The desktop account menu (`components/app/account-menu.tsx`) has the same flat guide/support/practice rows.

## Proposal

1. **Phone account page:** the three help rows and the practice row become one row «راهنما و پشتیبانی» (Lifebuoy icon,
   one-line hint «آموزش‌ها، نمونه پرسش‌ها و تماس با ما»). The list is split into three short cards: account (profile,
   messages, alerts, messenger row), help (one row), app (dark mode, install, desktop, admin). Sign-out stays separate.
2. **New phone page `/m/account/help` «راهنما و پشتیبانی»** (same `MobileScreen` shell as messages/alerts):
   - Top card «از دستیار راهنما بپرسید» opening the F194 help assistant; shown only when the assistant is enabled.
   - «شروع کار»: راهنمای کار با ساپیو (`/guide`), نمونه پرسش‌ها و پاسخ‌ها (`/market-guide`).
   - «آموزش بازار»: راهنمای اختیار معامله (`/options-guide`, new link), راهنمای پوشش ریسک (`/hedge-guide`, new link),
     راهنمای انواع صندوق‌ها (`/funds-guide`, new link), تمرین اختیار معامله (`/m/option-practice`, only when enabled).
   - «پشتیبانی»: پشتیبانی و ارتباط با ما (`/support`).
   Each row: icon tile, title, one-line hint, chevron. Existing `source=mobile` search params are kept.
3. **Desktop account menu:** the guide/support/practice rows become one Radix sub-menu «راهنما و پشتیبانی» with the same
   groups and items (`DropdownMenuSub`, already exported by `components/ui/dropdown-menu.tsx`). The header icons
   (market guide, product guide) stay; only their hint text follows the new title.
4. **Rename** «راهنمای تحلیل و رصد بازار» → **«نمونه پرسش‌ها و پاسخ‌ها»** (`MARKET_GUIDE_TITLE`; page h1, SEO title, header
   hint) and the backend guide place label in `ProductGuideContent.cs` + help-assistant corpus label. The URL stays.
5. **One owner for the list:** `lib/help-hub/entries.ts` holds groups, titles, hints, paths and visibility flags; the phone
   page and the desktop sub-menu both render from it, so a new guide is added in one place.

Mockups: `help-menu-light.png`, `help-menu-dark.png` (static mock, not the real components).

6. **Back-loop fix (BUG-146, folded in at the owner's choice 2026-12-11):** on the phone, `/m/account`'s back button
   calls `history.back()`, but «بازگشت به ساپیو» on `/market-guide`, `/guide` and `/support` is a `<Link to="/m/account">`
   that pushes a new entry, so account ↔ guide loop forever and Home is unreachable. A shared `GuideBackLink` goes one
   step back when the previous entry is inside Sapio, otherwise replaces with the source destination (`/m/account`,
   `/chat` or `/`). All guide pages in the hub (`/options-guide`, `/hedge-guide`, `/funds-guide` too) use it.

## Out of scope / coordination

- Messenger row (agreed with the Feature 202 Bale thread, owner asked this thread to own all menu edits): F202 never
  edits `m.account.index.tsx` / `account-menu.tsx`. F203 keeps «اتصال تلگرام» → `/telegram-link` while `/messengers`
  does not exist. When F202's last slice (PR 5: `/messengers` page with Telegram + Bale cards, `/telegram-link`
  redirect) merges, a small follow-up in this feature renames the row to «اتصال به پیام‌رسان‌ها» and points it at
  `/messengers` on phone and desktop (no switch; the page hides the Bale card while `Bale:Enabled` is off).
- No change to guide page content, routes, backend behaviour, billing or switches.

## Open questions (owner)

- OQ-A: New title for `/market-guide`: «نمونه پرسش‌ها و پاسخ‌ها» (recommended), «ساپیو چه پاسخ‌هایی می‌دهد؟», or «نمونه تحلیل‌ها».
- OQ-B: «تمرین اختیار معامله» moves into the hub (recommended) or stays a top-level row.
- OQ-C: Short hint lines under each hub row (recommended) or titles only.

## Risks

- One extra tap to reach support/guide on the phone; mitigated by the hint line and by the help assistant button in the
  app bar. Tests that look for the old rows/titles (`support-channels.test.tsx`, `option-practice-entry-points.test.tsx`,
  `auth-closed-registration.test.tsx`, SEO tests) are updated.
