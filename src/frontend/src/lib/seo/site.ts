/*
 * Feature 193: the public address of the site and the build date, the one owner of both for canonical URLs, the
 * sitemap, JSON-LD and the crawler text files. A develop build sets VITE_PUBLIC_SITE_ORIGIN to its own address.
 */

const DEFAULT_SITE_ORIGIN = "https://sapioai.ir";

function normalizeOrigin(value: string | undefined): string {
  const trimmed = value?.trim();
  if (!trimmed) return DEFAULT_SITE_ORIGIN;
  try {
    return new URL(trimmed).origin;
  } catch {
    return DEFAULT_SITE_ORIGIN;
  }
}

export const SITE_ORIGIN = normalizeOrigin(import.meta.env.VITE_PUBLIC_SITE_ORIGIN);

/** The production host: only it invites crawlers (robots.txt answers `Disallow: /` everywhere else). */
export const PRODUCTION_HOST = new URL(DEFAULT_SITE_ORIGIN).hostname;

export const SITE_NAME = "ساپیو";

/** `YYYY-MM-DD` of the build; stands in for "last modified" of the static guides. */
export const BUILD_DATE: string =
  import.meta.env.VITE_APP_BUILD_DATE ?? new Date().toISOString().slice(0, 10);

/** The absolute address of a site path, always without query string or hash. */
export function absoluteUrl(path: string): string {
  const clean = path.split(/[?#]/, 1)[0] || "/";
  return new URL(clean, `${SITE_ORIGIN}/`).toString();
}
