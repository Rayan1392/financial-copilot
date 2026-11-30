import { AlertTriangle, CircleHelp } from "lucide-react";
import { Popover, PopoverContent, PopoverTrigger } from "@/components/ui/popover";
import {
  figureValue,
  optionFigureReason,
  optionFlagText,
  type OptionFigure,
} from "@/lib/chat/option-analytics";
import { cn } from "@/lib/utils";

/*
 * Pieces shared by the option analytics cards (Features 170–172): the data-quality flag list, a figure with the reason
 * the server gave when it left the figure out, and term help. They lay out what the server sent and decide nothing.
 */

/** Data-quality flags as text with an icon (never colour alone). */
export function Flags({ flags, className }: { flags: string[]; className?: string }) {
  if (flags.length === 0) return null;
  return (
    <ul
      role="status"
      aria-label="هشدارهای داده"
      data-testid="option-analytics-flags"
      className={cn(
        "mt-3 space-y-1 rounded-lg border border-border bg-muted/40 px-3 py-2 text-xs leading-6 text-foreground",
        className,
      )}
    >
      {flags.map((flag) => (
        <li key={flag} data-flag={flag} className="flex items-start gap-1.5">
          <AlertTriangle
            aria-hidden="true"
            className="mt-1 size-3.5 shrink-0 text-muted-foreground"
          />
          <span>{optionFlagText(flag)}</span>
        </li>
      ))}
    </ul>
  );
}

/** A figure with its value, or «—» and the reason the server gave. */
export function FigureText({
  figure,
  format,
}: {
  figure: OptionFigure | null | undefined;
  format: (value: number) => string;
}) {
  const value = figureValue(figure);
  if (value !== null) return <>{format(value)}</>;
  const reason = optionFigureReason(figure);
  return (
    <span>
      —
      {reason && (
        <span
          data-testid="figure-reason"
          className="block text-[11px] font-normal leading-5 text-muted-foreground"
        >
          {reason}
        </span>
      )}
    </span>
  );
}

/**
 * Term help: a small button that opens a popover on tap, click, Enter or Space. `touch` keeps a 44px target for phone
 * widths (negative margins keep the line height); `compact` is for table headers, which exist only on wide cards.
 */
export function TermHelp({
  term,
  help,
  buttonLabel,
  size = "touch",
}: {
  term: string;
  help: string;
  buttonLabel: string;
  size?: "touch" | "compact";
}) {
  return (
    <Popover>
      <PopoverTrigger asChild>
        <button
          type="button"
          aria-label={buttonLabel}
          data-testid="term-help"
          className={cn(
            "inline-flex shrink-0 items-center justify-center rounded-full align-middle text-muted-foreground transition-colors hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
            size === "touch" ? "-my-3 size-11" : "-my-1 size-6",
          )}
        >
          <CircleHelp aria-hidden="true" className="size-3.5" />
        </button>
      </PopoverTrigger>
      <PopoverContent
        side="top"
        collisionPadding={12}
        className="w-64 max-w-[calc(100vw-1.5rem)] p-3 text-xs leading-6"
      >
        <p className="font-medium text-popover-foreground">{term}</p>
        <p className="mt-0.5 text-popover-foreground/80">{help}</p>
      </PopoverContent>
    </Popover>
  );
}
