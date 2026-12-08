# Design proposal — Public guide pages readable by search engines and AI assistants

Status: **Gate A approved by Kamran on 2026-12-08** (card «تأیید با پیشنهادها»: OQ-441 allow training crawlers, OQ-442 llms-full.txt yes, OQ-443 /releases not in sitemap)

## Feature Folder   `193-public-guides-crawlable` (provisional number)
## Layers / Area    frontend · ops · cross-cutting
## Priority         P1
## Complexity       M
## Depends On       186-sapio-product-guide, 173 options guide, 187 funds guide, 188 hedge guide, 192 support channels
## References       src/frontend/src/routes/{guide,options-guide,funds-guide,hedge-guide,market-guide,support,__root}.tsx,
##                  src/frontend/src/lib/product-guide.functions.ts, src/frontend/public/, docs/deployment/docker-compose.md

## 1. Request

Owner (2026-12-08): the guide pages and the options guide/training must be open without sign-in to search-engine
and AI crawlers (Google, ChatGPT, Claude…), so AI assistants can read and cite them, and Google can index them.

## 2. Discovery (facts checked on develop 31ec2b5, local production build served with wrangler)

| Page | Sign-in | Text in the server HTML (what a crawler without JS sees) |
|---|---|---|
| `/guide` | none | **Only the header and «در حال دریافت راهنما…»** (235 chars). Sections are fetched in the browser after load (`useProductGuide` → `GET /api/ai/v1/guide`). |
| `/options-guide` | none | Full text, ~45,000 chars, all 22 lessons + glossary + FAQ. |
| `/funds-guide` | none | Full text, ~7,200 chars. |
| `/hedge-guide` | none | Full text, ~5,700 chars. |
| `/market-guide` | none | Full text. |
| `/support` | none | Full text. |
| `/` | none | Intro + sign-in form. |
| `/robots.txt`, `/sitemap.xml`, `/llms.txt` | — | **404** (the app's «۴۰۴» page). |

Other gaps, on every page:
- Same `description`, `og:title`, `og:description` for all pages (the root's «کوپایلوت هوش مصنوعی بازار سرمایه ایران»).
- No `<link rel="canonical">`, no `og:url`. The guides are also linked as `?source=desktop|mobile`, so each guide has
  three URLs with the same content.
- No structured data (JSON-LD).
- Phone redirects (Feature 153) do not touch the guide paths — good, nothing to change.

**Reachability from abroad.** Crawlers run outside Iran. Read-only check on 2026-12-08 (Iran production host
185.126.203.173 behind Caddy):
- From the owner's PC (Iran) and from the Linode host (India): `/guide` 200 in 0.1–0.8 s, `/options-guide` 200,
  `/robots.txt`, `/sitemap.xml`, `/llms.txt` 404 with the app's HTML page. No `X-Robots-Tag`, no `Cache-Control`.
- From this cloud environment (US) the site could not be reached, and Anthropic's own fetcher reported "robots.txt
  could not be read". This may be a limit of this environment, or US address ranges may be blocked on the Iranian
  side. Google and the AI crawlers crawl mostly from US addresses, so this is re-checked after release (§4).

## 3. Proposed design (code part, works on any host)

### 3.1 `/guide` content in the server HTML
- Add a route `loader` to `/guide` that calls the existing server function `getProductGuide()` during SSR, with an
  explicit **3 s timeout** (Release It: no infinite wait; the API client has none today).
- The page uses the loader result as `initialData` of the existing `useProductGuide` query, so the browser does not
  fetch again; behaviour for users is unchanged.
- If the API is slow or fails during SSR, the loader returns nothing and the page falls back to today's client fetch
  and «تلاش دوباره» — the page never breaks because of SSR.

### 3.2 One list of public pages (single owner of the fact)
`src/frontend/src/lib/seo/public-pages.ts`: path, Persian title, Persian one-line description, page type
(guide / support / home / releases), change frequency. Everything below derives from it.

### 3.3 Per-page head
For each public page: its own `description`, `og:title`, `og:description`, `og:url`, `twitter:*`,
`<link rel="canonical" href="https://sapioai.ir/<path>">` (always without `?source=`), `og:locale=fa_IR`.
Origin from one constant (`https://sapioai.ir`), overridable by build env for develop.

### 3.4 Structured data (JSON-LD)
- `/`: `Organization` (name ساپیو, logo, sameAs Telegram/Instagram channels from Feature 192) + `WebSite`.
- Guides: `Article` (headline, description, inLanguage fa, publisher, dateModified = build date) + `BreadcrumbList`.
- `/options-guide`, `/hedge-guide`: `FAQPage` built from the existing FAQ arrays (same text as on the page).

### 3.5 `robots.txt`, `sitemap.xml`, `llms.txt` as server routes
- `robots.txt`: `Allow: /` for all crawlers, `Disallow` for private/app paths (`/chat`, `/c/`, `/m/`, `/admin`,
  `/messages`, `/alerts`, `/profile`, `/top-up`, `/telegram-link`, `/followed-symbols`, `/disclosures`, `/_serverFn`,
  `/api/`, reset/verify pages), and `Sitemap: https://sapioai.ir/sitemap.xml`. AI crawlers named explicitly
  (see OQ-A).
- `sitemap.xml`: the public pages from §3.2, `lastmod` = build date.
- `llms.txt` (llmstxt.org format): a short Persian description of Sapio and a link list of the guides with one-line
  descriptions, so AI assistants find the right page.
- `llms-full.txt` (optional, OQ-B): the text of all guides in one plain-text file for AI assistants.
- Private app pages also get `<meta name="robots" content="noindex">` so a link from elsewhere does not get them
  indexed (robots.txt alone blocks crawling, not indexing).

### 3.6 Tests
- Unit: public-pages list ↔ routes exist; robots/sitemap/llms output; head contains canonical without `?source`.
- Browser/SSR test (script like the existing `*.browser.mjs`): fetch each public page **with JavaScript disabled**
  and assert the main text is present (for `/guide`: section titles from a fixture API).

## 4. Hosting part (contingency)

The site answers from India, so §3 is expected to be enough. After release, verify from US addresses: Search
Console «URL Inspection → Test live URL» (Googlebot) and a fetch from Claude's own web tool. Only if those fail:
1. *Static copy of the public pages outside Iran* (recommended then): pre-rendered public pages served from the
   Linode host or Cloudflare Pages at e.g. `guide.sapioai.ir`, canonical there; the app on the Iranian host untouched.
2. *Cloudflare proxy for the whole domain*: simple, but all Iranian users then depend on Cloudflare during
   internet disruptions — risky.
3. Ask the Iranian host to allow foreign traffic, if it is their firewall rule.
This would come back as its own Gate A; it is not part of this proposal.

## 5. Steps that need the owner's hands
- Google Search Console: verify `sapioai.ir` (DNS TXT record in Cloudflare) and submit `sitemap.xml`; request
  indexing for `/guide` and `/options-guide`.
- Bing Webmaster Tools (recommended): ChatGPT search and Copilot use Bing's index; import from Search Console.
- Nothing to do for Claude/ChatGPT/Perplexity: they read robots.txt and llms.txt themselves.

## 6. Out of scope
- New guide content or rewriting existing text.
- Indexing of answers, chats, or any signed-in page.
- Paid SEO tools, ads.

## 7. Open questions (to be numbered in specs/open-questions.md after Gate A)
- **OQ-A** AI training crawlers (GPTBot, ClaudeBot, Google-Extended, CCBot): allow too (recommended: yes — models
  then know Sapio even without a live search), or allow only search/answer crawlers (OAI-SearchBot, ChatGPT-User,
  Claude-SearchBot, Claude-User, PerplexityBot)?
- **OQ-B** `llms-full.txt` with the full text of all guides: yes (recommended) / no.
- **OQ-C** Also list `/releases` (release history) in the sitemap? Recommended: no (thin, changes daily).

## 8. Risks
- SSR loader adds up to 3 s to the first byte of `/guide` when the API is slow → bounded by the timeout, falls back.
- Wrong `Disallow` could hide a public page → unit test ties robots.txt to the public-pages list.
- Google may take days to weeks to index; AI assistants cite only after their crawler visits.
