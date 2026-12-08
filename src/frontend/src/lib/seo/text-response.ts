/** Feature 193: the HTTP side of the crawler files — content type and an hour of shared caching. */
export const CRAWLER_FILE_CACHE_CONTROL = "public, max-age=3600";

export function textResponse(body: string, contentType: string): Response {
  return new Response(body, {
    status: 200,
    headers: {
      "Content-Type": contentType,
      "Cache-Control": CRAWLER_FILE_CACHE_CONTROL,
      "X-Content-Type-Options": "nosniff",
    },
  });
}

/** The host the visitor asked for: the reverse proxy's forwarded host first, then the request address. */
export function requestHost(request: Request): string {
  const forwarded = request.headers.get("x-forwarded-host")?.split(",")[0]?.trim();
  if (forwarded) return forwarded;
  const host = request.headers.get("host");
  if (host) return host;
  return new URL(request.url).host;
}
