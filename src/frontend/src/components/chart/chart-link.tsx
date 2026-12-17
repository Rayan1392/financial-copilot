import { useRouter } from "@tanstack/react-router";
import { CandlestickChart } from "lucide-react";
import { isMobilePath } from "@/lib/experience/path-map";
import { chartPath, useChartAvailable } from "@/lib/chart/use-chart-availability";
import { cn } from "@/lib/utils";

/**
 * Feature 215 C1 task 5: «نمودار X» opens the Sapio chart (no chat message, no credit). Shown only when the API says
 * the chart is open to this user. Passed into answer cards as a slot, so the card views stay free of server functions
 * (they are also drawn by the Telegram picture bundle).
 */
export function ChartLink({
  symbol,
  className,
  label,
}: {
  symbol: string;
  className?: string;
  label?: string;
}) {
  const available = useChartAvailable();
  const router = useRouter({ warn: false });
  if (!available || !symbol.trim()) return null;
  const mobile = typeof window !== "undefined" && isMobilePath(window.location.pathname);
  const href = chartPath(symbol, mobile);
  return (
    <a
      href={href}
      onClick={(event) => {
        if (
          !router ||
          event.defaultPrevented ||
          event.button !== 0 ||
          event.metaKey ||
          event.ctrlKey ||
          event.shiftKey
        )
          return;
        event.preventDefault();
        void router.navigate({ href });
      }}
      className={cn(
        "inline-flex h-8 shrink-0 items-center gap-1 rounded-full px-2.5 text-xs font-medium text-emerald ring-1 ring-emerald/30 hover:bg-emerald/10",
        className,
      )}
      data-testid="chart-link"
    >
      <CandlestickChart className="size-3.5" aria-hidden />
      {label ?? (
        <>
          نمودار <bdi>{symbol}</bdi>
        </>
      )}
    </a>
  );
}
