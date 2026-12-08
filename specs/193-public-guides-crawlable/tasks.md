# Tasks: Public guide pages readable by search engines and AI assistants

Status: Gate A: Approved by Kamran on 2026-12-08; Gate B: Approved by Kamran on 2026-12-08 (card «تأیید Gate B، شروع کن»)

## Feature Folder

`193-public-guides-crawlable`

## Before Starting

- [x] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (all released by v1.80.0).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-441–443 answered).

## Implementation Tasks

### 1. Public-page list and site origin
- [x] T1 `lib/seo/public-pages.ts` (FR1) and `lib/seo/site.ts` (origin constant, `VITE_PUBLIC_SITE_ORIGIN`, build date) (FR4).
- [x] T2 `lib/seo/head.ts`: helper building meta/link entries for a public page (FR3) and JSON-LD builders (FR5).

### 2. Pages
- [x] T3 Use the helper in the `head` of `/`, `/guide`, `/options-guide`, `/funds-guide`, `/hedge-guide`, `/market-guide`, `/support`; FAQPage on options/hedge guides (FR3, FR5).
- [x] T4 `/guide` loader with 3 s timeout + `initialData` in `useProductGuide`; fallback unchanged (FR2).
- [x] T5 `noindex, nofollow` on private app routes (`_app` layout, `/m`, `/admin*`, auth/reset/verify/launch pages) (FR10).

### 3. Server routes
- [x] T6 `/robots.txt` (FR6, host check), `/sitemap.xml` (FR7), `/llms.txt` (FR8), `/llms-full.txt` (FR9), with `Cache-Control` (FR11).

### 4. Docs
- [x] T7 `docs/deployment/seo-and-crawlers.md`: what is served, how to add a public page, owner steps for Google Search Console (domain verification by DNS TXT in Cloudflare, sitemap submit, URL inspection) and Bing Webmaster Tools (import from Search Console); `specs/README.md` index entry; CHANGELOG `[Unreleased]` Persian line.

## Tests

- [x] Vitest: public-pages ↔ route tree; robots (public allowed, private disallowed, non-prod host `Disallow: /`); sitemap = list; llms files contain every guide; canonical strips `?source`; JSON-LD parses, FAQ equals content.
- [x] Vitest: `/guide` loader — success, error, timeout (fake timers).
- [x] SSR check script (`scripts/seo-ssr.browser.mjs`): production build served by wrangler with a fixture guide API; fetch each public page without JS and assert main text, canonical, JSON-LD; fetch the four text routes.

## Definition Of Done

- [~] In `src/frontend`: `npm run build` green; eslint clean on every touched file (repo-wide `npm run lint` has pre-existing errors in untouched files); vitest failures only the pre-existing ones above; `npm run typecheck` adds no error beyond `specs/test-baseline.md`.
- [x] No backend change, so `dotnet test` is not required.
- [ ] Acceptance criteria in `user-story.md` all checked (post-release live check reported to the owner).
- [x] Reference docs updated (T7).
- [x] CHANGELOG `[Unreleased]` line.

## Implementation notes (2026-12-08)

- Private pages get `noindex` from the root route default; public pages override it (TanStack dedupes meta by name,
  deepest route wins) — one rule instead of a tag on every private route.
- The /guide loader reads on the server only; in the browser it never waits (old behaviour kept). The 3 s limit test
  is on `readProductGuideWithin` (fake timers).
- robots.txt: `/m` would hide `/market-guide` (prefix match), so the phone app is `/m$` + `/m/`, and every public
  page also has an explicit `Allow`. Test simulates Google's longest-match rule.
- SSR check: `npm run test:seo-ssr` (fixture guide API + Vite SSR; also with the API slower than 3 s).
- Frontend vitest: 3 failures, the same 3 fail on develop without this change (fa-terminology on profile-editor /
  grounded-answer fixture, markdown-message quarterly table, monthly-product-trend chart); 3 `scripts/*.browser.test.mjs`
  suites need a browser runner. `tsc --noEmit`: 37 errors = baseline, none in touched files.
