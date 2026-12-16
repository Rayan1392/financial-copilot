import type { ComponentProps } from "react";
import { FollowSymbolButton } from "@/components/app/follow-symbol-button";
import { SymbolSnapshotCardView } from "@/components/app/symbol-snapshot-card-view";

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
          <FollowSymbolButton symbol={props.data.symbol} compact followed={followed} />
        ) : undefined
      }
    />
  );
}
