import * as TooltipPrimitive from "@radix-ui/react-tooltip";
import type { ReactElement } from "react";

/**
 * Hover and keyboard-focus hint for the icon-only header buttons. The trigger keeps its own aria-label
 * (the accessible name); the hint only shows the same words to sighted users. Radix opens it on hover
 * and on focus, closes it on Escape or pointer down, and flips it to stay inside the viewport.
 * Needs a `TooltipPrimitive.Provider` above it (ChatHeader provides one, so moving between icons is
 * instant after the first hint).
 */
export function HeaderHint({ label, children }: { label: string; children: ReactElement }) {
  return (
    <TooltipPrimitive.Root>
      <TooltipPrimitive.Trigger asChild>{children}</TooltipPrimitive.Trigger>
      <TooltipPrimitive.Portal>
        <TooltipPrimitive.Content
          side="bottom"
          sideOffset={8}
          collisionPadding={8}
          data-testid="header-hint"
          className="z-50 rounded-xl border border-hairline bg-popover px-3 py-1.5 text-xs font-semibold text-popover-foreground shadow-lg shadow-black/15 animate-in fade-in-0 zoom-in-95 slide-in-from-top-1 data-[state=closed]:animate-out data-[state=closed]:fade-out-0 data-[state=closed]:zoom-out-95 origin-(--radix-tooltip-content-transform-origin)"
        >
          {label}
          <TooltipPrimitive.Arrow width={12} height={6} className="fill-popover" />
        </TooltipPrimitive.Content>
      </TooltipPrimitive.Portal>
    </TooltipPrimitive.Root>
  );
}

export const HeaderHintProvider = TooltipPrimitive.Provider;
