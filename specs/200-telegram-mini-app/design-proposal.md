# Feature 200 — Sapio as a Telegram Mini App

Status: Gate A: Approved by Kamran on 2026-12-11

| | |
|---|---|
| **Status** | **Gate A: Approved by Kamran on 2026-12-11** (decision card «Approve recommended (A+B+link)», 19:31 UTC). Gate B pending (`tasks.md`). |
| Feature folder | `specs/200-telegram-mini-app/` (provisional number; renumber at merge if taken) |
| Layers / Area | backend, frontend, telegram-gateway (bot texts, menu button), ops · Authentication, Telegram, cross-cutting |
| Priority / Complexity | P1 · L |
| Depends on | 087 (Telegram account linking), 153 (mobile PWA workspace `/m`), 176 (owned identity: email + password enrollment, states A–D), 186 (product guide `/guide`), 194 (help assistant corpus) |
| Base | `develop` at `2bf7939` (v1.96.0), read 2026-12-11 |
| Open questions | OQ-495 … OQ-501 (in `specs/open-questions.md`) |
| Requested by | Kamran, 2026-12-11: serve the existing PWA as a Telegram Mini App; sign-in needs a solution because sign-in comes from TahlilApp; proposal: users first set email/mobile + password in their Sapio account, then sign in inside the mini app; update the onboarding everywhere, including /guide. |

## 1. Goal

The same web app that runs at `https://sapioai.ir` (mobile layout `/m`) opens inside Telegram from the bot
`@financialcopilot_bot` (profile «Open App» button, menu button and `t.me/financialcopilot_bot?startapp` links).
No second front end: one build, a small Telegram adapter that is active only inside Telegram.

## 2. What exists today (facts from the code)

| Fact | Where |
|---|---|
| Most users get their Sapio session from TahlilApp: `POST /api/auth/v1/tahlilapp/launch` (launch token → session + `financial_copilot_refresh` cookie, `SameSite=Strict`). TahlilApp cannot run inside Telegram. | `TahlilAppLaunchController.cs` |
| **Email + password sign-in already exists** (`POST /api/auth/v1/login`, `/auth` page). | `AuthController.cs`, `routes/auth.tsx` |
| **A TahlilApp user can already add a verified email and a password** in «پروفایل حساب» (Feature 176): `credentials/email` → email link → `credentials/password`. Account states: A = TahlilApp only, B = email verified no password, C = both, D = email only. | `AuthController.cs` 181–290, `profile-panel.tsx`, `OwnedIdentityService.ComputeAccountAuthState` |
| Mobile number is a verified **contact** field (SMS code via MelliPayamak), **not** a sign-in identifier. | `ProfileController` `mobile/request|confirm`, `MelliPayamakOtpSender.cs` |
| Telegram account linking exists; the bot already **acts as the linked Sapio user** (asks questions, spends that user's credit) through `TelegramLinkService.ResolveActorAsync(telegramUserId)`. | `TelegramLinkService.cs` 258 |
| The bot token lives **only** on the Linode gateway; the Iran API has none (`TELEGRAM_BOT_TOKEN: ""`). | `docker-compose.yml` 152, 796 |
| No `X-Frame-Options` / `frame-ancestors` today, so Telegram Web (iframe) can load the site. | grep of `ops/`, frontend, API |
| PWA: service worker `sw.js`, manifest, install prompt (`lib/pwa/install.ts`). | `src/frontend/public`, `lib/pwa` |

So the owner's proposal ("set email + password first, then sign in in the mini app") **already works for email
with no backend change**; it only needs the mini-app shell and onboarding text. Mobile + password does not exist.

## 3. Telegram Mini App facts that shape the design (core.telegram.org/bots/webapps, Bot API 10.1)

- Launch: Main Mini App (BotFather → profile «Open App», `t.me/<bot>?startapp=<param>`), menu button, inline/keyboard
  `web_app` buttons. `start_param` reaches the app.
- `Telegram.WebApp.initData` is a signed string (user id, name, `auth_date`, `hash`, `signature`). It must be
  validated on the server; `initDataUnsafe` must not be trusted.
- **Third-party validation without the bot token:** the `signature` field is an Ed25519 signature checked with
  Telegram's public key (production `e7bf03a2fa4602af4580703d88dda5bb59f32ed8b02a56c187fe7d34caed242d`) over
  `"<bot_id>:WebAppData\n" + sorted key=value lines` (without `hash` and `signature`). This lets the **Iran API**
  validate without moving the bot token off the gateway.
- Theme: `colorScheme` (light/dark), `themeParams`, CSS vars `--tg-theme-*`, `setHeaderColor/BackgroundColor`.
- Viewport: `expand()`, `requestFullscreen()`, `--tg-viewport-stable-height`, `--tg-safe-area-inset-*`,
  `--tg-content-safe-area-inset-*`; `disableVerticalSwipes()` so scrolling the chat does not close the app.
- Controls: `BackButton`, `MainButton`, closing confirmation.
- Links: `openLink(url)` opens the external browser; `openTelegramLink(url)` stays in Telegram. Plain `<a target=_blank>`
  and `window.open` behave inconsistently between clients.
- Storage: `CloudStorage`, `DeviceStorage`, `SecureStorage` (Keychain/Keystore, 10 items) — Bot API 9.0+.
- Script: `https://telegram.org/js/telegram-web-app.js`.
- Telegram policy: digital goods and services sold **inside** a mini app must be paid in Telegram Stars (see OQ-498).

## 4. Sign-in options

| | Option | User effort | Backend change | Security | Verdict |
|---|---|---|---|---|---|
| A | **Telegram link sign-in**: mini app sends `initData`; API validates (Ed25519), finds the **already linked** Sapio account and issues a normal session. | Zero for users who already connected Telegram (existing flow on `/telegram-link`). | New endpoint + Ed25519 check (small). | Same trust the bot already uses to spend that account's credit. | **Recommended**, primary path |
| B | **Email + password** (owner's proposal) inside the mini app, via the existing `/auth` form. | User must first add + verify an email and set a password in «پروفایل حساب» (opened from TahlilApp). | None. | Existing. | **Recommended** as the second path |
| B+ | After a B sign-in inside the mini app, offer **«اتصال همین تلگرام به حساب»** in one tap (initData proves the Telegram id, no bot deep link). Next time = option A. | One tap. | Small: link from validated initData. | Requires a signed-in session **and** valid initData. | **Recommended** |
| C | Mobile number + SMS code sign-in. | Low. | New: mobile as unique login id, SMS cost and abuse limits, account-lookup by mobile. | OK with rate limits. | Later (OQ-496) |
| D | Mobile number + password. | Like B. | New: mobile as unique login id; existing contact mobiles are not guaranteed unique. | OK. | Later (OQ-496) |
| E | One-time code shown on the website, typed in the mini app (device pairing). | Medium. | New. | OK. | Not needed if A exists |

**Recommendation: A + B + B+.**
- Linked users open the bot → «Open App» → they are in. No password needed.
- Not linked: the mini app shows a short screen: «ورود با ایمیل و گذرواژه» (form) plus the two ways to prepare an
  account: (1) open Sapio from TahlilApp → «اتصال تلگرام» (best: then the mini app signs in by itself), or
  (2) open Sapio from TahlilApp → «پروفایل حساب» → add email → confirm the email link → set a password.
- After a password sign-in, one tap links this Telegram account.
- A Telegram account that is not linked never creates a new Sapio account (registration stays closed; plans are sold
  in TahlilApp).

## 5. Design

### 5.1 Backend (Authentication context)

- `POST /api/auth/v1/telegram-mini-app/session` (anonymous, `PublicAuthentication` rate limit, no-store):
  body `{ initData }`.
  - Parse and validate in an Infrastructure adapter `TelegramInitDataValidator` behind an Application port:
    Ed25519 signature with the configured Telegram public key + bot id; `auth_date` not older than
    `MaxInitDataAgeMinutes` (OQ-499) and not in the future beyond clock skew; reject duplicate keys, oversized input
    (> 4 KB), missing `user.id`.
  - Look up the active link (`ResolveActorAsync`). Found → issue the same owned-identity session as `/login`
    (access token + refresh cookie). Session is tagged `source = telegram-mini-app` for audit.
  - Not found → `404` problem `telegram-not-linked` (no account info disclosed).
  - Revoked/disabled account → the same `403` as the password path.
- `POST /api/auth/v1/telegram-mini-app/link` (authenticated, `TelegramLinkManageSelf`): `{ initData }` → validates,
  then calls the existing link domain logic (same conflict rules as the bot flow: a Telegram id already linked to
  another account is refused with `telegram-already-linked`).
- Admin permissions: a session issued **only** from initData does not carry admin roles (OQ-497); an admin who
  signs in with a password inside the mini app gets the normal roles.
- Config (all default off/empty): `Authentication:TelegramMiniApp:Enabled`, `:BotId` (8405781191),
  `:PublicKeyHex` (production key), `:MaxInitDataAgeMinutes`. No bot token on the Iran host.
- Observability: structured log per attempt (outcome: ok / not-linked / bad-signature / expired / disabled), counter
  per outcome, Telegram user id hashed in logs.

### 5.2 Frontend (one build)

- Entry route **`/tg`** (BotFather Main Mini App URL `https://sapioai.ir/tg`). It is `noindex` and not in the
  sitemap.
- Telegram detection: `tgWebAppData` in the launch URL hash or `window.Telegram.WebApp.initData`. Only then load
  `telegram-web-app.js` (normal web users in Iran never wait on a filtered telegram.org). If the script does not load
  in 4 s, fall back to the URL-hash `initData` (enough for sign-in) and continue without native controls.
- `/tg` flow: has session → `/m` (or `start_param` target, from a closed allow-list). No session → call
  `telegram-mini-app/session` → `/m`. `telegram-not-linked` → «ورود به ساپیو در تلگرام» screen (§4). After a password
  sign-in → «این تلگرام را به حساب وصل کنم؟» card (B+).
- A `TelegramMiniAppAdapter` (lib/telegram-mini-app/) owns all `WebApp` calls:
  - theme: Telegram `colorScheme` sets Sapio light/dark (Sapio colors kept; header/background color set from Sapio
    tokens);
  - viewport: `expand()`, `disableVerticalSwipes()`, safe-area CSS vars on the `/m` shell, chat composer pinned to
    `--tg-viewport-stable-height`;
  - `BackButton` mirrors router history (hidden on `/m` home);
  - external links (TahlilApp, Instagram, support pages abroad) via `openLink`; `t.me` links via
    `openTelegramLink`;
  - PWA install prompt and update toast hidden inside Telegram; service worker kept (offline page still useful).
- Outside Telegram nothing changes.
- Purchase / top-up buttons inside the mini app: see OQ-498.

### 5.3 Bot, BotFather, ops

- Owner steps (documented in `docs/deployment/telegram-mini-app.md`): BotFather → `/mybots` → Bot Settings →
  Configure Mini App → enable, URL `https://sapioai.ir/tg`; optional menu button «باز کردن ساپیو» with the same URL.
- Bot texts: `/start` and `/help` get a line «ساپیو را مستقیم داخل تلگرام باز کنید: دکمهٔ Open App»; when an
  unlinked user writes to the bot, the existing "connect your account" reply mentions the mini app path too.
  This is a gateway/API text change → Linode gateway rebuild (existing procedure).
- Production switch `TELEGRAM_MINI_APP_ENABLED` (+ `TELEGRAM_MINI_APP_BOT_ID`, `TELEGRAM_MINI_APP_PUBLIC_KEY_HEX`) in
  `.env` → `docker compose up -d api`. CHANGELOG line only after the owner turns it on.

### 5.4 Onboarding and guide updates ("everywhere")

| Place | Change |
|---|---|
| `/guide` «راهنمای سایت» (`ProductGuideContent.cs`) | New section `telegram-mini-app` «ساپیو داخل تلگرام (مینی‌اپ)» with steps for both paths and pictures (light/dark, regenerated by script like `telegram-guide-pictures.browser.mjs`); `telegram` section gets a line pointing to it; `credit` section: buying stays in TahlilApp. |
| Account section of the guide | New step: «افزودن ایمیل و گذرواژه» (for signing in outside TahlilApp: mini app, Android). |
| «پروفایل حساب» (`profile-panel.tsx`) | Short hint above the email/password block: «برای ورود در مینی‌اپ تلگرام یا اپ اندروید». |
| `/telegram-link` page | After linking: «حالا می‌توانید ساپیو را داخل تلگرام باز کنید» + `t.me/financialcopilot_bot?startapp` link. |
| Sign-in page `/auth` | One line: account without password → how to set one (link to the guide section). |
| Help assistant | `HelpFixedAnswers` starter on «ورود از تلگرام»; regenerate `frontend-guides.generated.md` (`npm run help-corpus`). |
| `/support`, `llms-full.txt` | Picks up the guide text automatically; checked. |
| Bot `/start`, `/help` | §5.3. |

## 6. Risks and checks before Gate B

1. **Reachability from VPN exits (blocking risk).** Telegram is filtered in Iran, so mini-app traffic to `sapioai.ir`
   and `api.sapioai.ir` usually leaves through the user's VPN (a foreign IP). Earlier checks: prod answered from Linode
   (India) but not from US cloud ranges. A short probe (several foreign exits incl. Europe/US + Iran) is the first
   task; if foreign ranges are blocked by the host, the mini app cannot work for those users and this needs its own
   decision (OQ-495). Owner, 2026-12-11: Iranian Telegram users also use a VPN, so this traffic does come
   from foreign exits; the probe confirms the site answers them.
2. **Telegram Web / Desktop iframe:** in web.telegram.org the app runs in a cross-site iframe; the `SameSite=Strict`
   refresh cookie is not sent, so the session lasts one access token. Option A re-signs in from initData on each open,
   which covers it; password users there re-enter the password after expiry. Documented, not fixed.
3. **iOS WebView storage** may be cleared; again covered by A.
4. **initData replay:** short max age + HTTPS only + no logging of raw initData.
5. **Telegram payment policy:** no purchase inside the mini app (OQ-498).
6. **Two answers to one Telegram user:** the bot chat and the mini app share the same account and credit; no new
   billing rule.

## 7. Delivery slices (for Gate B)

1. Probe (§6.1) — no code in prod, result to the owner.
2. Backend: validator, session + link endpoints, switch off, unit tests with Telegram's documented test vectors and
   our own signed samples; architecture tests.
3. Frontend: `/tg`, adapter, not-linked screen, link card; vitest + Playwright check with a fake `Telegram.WebApp`.
4. Guide / help / profile / bot texts + pictures; help corpus regenerated.
5. Ops doc (BotFather, `.env`), gateway text rebuild; CHANGELOG line after the owner turns it on.

## 8. Out of scope

- Telegram Stars payments, Telegram-only accounts (registration without TahlilApp), mobile-number sign-in (OQ-496),
  push notifications through the mini app, a separate mini-app design.

## 9. Open questions (owner decides)

| OQ | Question | Recommendation |
|---|---|---|
| OQ-495 | If the reachability probe shows foreign VPN exits are blocked, what then? | Decide after the probe. |
| OQ-496 | Mobile number as a sign-in identifier (SMS code or password)? | Not now; email + password + Telegram link first. |
| OQ-497 | Sessions created only from Telegram initData: without admin roles? | Yes, admin roles only after a password sign-in. |
| OQ-498 | Purchase/top-up buttons inside the mini app (Telegram's Stars rule for digital goods)? | Hide the buttons inside the mini app; show «خرید اشتراک و اعتبار از طریق تحلیل‌اپ» as plain text. |
| OQ-499 | Maximum age of `initData` for sign-in? | 60 minutes. |
| OQ-500 | Sign-in paths in the mini app: A + B + one-tap link (recommended), or B only (owner's original proposal)? | A + B + B+. |
| OQ-501 | Menu button in the bot chat in addition to «Open App»? | Yes, «باز کردن ساپیو». |
