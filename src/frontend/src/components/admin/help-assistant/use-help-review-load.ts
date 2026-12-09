import { useEffect, useRef, useState } from "react";
import { showError } from "@/components/admin/admin-errors";

/** Loads one admin read; a newer call wins and an unmounted or replaced call is aborted. */
export function useHelpReviewLoad<T>(
  load: (signal: AbortSignal) => Promise<T>,
  deps: readonly unknown[],
) {
  const [data, setData] = useState<T | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const requestId = useRef(0);

  useEffect(() => {
    const id = ++requestId.current;
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    load(controller.signal)
      .then((next) => {
        if (id === requestId.current) setData(next);
      })
      .catch((reason: unknown) => {
        if (id === requestId.current && !controller.signal.aborted) setError(showError(reason));
      })
      .finally(() => {
        if (id === requestId.current) setLoading(false);
      });
    return () => controller.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, deps);

  return { data, loading, error };
}
