/**
 * Feature 215 C1: chart colours read from the page's CSS variables, so the chart follows Sapio's light/dark theme.
 * Canvas colours are resolved to rgb() through a 1×1 canvas, because older WebViews (Telegram/Bale on Android) cannot
 * parse the oklch() values the stylesheet uses.
 */
export interface ChartTheme {
  dark: boolean;
  background: string;
  text: string;
  muted: string;
  grid: string;
  border: string;
  up: string;
  down: string;
  accent: string;
  fontFamily: string;
}

const FALLBACK: Record<"dark" | "light", ChartTheme> = {
  dark: {
    dark: true,
    background: "rgb(9, 9, 11)",
    text: "rgb(232, 232, 236)",
    muted: "rgb(146, 147, 156)",
    grid: "rgba(255, 255, 255, 0.05)",
    border: "rgba(255, 255, 255, 0.08)",
    up: "rgb(38, 166, 120)",
    down: "rgb(229, 72, 77)",
    accent: "rgb(52, 199, 140)",
    fontFamily: "Tahoma, sans-serif",
  },
  light: {
    dark: false,
    background: "rgb(247, 247, 249)",
    text: "rgb(36, 37, 44)",
    muted: "rgb(98, 99, 110)",
    grid: "rgba(0, 0, 0, 0.05)",
    border: "rgba(0, 0, 0, 0.12)",
    up: "rgb(19, 144, 106)",
    down: "rgb(214, 54, 63)",
    accent: "rgb(19, 144, 106)",
    fontFamily: "Tahoma, sans-serif",
  },
};

function resolver(): (value: string) => string | null {
  const canvas = document.createElement("canvas");
  canvas.width = canvas.height = 1;
  const ctx = canvas.getContext("2d", { willReadFrequently: true });
  return (value) => {
    if (!ctx || !value) return null;
    ctx.clearRect(0, 0, 1, 1);
    ctx.fillStyle = "#000";
    ctx.fillStyle = value;
    ctx.fillRect(0, 0, 1, 1);
    const [r, g, b, a] = ctx.getImageData(0, 0, 1, 1).data;
    return a === 255 ? `rgb(${r}, ${g}, ${b})` : `rgba(${r}, ${g}, ${b}, ${(a / 255).toFixed(3)})`;
  };
}

export function readChartTheme(root: HTMLElement = document.documentElement): ChartTheme {
  const dark = !root.classList.contains("light");
  const base = FALLBACK[dark ? "dark" : "light"];
  if (typeof window === "undefined" || typeof document === "undefined") return base;
  const style = getComputedStyle(root);
  const resolve = resolver();
  const pick = (name: string, fallback: string) =>
    resolve(style.getPropertyValue(name).trim()) ?? fallback;
  const font = style.getPropertyValue("--font-dastkhat-fanum").trim();
  return {
    ...base,
    background: pick("--background", base.background),
    text: pick("--foreground", base.text),
    muted: pick("--muted-foreground", base.muted),
    border: pick("--border", base.border),
    accent: pick("--primary", base.accent),
    fontFamily: font || base.fontFamily,
  };
}

/** Calls `onChange` when the page switches between light and dark. */
export function watchTheme(onChange: (theme: ChartTheme) => void): () => void {
  const root = document.documentElement;
  let dark = !root.classList.contains("light");
  const observer = new MutationObserver(() => {
    const now = !root.classList.contains("light");
    if (now === dark) return;
    dark = now;
    onChange(readChartTheme(root));
  });
  observer.observe(root, { attributes: true, attributeFilter: ["class"] });
  return () => observer.disconnect();
}
