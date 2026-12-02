import { useEffect, useState } from "react";
import { useSidebarPreferences } from "./use-sidebar-preferences";

/**
 * The two side columns of the application shell. On a route with the terminal layout (Change 174 broker-style-terminal,
 * OQ-268) the market column is hidden and the history column is a rail. Opening it there lasts until that route is
 * left; the saved preferences are neither changed nor written by it.
 */
export function useAppColumns(terminal: boolean) {
  const saved = useSidebarPreferences();
  const [historyOpenHere, setHistoryOpenHere] = useState(false);

  useEffect(() => {
    if (!terminal) setHistoryOpenHere(false);
  }, [terminal]);

  if (!terminal)
    return {
      historyCollapsed: saved.historyCollapsed,
      toggleHistory: saved.toggleHistory,
      showMarket: true,
      marketCollapsed: saved.marketCollapsed,
      toggleMarket: saved.toggleMarket,
    };
  return {
    historyCollapsed: !historyOpenHere,
    toggleHistory: () => setHistoryOpenHere((open) => !open),
    showMarket: false,
    marketCollapsed: true,
    toggleMarket: () => {},
  };
}
