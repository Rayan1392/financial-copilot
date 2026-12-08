# User Story: Public guide pages readable by search engines and AI assistants

## Feature Folder

`193-public-guides-crawlable`

## Layers / Area

Layers: frontend | ops
Area: cross-cutting

## Priority

P1

## Complexity

M

## Depends On

186-sapio-product-guide, 173 options guide, 187-fund-categories (/funds-guide), 188-protective-put-planner (/hedge-guide), 192-support-channels (/support) — all released.

## References

- `specs/193-public-guides-crawlable/design-proposal.md` (approved at Gate A, 2026-12-08)
- `src/frontend/src/routes/{__root,index,guide,options-guide,funds-guide,hedge-guide,market-guide,support}.tsx`
- `src/frontend/src/lib/product-guide.functions.ts`, `src/frontend/src/lib/product-guide/use-product-guide.ts`
- `src/frontend/src/lib/{options-guide,funds-guide,hedge-guide,support}/` content modules
- `src/frontend/src/integrations/financial-copilot/api-client.server.ts`
- `docs/deployment/docker-compose.md`; `specs/open-questions.md` OQ-441–443
- External: robots.txt (RFC 9309), sitemaps.org protocol, llmstxt.org, schema.org Article / FAQPage / BreadcrumbList / Organization / WebSite

## Standards Source Of Truth

Obey `.claude/rules/*`. Do not copy rule text into this spec.

## User Story

As someone searching Google or asking an AI assistant (ChatGPT, Claude, Perplexity…) about Iranian options, funds or
how Sapio works,
I want Sapio's public guides to be found, read and cited without signing in,
so that Sapio's guides reach new users and the answers point to Sapio.

## Business Context

Public guides are Sapio's best acquisition content. Today `/guide` sends crawlers an empty shell, no page tells
crawlers what may be indexed, and all pages share one description, so search engines and AI assistants cannot use them well.

## Scope

- `/guide` content rendered in the server HTML.
- One list of public pages; per-page title, description, canonical, Open Graph, Twitter tags.
- JSON-LD: Organization + WebSite on `/`; Article + BreadcrumbList on guides; FAQPage on `/options-guide`, `/hedge-guide`.
- Server routes `robots.txt`, `sitemap.xml`, `llms.txt`, `llms-full.txt`.
- `noindex` on private app pages.
- Owner instructions for Google Search Console and Bing Webmaster Tools.

## Out Of Scope

- New guide text or edits to existing guide text.
- Hosting changes (static copy abroad, Cloudflare proxy) — separate Gate A only if the post-release check from US addresses fails.
- Indexing of answers, chats, signed-in pages; `/releases` in the sitemap (OQ-443).

## Functional Requirements

1. Public pages (single list `src/frontend/src/lib/seo/public-pages.ts`): `/`, `/guide`, `/options-guide`, `/funds-guide`, `/hedge-guide`, `/market-guide`, `/support`. Each entry: path, Persian title, Persian description (≤ 160 chars), kind (home | guide | support), sitemap change frequency.
2. `/guide` has a route loader that reads the guide through the existing `getProductGuide` server function with an explicit 3 s timeout. Success → the page renders all sections from the loader data and the query starts with it (no second fetch). Timeout/failure → loader returns no data, the page behaves exactly as today (client fetch, «تلاش دوباره»), and the failure is logged once without user data.
3. Every public page head: own `<title>`, `description`, `og:title`, `og:description`, `og:url`, `og:locale=fa_IR`, `twitter:title`, `twitter:description`, and `<link rel="canonical">` = site origin + path, never with a query string or hash.
4. Site origin is one constant `https://sapioai.ir`, overridable at build time (`VITE_PUBLIC_SITE_ORIGIN`).
5. JSON-LD (`<script type="application/ld+json">`): `/` → Organization (name «ساپیو», url, logo, sameAs = Telegram and Instagram addresses from `lib/support`) + WebSite; each guide → Article (headline, description, inLanguage `fa`, publisher Organization, url, dateModified = build date) + BreadcrumbList (ساپیو › page); `/options-guide` and `/hedge-guide` → FAQPage built from `OPTIONS_GUIDE_FAQ` / `HEDGE_GUIDE_FAQ` (exactly the visible text).
6. `GET /robots.txt` (text/plain): for the production host, `User-agent: *` with `Allow: /` and `Disallow:` for private paths (`/chat`, `/c/`, `/m`, `/admin`, `/messages`, `/alerts`, `/profile`, `/top-up`, `/telegram-link`, `/followed-symbols`, `/disclosures`, `/option-practice`, `/getCompanyId`, `/launch`, `/auth`, `/forgot-password`, `/reset-password`, `/verify-email`, `/verify-enrollment`, `/confirm-email-change`, `/telegram/`, `/_serverFn`, `/api/`); named groups for GPTBot, OAI-SearchBot, ChatGPT-User, ClaudeBot, Claude-SearchBot, Claude-User, Google-Extended, PerplexityBot, CCBot with the same rules (OQ-441 allow); `Sitemap:` line. Any other host (develop, local) → `Disallow: /`.
7. `GET /sitemap.xml` (application/xml): the public pages, absolute URLs, `lastmod` = build date, no `/releases`.
8. `GET /llms.txt` (text/plain; charset=utf-8, llmstxt.org format): `# ساپیو`, a one-paragraph Persian summary, `## راهنماها` with a Markdown link + description per public guide, link to `llms-full.txt`.
9. `GET /llms-full.txt`: plain text of all guides — options, funds, hedge, support from their content modules; `/guide` from the guide API with the same 3 s timeout (on failure that section is a link with a one-line note, response still 200). Each section headed with its title and canonical URL.
10. Private app routes render `<meta name="robots" content="noindex, nofollow">`.
11. Server routes answer with `Cache-Control: public, max-age=3600`.

## UI

No visible change. Head tags and JSON-LD only.

## Non-Functional Requirements

- SSR of `/guide` never waits more than 3 s on the API; no retry during SSR.
- No user data, tokens, or query strings in canonical URLs, JSON-LD, sitemap or llms files.
- Existing behaviour of all guides (anchors, `?source=` back link, hash scroll) unchanged.

## Acceptance Criteria

- [ ] With JavaScript disabled, the server HTML of `/guide` contains every section title from the guide API (test with a fixture API).
- [ ] With the guide API failing or slower than 3 s, `/guide` still returns 200 and shows today's loading/retry behaviour.
- [ ] Each public page has its own title, description and canonical; canonical of `/options-guide?source=mobile` is `https://sapioai.ir/options-guide`.
- [ ] JSON-LD on `/`, guides and FAQ pages parses as JSON and has the required schema.org types; FAQ text equals the page's FAQ text.
- [ ] `/robots.txt`, `/sitemap.xml`, `/llms.txt`, `/llms-full.txt` return 200 with the right content type; robots allows every public page and blocks every private path; non-production host gets `Disallow: /`.
- [ ] Sitemap lists exactly the public-page list; a unit test fails if a listed path has no route.
- [ ] Private app pages carry `noindex`.
- [ ] After release: live check on sapioai.ir (status, content type) and owner instructions for Search Console + Bing delivered.

## Assumptions

- Production host is `sapioai.ir` behind Caddy, which passes `/robots.txt` etc. to the frontend (checked 2026-12-08: today they reach the app's 404).
- The site answers crawlers outside Iran (checked from India 2026-12-08); a US check follows release.
