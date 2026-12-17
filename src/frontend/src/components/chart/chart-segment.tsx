import { cn } from "@/lib/utils";

interface SegmentProps<T extends string> {
  label: string;
  value: T;
  options: { value: T; label: string }[];
  onChange: (value: T) => void;
  className?: string;
}

/** A compact segmented control (timeframe, price basis). */
export function ChartSegment<T extends string>({
  label,
  value,
  options,
  onChange,
  className,
}: SegmentProps<T>) {
  return (
    <div
      role="radiogroup"
      aria-label={label}
      className={cn("flex items-center rounded-lg bg-muted/60 p-0.5", className)}
    >
      {options.map((option) => (
        <button
          key={option.value}
          type="button"
          role="radio"
          aria-checked={option.value === value}
          onClick={() => onChange(option.value)}
          className={cn(
            "h-8 rounded-md px-2.5 text-sm whitespace-nowrap transition-colors",
            option.value === value
              ? "bg-background font-bold text-primary shadow-sm"
              : "text-muted-foreground hover:text-foreground",
          )}
        >
          {option.label}
        </button>
      ))}
    </div>
  );
}
