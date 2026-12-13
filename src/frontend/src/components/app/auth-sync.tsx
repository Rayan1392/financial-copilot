import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { useEffect } from "react";
import { subscribeToAuthChanges } from "@/integrations/financial-copilot/auth";

/**
 * Drops what the previous session read when the session's identity changes (sign-in, sign-out, another account,
 * changed roles or permissions) and reloads the route data.
 *
 * A silent token refresh for the same identity does nothing (BUG-150): the access token lives 15 minutes and is
 * renewed shortly before it expires, and resetting on every renewal put the whole page back into its loading state
 * every ~14.5 minutes, which looked like a full page reload.
 *
 * `resetQueries`, not `clear`: `clear` destroys queries that are still fetching, and react-query cancels such a fetch
 * silently, so a mounted page waits for an answer that never comes (the guide stuck on «در حال دریافت راهنما…» when
 * the page opened in a new tab refreshed its token while the guide was loading, BUG-129). `resetQueries` also removes
 * every cached result, but keeps each query and refetches the ones on screen.
 */
export function AuthSync() {
  const router = useRouter();
  const qc = useQueryClient();
  useEffect(() => {
    return subscribeToAuthChanges(({ identityChanged }) => {
      if (!identityChanged) return;
      void qc.resetQueries();
      router.invalidate();
    });
  }, [router, qc]);

  return null;
}
