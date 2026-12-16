import { useEffect, useState } from "react";

function prefersReducedMotion(): boolean {
  return (
    typeof window !== "undefined" &&
    window.matchMedia?.("(prefers-reduced-motion: reduce)").matches === true
  );
}

/**
 * An index that steps through `count` items every `intervalMs` while not paused (Feature 213: the composer's
 * example). It stays at 0 for a single item and when the user prefers reduced motion; the timer is cleared on pause
 * and unmount.
 */
export function useRotatingIndex(count: number, intervalMs: number, paused: boolean): number {
  const [index, setIndex] = useState(0);
  useEffect(() => {
    if (paused || count < 2 || prefersReducedMotion()) return;
    const timer = window.setInterval(
      () => setIndex((current) => (current + 1) % count),
      intervalMs,
    );
    return () => window.clearInterval(timer);
  }, [count, intervalMs, paused]);
  return count === 0 ? 0 : index % count;
}
