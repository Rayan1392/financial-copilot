import type { MarketIndexObservation } from "@/lib/market-view.functions";
import { formatNumber } from "@/lib/format/persian";
import { IndexChangeLine } from "@/components/app/market-summary-blocks";
import { Sparkline } from "@/components/app/sparkline";

/**
 * One named index (design §6): name, value in tabular figures, the change in points and percent with a direction
 * glyph (Feature 213), and the last sessions as a sparkline when stored.
 */
export function IndexCard({ index }: { index: MarketIndexObservation }) {
  return (
    <li className="min-w-0 rounded-2xl bg-surface p-3.5 ring-1 ring-hairline">
      <p className="truncate text-m-sub text-muted-foreground">{index.name || index.symbol}</p>
      <p className="mt-1 truncate text-m-hero font-bold tabular-nums font-fanum text-foreground">
        {index.value == null ? "–" : formatNumber(index.value)}
      </p>
      <div className="mt-1 flex flex-wrap items-end justify-between gap-x-2 gap-y-1">
        <IndexChangeLine index={index} className="min-w-0 text-m-sub font-semibold" />
        <Sparkline values={index.history} width={64} height={24} />
      </div>
    </li>
  );
}
