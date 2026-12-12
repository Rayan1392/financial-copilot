import { useQuery } from "@tanstack/react-query";
import { useSyncExternalStore } from "react";
import {
  getStoredAuthenticatedUser,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import { helpAssistantApi } from "@/integrations/financial-copilot/help-assistant";

const serverScope = () => null;
const getScope = () => {
  const user = getStoredAuthenticatedUser();
  return user?.tenantId && user.userId ? `${user.tenantId}:${user.userId}` : null;
};

/** The signed-in user's scope (tenant:user), or null for a guest; the helper's history is kept per scope. */
export function useHelpScope() {
  return useSyncExternalStore(subscribeToAuthChanges, getScope, serverScope);
}

export const HELP_STATUS_KEY = "help-assistant-status";
const NO_STARTERS: string[] = [];

/** Feature 194 FR-11: whether the helper is on, and the user's remaining free questions today. */
export function useHelpAssistantStatus() {
  const scope = useHelpScope();
  const query = useQuery({
    queryKey: [HELP_STATUS_KEY, scope],
    queryFn: ({ signal }) => helpAssistantApi.status(signal),
    staleTime: 5 * 60_000,
    retry: false,
    refetchOnWindowFocus: false,
  });
  return {
    scope,
    enabled: query.data?.enabled === true,
    remainingToday: query.data?.remainingToday ?? 0,
    /** Sample questions owned by the server, which answers them with fixed texts. */
    starters: query.data?.starters ?? NO_STARTERS,
  };
}

/** Feature 203: whether the helper can be opened for this user (on, and signed in). */
export function useHelpAssistantAvailable(): boolean {
  const { scope, enabled } = useHelpAssistantStatus();
  return enabled && !!scope;
}
