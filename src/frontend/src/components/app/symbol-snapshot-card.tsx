import type { ComponentProps } from "react";
import { FollowSymbolButton } from "@/components/app/follow-symbol-button";
import { SymbolSnapshotCardView } from "@/components/app/symbol-snapshot-card-view";
import { ChartLink } from "@/components/chart/chart-link";

/**
 * The chat's symbol-only card with its follow button. The share/Telegram picture uses {@link SymbolSnapshotCardView}
 * directly: the follow button calls the API, and the Telegram picture bundle must not import server functions.
 */
export function SymbolSnapshotCard({
  followed = false,
  showFollow = true,
  ...props
}: Omit<ComponentProps<typeof SymbolSnapshotCardView>, "follow"> & {
  followed?: boolean;
  /** False in the read-only admin view (Feature 164). */
  showFollow?: boolean;
}) {
  return (
    <SymbolSnapshotCardView
      {...props}
      follow={
        showFollow ? (
          <div className="flex shrink-0 items-center gap-1.5">
            {/* Feature 215: «نمودار X» opens the Sapio chart. */}
            <ChartLink symbol={props.data.symbol} label="نمودار" />
            <FollowSymbolButton symbol={props.data.symbol} compact followed={followed} />
          </div>
        ) : undefined
      }
    />
  );
}
