/** Sapio light/dark theme state, shared by the theme toggle and the Telegram Mini App bridge. */
export type Theme = "dark" | "light";

export const themeStorageKey = "financial-copilot-theme";

/** Browser UI colors matching `--background` in each theme (the dark one is also in the PWA manifest). */
export const THEME_COLORS: Record<Theme, string> = { dark: "#09090b", light: "#f7f7f9" };

export function storedTheme(): Theme {
  if (typeof window === "undefined") return "dark";
  try {
    return window.localStorage.getItem(themeStorageKey) === "light" ? "light" : "dark";
  } catch {
    return "dark";
  }
}

export function applyTheme(theme: Theme) {
  const root = document.documentElement;
  root.classList.toggle("light", theme === "light");
  root.classList.toggle("dark", theme === "dark");
  root.style.colorScheme = theme;
  document.querySelector('meta[name="theme-color"]')?.setAttribute("content", THEME_COLORS[theme]);
}

/**
 * Feature 200: inside Telegram, a user who never picked a theme in Sapio gets Telegram's scheme. A stored choice wins.
 * Returns the theme now in effect.
 */
export function adoptThemeIfUnset(theme: Theme): Theme {
  try {
    const stored = window.localStorage.getItem(themeStorageKey);
    if (stored === "light" || stored === "dark") return stored;
    window.localStorage.setItem(themeStorageKey, theme);
  } catch {
    // Storage unavailable: apply for this page view only.
  }
  applyTheme(theme);
  return theme;
}
