/** Chart colors shared by the monthly sales chart and the production and sales quantity chart. Their only owner. */

export type ChartTheme = "dark" | "light";

export type YearComparisonPalette = {
  currentYear: string;
  previousYear: string;
  average: string;
  foreground: string;
  mutedForeground: string;
  grid: string;
  surface: string;
  watermark: string;
  positive: string;
  negative: string;
};

/**
 * Brand palette (emerald and gold): the current year is strong emerald, the previous year a neutral gray, and the
 * 12-month average gold. A familiar "this year vs last year" convention that keeps the eye on the current year.
 */
export const yearComparisonPalettes: Record<ChartTheme, YearComparisonPalette> = {
  dark: {
    currentYear: "#34d399",
    previousYear: "#71717a",
    average: "#fbbf24",
    foreground: "#ffffff",
    mutedForeground: "#e4e4e7",
    grid: "rgba(255,255,255,0.22)",
    surface: "#24242a",
    watermark: "rgba(244,244,245,0.22)",
    positive: "#34d399",
    negative: "#fb7185",
  },
  light: {
    currentYear: "#047857",
    previousYear: "#a1a1aa",
    average: "#b45309",
    foreground: "#18181b",
    mutedForeground: "#3f3f46",
    grid: "rgba(63,63,70,0.28)",
    surface: "#fafafa",
    watermark: "rgba(39,39,42,0.18)",
    positive: "#047857",
    negative: "#be123c",
  },
};

/**
 * Production next to sales, where no bar stands for a year, so "green = this year" keeps one meaning. The pair passes
 * the color-blindness and contrast checks on both surfaces (change 077 «production-sales-quantity-chart»).
 */
export const productionSalesPalettes: Record<ChartTheme, { production: string; sales: string }> = {
  dark: { production: "#3b82f6", sales: "#d97706" },
  light: { production: "#2563eb", sales: "#b45309" },
};
