# User Story: «راهنما و پشتیبانی» hub in the account menus

## Feature Folder

`203-help-and-support-hub`

## Layers / Area

Layers: frontend (+ two backend label strings)
Area: cross-cutting (navigation; ProductGuide, Support, option practice, help assistant)

## Priority

P2

## Complexity

M

## Depends On

None

## References

- `specs/203-help-and-support-hub/design-proposal.md` (approved at Gate A 2026-12-11), mockups `help-menu-light.png`, `help-menu-dark.png`
- Related specs: `specs/166-*` (market guide), `specs/186-sapio-product-guide`, `specs/192-support-channels`, `specs/174-*` (option practice), `specs/194-*` (help assistant), `specs/202-bale-bot-and-mini-app` (messenger row hand-off)
- Code: `src/frontend/src/routes/m.account.index.tsx`, `src/frontend/src/components/app/account-menu.tsx`, `src/frontend/src/components/mobile/top-app-bar.tsx`, `src/frontend/src/routes/{market-guide,options-guide,hedge-guide,funds-guide}.tsx`, `src/frontend/src/components/app/{product-guide/product-guide-page,support/support-page}.tsx`, `src/frontend/src/components/app/help-assistant/help-assistant-entry.tsx`
- Backend labels: `FinancialCopilot.Application/AI/ProductGuide/ProductGuideContent.cs`, `FinancialCopilot.Application/AI/HelpAssistant/ProductGuideHelpCorpus.cs`, `.../HelpAssistant/Corpus/frontend-guides.generated.md`

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As a Sapio user,
I want every guide, tutorial and support channel in one clearly named place in my account menu, and a back button that
always takes me out,
so that I find the right help quickly and never get stuck between two pages.

## Business Context

The phone account page lists four help-like rows side by side, three guides (options, hedge, funds) are not linked at
all, «راهنمای تحلیل و رصد بازار» does not describe the example-gallery page, and on the phone the back buttons of the
account page and the guide/support pages bounce between each other forever (BUG-146).

## Scope

- Phone: one «راهنما و پشتیبانی» row; new page `/m/account/help`; account list split into three cards.
- Desktop: one «راهنما و پشتیبانی» sub-menu in the account menu.
- One list owner `lib/help-hub/entries.ts` for both.
- Rename `/market-guide` title to «نمونه پرسش‌ها و پاسخ‌ها» (frontend + backend labels).
- BUG-146: shared guide back link that goes back one step inside Sapio, otherwise replaces.

## Out Of Scope

- Guide page content, routes, backend behaviour, billing, switches.
- Messenger row rename to «اتصال به پیام‌رسان‌ها» → `/messengers`: follow-up in this feature after F202 PR 5 merges.
- Desktop header icon set (only the hint text follows the rename).

## Functional Requirements

1. Phone `/m/account` shows, in order: card 1 profile, messages, alerts (when available), «اتصال تلگرام»; card 2 one row
   «راهنما و پشتیبانی» with hint «آموزش‌ها، نمونه پرسش‌ها و تماس با ما» → `/m/account/help`; card 3 dark mode, install
   (when installable), desktop version, admin (when admin); then sign-out. The rows «راهنمای ساپیو», «پشتیبانی و ارتباط
   با ما», «راهنمای تحلیل و رصد بازار», «تمرین اختیار معامله» no longer appear on `/m/account`.
2. `/m/account/help` (MobileScreen, title «راهنما و پشتیبانی», back fallback `/m/account`) shows:
   a. a «از دستیار راهنما بپرسید» card that opens the help assistant bottom sheet, only when the assistant is enabled for
      the user (same condition as the app-bar button);
   b. group «شروع کار»: «راهنمای کار با ساپیو» → `/guide?source=mobile`, «نمونه پرسش‌ها و پاسخ‌ها» → `/market-guide?source=mobile`;
   c. group «آموزش بازار»: «راهنمای اختیار معامله» → `/options-guide`, «راهنمای پوشش ریسک» → `/hedge-guide`,
      «راهنمای انواع صندوق‌ها» → `/funds-guide`, «تمرین اختیار معامله» → `/m/option-practice` (only when option practice is available);
   d. group «پشتیبانی»: «پشتیبانی و ارتباط با ما» → `/support?source=mobile`.
   Each row has an icon tile, title, one-line hint, chevron, min height 56 px.
3. Desktop account menu: the rows «راهنمای ساپیو», «پشتیبانی و ارتباط با ما», «تمرین اختیار معامله» are replaced by one
   sub-menu trigger «راهنما و پشتیبانی» whose content shows the same groups and items as FR-2 (desktop paths:
   `source=desktop`, practice → `/option-practice`), including the help-assistant item when enabled (opens the existing
   desktop side sheet). Keyboard and RTL behaviour come from Radix `DropdownMenuSub`.
4. Both surfaces render from `lib/help-hub/entries.ts` (group, id, title, hint, icon key, phone path, desktop path,
   visibility condition). Titles reuse the existing constants (`PRODUCT_GUIDE_TITLE`, `MARKET_GUIDE_TITLE`,
   `OPTIONS_GUIDE_TITLE` shown as «راهنمای اختیار معامله», `HEDGE_GUIDE_TITLE`, `FUNDS_GUIDE_TITLE`, `PRACTICE_TITLE`, `SUPPORT_TITLE`).
5. `MARKET_GUIDE_TITLE` = «نمونه پرسش‌ها و پاسخ‌ها» (page h1, document/SEO title, header hint, llms.txt/sitemap text);
   backend guide place label and help-assistant corpus label for `/market-guide` use the same words; the generated
   corpus is regenerated with the repo script.
6. BUG-146: the «بازگشت به ساپیو» control on `/market-guide`, `/guide`, `/support` is one shared `GuideBackLink`
   (`/options-guide`, `/hedge-guide`, `/funds-guide` already go back through history and are unchanged): when the router can go back inside the app it calls `history.back()`;
   otherwise it navigates with `replace` to `/m/account` (source mobile), `/chat` (source desktop) or `/` (no source).
   Its `href` stays a real link for crawlers and new tabs.
7. «اتصال تلگرام» row text and target unchanged in this feature.

## Data / Schema

None.

## Acceptance Criteria

- [x] AC-1 Phone account page matches FR-1 (Vitest render test checks row order and absence of the four old rows).
- [x] AC-2 `/m/account/help` shows the groups and links of FR-2; practice row hidden when practice is off; assistant card hidden when the assistant is off.
- [x] AC-3 Desktop account menu shows one «راهنما و پشتیبانی» sub-menu with the FR-3 items (Vitest opens menu and sub-menu).
- [x] AC-4 Options, hedge and funds guides are reachable from both menus.
- [x] AC-5 No visible text «راهنمای تحلیل و رصد بازار» remains in frontend or backend source (CHANGELOG history excepted).
- [x] AC-6 BUG-146: account → guide → back → back lands on the page before the account page (test with memory history); a direct visit to a guide with `source=mobile` goes to `/m/account` with replace.
- [x] AC-7 Light and dark screenshots of the phone account page, hub page and desktop sub-menu at 390 px and 1280 px look like the approved mockup.
- [x] AC-8 Existing tests updated; lint, test, build green; typecheck adds no error beyond the baseline; backend build + affected tests green.

## Assumptions

- The help assistant status hook (`useHelpAssistantStatus`) is the right visibility condition for the assistant entry.
- «راهنمای اختیار معامله» is a menu-only short form; the options guide page keeps its h1 «راهنما و آموزش اختیار معامله».
