# Tasks: Public guide pages readable by search engines and AI assistants

Status: Gate A: Approved by Kamran on 2026-12-08 — plan proposed, Gate B not approved

## Feature Folder

`193-public-guides-crawlable`

## Before Starting

- [ ] This file's `Status:` line records Gate B approval by the owner.
- [x] The features in `Depends On` are done (all released by v1.80.0).
- [x] Read `user-story.md`, the references it lists, and the relevant `docs/` files.
- [x] No open question in `specs/open-questions.md` blocks this spec (OQ-441–443 answered).

## Implementation Tasks

### 1. Public-page list and site origin
- [ ] T1 `lib/seo/public-pages.ts` (FR1) and `lib/seo/site.ts` (origin constant, `VITE_PUBLIC_SITE_ORIGIN`, build date) (FR4).
- [ ] T2 `lib/seo/head.ts`: helper building meta/link entries for a public page (FR3) and JSON-LD builders (FR5).

### 2. Pages
- [ ] T3 Use the helper in the `head` of `/`, `/guide`, `/options-guide`, `/funds-guide`, `/hedge-guide`, `/market-guide`, `/support`; FAQPage on options/hedge guides (FR3, FR5).
- [ ] T4 `/guide` loader with 3 s timeout + `initialData` in `useProductGuide`; fallback unchanged (FR2).
- [ ] T5 `noindex, nofollow` on private app routes (`_app` layout, `/m`, `/admin*`, auth/reset/verify/launch pages) (FR10).

### 3. Server routes
- [ ] T6 `/robots.txt` (FR6, host check), `/sitemap.xml` (FR7), `/llms.txt` (FR8), `/llms-full.txt` (FR9), with `Cache-Control` (FR11).

### 4. Docs
- [ ] T7 `docs/deployment/seo-and-crawlers.md`: what is served, how to add a public page, owner steps for Google Search Console (domain verification by DNS TXT in Cloudflare, sitemap submit, URL inspection) and Bing Webmaster Tools (import from Search Console); `specs/README.md` index entry; CHANGELOG `[Unreleased]` Persian line.

## Tests

- [ ] Vitest: public-pages ↔ route tree; robots (public allowed, private disallowed, non-prod host `Disallow: /`); sitemap = list; llms files contain every guide; canonical strips `?source`; JSON-LD parses, FAQ equals content.
- [ ] Vitest: `/guide` loader — success, error, timeout (fake timers).
- [ ] SSR check script (`scripts/seo-ssr.browser.mjs`): production build served by wrangler with a fixture guide API; fetch each public page without JS and assert main text, canonical, JSON-LD; fetch the four text routes.

## Definition Of Done

- [ ] In `src/frontend`: `npm run lint`, `npm run test`, `npm run build` green; `npm run typecheck` adds no error beyond `specs/test-baseline.md`.
- [ ] No backend change, so `dotnet test` is not required.
- [ ] Acceptance criteria in `user-story.md` all checked (post-release live check reported to the owner).
- [ ] Reference docs updated (T7).
- [ ] CHANGELOG `[Unreleased]` line.
