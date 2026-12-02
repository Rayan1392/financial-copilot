import { useLayoutEffect, useState, type RefObject } from "react";

/** Change 174 broker-style-terminal (D4): below this content width a row of a table becomes a card. */
export const CARD_WIDTH = 640;
/** Below this content width the terminal is the narrow layout: four tabs and the ticket in a bottom sheet. */
export const TERMINAL_WIDTH = 1024;

/**
 * The element's content width, followed while it changes. Null until it is laid out: a width of 0 (before layout, or in
 * a test without layout) is not a narrow screen, so nothing switches to cards on it. A hidden tab or part also reads 0;
 * it keeps the width it had, so going back to it shows the same layout without a flash of the other one.
 */
export function useWidth(ref: RefObject<HTMLElement | null>): number | null {
  const [width, setWidth] = useState<number | null>(null);
  useLayoutEffect(() => {
    const element = ref.current;
    if (!element) return;
    const read = () =>
      setWidth((current) => (element.clientWidth > 0 ? element.clientWidth : current));
    read();
    if (typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(read);
    observer.observe(element);
    return () => observer.disconnect();
  }, [ref]);
  return width;
}

/** True when the width is known and below `limit`. */
export const below = (width: number | null, limit: number) => width !== null && width < limit;
