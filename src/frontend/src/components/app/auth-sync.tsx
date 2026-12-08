import { useQueryClient } from "@tanstack/react-query";
import { useRouter } from "@tanstack/react-router";
import { useEffect } from "react";
import { subscribeToAuthChanges } from "@/integrations/financial-copilot/auth";

/**
 * Drops what the previous session read when the session changes (sign-in, sign-out, token refresh) and reloads the
 * route data.
 *
 * `resetQueries`, not `clear`: `clear` destroys queries that are still fetching, and react-query cancels such a fetch
 * silently, so a mounted page waits for an answer that never comes (the guide stuck on «در حال دریافت راهنما…» when
 * the page opened in a new tab refreshed its token while the guide was loading). `resetQueries` also removes every
 * cached result, but keeps each query and refetches the ones on screen.
 */
export function AuthSync() {
  const router = useRouter();
  const qc = useQueryClient();
  useEffect(() => {
    return subscribeToAuthChanges(() => {
      void qc.resetQueries();
      router.invalidate();
    });
  }, [router, qc]);

  return null;
}
