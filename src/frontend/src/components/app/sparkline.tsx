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
  const pad = 2;
  const step = (width - pad * 2) / (points.length - 1);
  // Oldest on the left like every price chart, also in RTL.
  const coordinates = points.map((value, index) => {
    const x = pad + index * step;
    const y = pad + (1 - (value - min) / span) * (height - pad * 2);
    return `${x.toFixed(1)},${y.toFixed(1)}`;
  });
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
      <polyline
        points={coordinates.join(" ")}
        fill="none"
        stroke="currentColor"
        strokeWidth={1.5}
        strokeLinejoin="round"
        strokeLinecap="round"
      />
      <circle
        cx={coordinates[coordinates.length - 1].split(",")[0]}
        cy={coordinates[coordinates.length - 1].split(",")[1]}
        r={2}
        fill="currentColor"
      />
    </svg>
  );
}
