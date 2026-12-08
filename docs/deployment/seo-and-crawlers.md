# Search engines and AI crawlers (Feature 193)

What the frontend serves to Google, Bing and AI assistants (ChatGPT, Claude, Perplexity…), and the owner's steps.

## What is served

| Address | Source | Notes |
|---|---|---|
| Public pages `/`, `/guide`, `/options-guide`, `/funds-guide`, `/hedge-guide`, `/market-guide`, `/support` | `src/frontend/src/lib/seo/public-pages.ts` (single list) | Full text in the server HTML; own title/description; `canonical` without `?source=`; Open Graph; `robots: index`; JSON-LD (Organization/WebSite on `/`, Article + BreadcrumbList on guides, FAQPage on options and hedge guides). |
| Every other page | `src/frontend/src/routes/__root.tsx` | `<meta name="robots" content="noindex, nofollow">`. |
| `/robots.txt` | `routes/robots[.]txt.ts` → `lib/seo/crawler-files.ts` | Production host (`sapioai.ir`, from `X-Forwarded-Host` or `Host`) only; any other host gets `Disallow: /`. AI training and search crawlers allowed (OQ-441). |
| `/sitemap.xml` | same | Public pages, `lastmod` = build date. `/releases` not listed (OQ-443). |
| `/llms.txt`, `/llms-full.txt` | same | llmstxt.org index; full text of every guide (OQ-442). |

`/guide` reads the guide API during server rendering with a 3 s limit
(`lib/product-guide/read-within.server.ts`); past it the page is sent without the guide and the browser reads it as
before. `/llms-full.txt` uses the same read and, without it, links to `/guide`.

### Adding a public page

1. Add an entry to `PUBLIC_PAGES` in `lib/seo/public-pages.ts` (path, title, description ≤ 160 chars, kind).
2. In the route: `head: () => publicPageHead("/path")` (pass `{ faq }` if the page has a FAQ).
3. Run `npx vitest run src/lib/seo` and `npm run test:seo-ssr`.

The robots.txt test checks that no `Disallow` rule hides a public page (`/m` would hide `/market-guide`; the phone app
is `/m$` + `/m/`).

### Reverse proxy

Caddy passes the original `Host` and adds `X-Forwarded-Host`, so robots.txt sees `sapioai.ir`. A proxy that rewrites
both would make production answer `Disallow: /` — check `https://sapioai.ir/robots.txt` after any proxy change.

## Owner steps (need the owner's accounts)

### Google Search Console

1. Open <https://search.google.com/search-console>, «Add property» → **Domain** → `sapioai.ir`.
2. Google shows a `TXT` record (`google-site-verification=…`). In Cloudflare → DNS → Records → «Add record»: type
   `TXT`, name `@`, content = that value. Back in Search Console press «Verify» (can take a few minutes).
3. «Sitemaps» → enter `sitemap.xml` → «Submit».
4. «URL inspection» → `https://sapioai.ir/guide` → «Test live URL» → the rendered HTML must show the guide sections;
   then «Request indexing». Repeat for `/options-guide`, `/funds-guide`, `/hedge-guide`.
   The live test also proves Googlebot (US addresses) reaches the Iranian host.

### Bing Webmaster Tools (feeds ChatGPT search and Copilot)

1. Open <https://www.bing.com/webmasters>, sign in, «Import from Google Search Console» (fastest), or add the site and
   verify with the DNS `CNAME`/`TXT` it shows.
2. «Sitemaps» → submit `https://sapioai.ir/sitemap.xml`.

Claude, ChatGPT and Perplexity need no registration: they read robots.txt and llms.txt themselves. Indexing takes
days to weeks.
