import { cn } from "@/lib/utils";

/**
 * Feature 213: a 96×32 line of the last sessions (no axes). Decorative: the change line next to it carries the same
 * information as text, so it is hidden from assistive technology. Fewer than two points draw nothing.
 */
export function Sparkline({
  values,
  width = 96,
  height = 32,
  className,
}: {
  values: readonly number[] | null | undefined;
  width?: number;
  height?: number;
  className?: string;
}) {
  const points = (values ?? []).filter((value) => Number.isFinite(value));
  if (points.length < 2) return null;
  const min = Math.min(...points);
  const max = Math.max(...points);
  const span = max - min || 1;
  // As in the approved mockup: the line spans the full width, with a soft area under it and a dot on today.
  const inset = 3;
  const xs = points.map((_, index) => (index / (points.length - 1)) * width);
  const ys = points.map((value) => height - inset - ((value - min) / span) * (height - inset * 2));
  const line = xs
    .map((x, index) => `${index === 0 ? "M" : "L"}${x.toFixed(1)},${ys[index].toFixed(1)}`)
    .join(" ");
  const area = `${line} L${width},${height} L0,${height} Z`;
  const rising = points[points.length - 1] >= points[0];
  return (
    <svg
      data-testid="sparkline"
      aria-hidden="true"
      focusable="false"
      width={width}
      height={height}
      viewBox={`0 0 ${width} ${height}`}
      style={{ direction: "ltr" }}
      className={cn("shrink-0", rising ? "text-market-up" : "text-market-down", className)}
    >
      <path
        data-part="area"
        d={area}
        className={rising ? "fill-market-up-soft" : "fill-market-down-soft"}
      />
      <path
        data-part="line"
        d={line}
        fill="none"
        stroke="currentColor"
        strokeWidth={1.6}
        strokeLinejoin="round"
        strokeLinecap="round"
      />
      <circle cx={xs[xs.length - 1]} cy={ys[ys.length - 1]} r={2.5} fill="currentColor" />
    </svg>
  );
}
