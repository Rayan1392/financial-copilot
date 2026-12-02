import { useMatches } from "@tanstack/react-router";

/**
 * Change 174 broker-style-terminal: a route asks for the wide layout of the application shell through its static data,
 * so the shell needs no import of the page (and the page none of the shell or of chat code).
 */
export type RouteLayout = "terminal";

declare module "@tanstack/react-router" {
  interface StaticDataRouteOption {
    /** `terminal`: the market column is hidden and the history column is a rail while this route is open (OQ-268). */
    layout?: RouteLayout;
  }
}

/** True while a route of the current match asks for the terminal layout. */
export function useTerminalLayout(): boolean {
  return useMatches({
    select: (matches) => matches.some((match) => match.staticData?.layout === "terminal"),
  });
}
