import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import { buildFinancialCopilotApiUrl } from "@/integrations/financial-copilot/api-url";
import { safeInternalPath } from "@/lib/safe-redirect";

/**
 * Feature 200: Sapio inside Telegram as a Mini App. One adapter owns every `Telegram.WebApp` call; outside Telegram
 * nothing here runs and the Telegram script is never requested (telegram.org is filtered for many web users).
 */

/** The part of `window.Telegram.WebApp` Sapio uses (core.telegram.org/bots/webapps). */
export interface TelegramWebApp {
  initData: string;
  colorScheme?: "light" | "dark";
  version?: string;
  ready(): void;
  expand(): void;
  disableVerticalSwipes?: () => void;
  setHeaderColor?: (color: string) => void;
  setBackgroundColor?: (color: string) => void;
  openLink?: (url: string) => void;
  openTelegramLink?: (url: string) => void;
  isVersionAtLeast?: (version: string) => boolean;
  BackButton?: {
    show(): void;
    hide(): void;
    onClick(callback: () => void): void;
    offClick(callback: () => void): void;
  };
}

declare global {
  interface Window {
    Telegram?: { WebApp?: TelegramWebApp };
  }
}

export const TELEGRAM_SCRIPT_URL = "https://telegram.org/js/telegram-web-app.js";
const MINI_APP_FLAG_KEY = "sapio-telegram-mini-app";
const INIT_DATA_KEY = "sapio-telegram-init-data";
const LAUNCH_PARAMETER = "tgWebAppData";

/** The signed initData Telegram puts in the launch URL's hash (`#tgWebAppData=…&tgWebAppVersion=…`). */
export function readLaunchInitData(hash: string): string | null {
  const fragment = hash.startsWith("#") ? hash.slice(1) : hash;
  if (!fragment.includes(LAUNCH_PARAMETER)) return null;
  const value = new URLSearchParams(fragment).get(LAUNCH_PARAMETER);
  return value && value.length <= 4096 ? value : null;
}

function readSession(key: string): string | null {
  try {
    return window.sessionStorage.getItem(key);
  } catch {
    return null;
  }
}

function writeSession(key: string, value: string) {
  try {
    window.sessionStorage.setItem(key, value);
  } catch {
    // Storage unavailable: detection falls back to the live Telegram object.
  }
}

/**
 * Remembers a Telegram launch for this WebView. Called on every page load: the hash is present only on the first
 * page Telegram opens, so the flag and initData are kept in sessionStorage (one Mini App session).
 */
export function captureTelegramLaunch(location: Pick<Location, "hash">): boolean {
  if (typeof window === "undefined") return false;
  const initData = readLaunchInitData(location.hash);
  if (initData) {
    writeSession(MINI_APP_FLAG_KEY, "1");
    writeSession(INIT_DATA_KEY, initData);
  }
  return isTelegramMiniApp();
}

/** True only inside a Telegram Mini App. */
export function isTelegramMiniApp(): boolean {
  if (typeof window === "undefined") return false;
  return readSession(MINI_APP_FLAG_KEY) === "1" || Boolean(window.Telegram?.WebApp?.initData);
}

/** The freshest initData: the live Telegram object first, then the launch copy. */
export function currentInitData(): string | null {
  if (typeof window === "undefined") return null;
  return window.Telegram?.WebApp?.initData || readSession(INIT_DATA_KEY);
}

let scriptPromise: Promise<TelegramWebApp | null> | null = null;

/** Loads Telegram's script once, inside Telegram only; null after `timeoutMs` or on failure (sign-in still works). */
export function loadTelegramWebApp(timeoutMs = 4000): Promise<TelegramWebApp | null> {
  if (typeof window === "undefined" || !isTelegramMiniApp()) return Promise.resolve(null);
  if (window.Telegram?.WebApp) return Promise.resolve(window.Telegram.WebApp);
  scriptPromise ??= new Promise((resolve) => {
    const timer = window.setTimeout(() => resolve(window.Telegram?.WebApp ?? null), timeoutMs);
    const script = document.createElement("script");
    script.src = TELEGRAM_SCRIPT_URL;
    script.async = true;
    script.onload = () => {
      window.clearTimeout(timer);
      resolve(window.Telegram?.WebApp ?? null);
    };
    script.onerror = () => {
      window.clearTimeout(timer);
      resolve(null);
    };
    document.head.appendChild(script);
  });
  return scriptPromise;
}

/** `startapp` values Sapio accepts; anything else lands on the mobile home. Never a free-form path. */
const START_TARGETS: Record<string, string> = {
  chat: "/m",
  market: "/m/market",
  watchlist: "/m/watchlist",
  history: "/m/history",
  account: "/m/account",
  messages: "/m/account/messages",
  guide: "/guide",
};

export function startParameterTarget(startParameter: string | null | undefined): string {
  return (startParameter && START_TARGETS[startParameter]) || "/m";
}

/** Where `/tg` goes once signed in: an allow-listed internal redirect first, then the start parameter. */
export function miniAppDestination(
  redirect: string | null | undefined,
  startParameter: string | null | undefined,
): string {
  const internal = safeInternalPath(redirect, "");
  if (internal === "/m" || internal.startsWith("/m/")) return internal;
  return startParameterTarget(startParameter);
}

/** How an outbound link must open inside Telegram: `t.me` stays in Telegram, other sites open the browser. */
export function externalLinkKind(
  href: string,
  currentOrigin: string,
): "telegram" | "browser" | null {
  let url: URL;
  try {
    url = new URL(href, currentOrigin);
  } catch {
    return null;
  }
  if (url.protocol !== "https:" && url.protocol !== "http:") return null;
  if (url.origin === currentOrigin) return null;
  return url.hostname === "t.me" || url.hostname === "telegram.me" ? "telegram" : "browser";
}

/** Opens an outbound link the Telegram way; falls back to a new window when the method is missing. */
export function openOutboundLink(
  webApp: Pick<TelegramWebApp, "openLink" | "openTelegramLink"> | null,
  href: string,
  kind: "telegram" | "browser",
) {
  if (kind === "telegram" && webApp?.openTelegramLink) webApp.openTelegramLink(href);
  else if (webApp?.openLink) webApp.openLink(href);
  else window.open(href, "_blank", "noopener,noreferrer");
}

/** React state for "running inside Telegram", false on the server and first render (no hydration mismatch). */
export function useIsTelegramMiniApp(): boolean {
  const [inside, setInside] = useState(false);
  useEffect(() => setInside(captureTelegramLaunch(window.location)), []);
  return inside;
}

/** Whether Mini App sign-in is switched on; false when the server is older or unreachable. */
export async function getTelegramMiniAppEnabled(): Promise<boolean> {
  try {
    const url = buildFinancialCopilotApiUrl(
      "/api/auth/v1/telegram-mini-app/status",
      import.meta.env.VITE_FINANCIAL_COPILOT_API_BASE_URL,
    );
    const response = await fetch(url, { cache: "no-store" });
    if (!response.ok) return false;
    const body = (await response.json()) as { enabled?: unknown };
    return body.enabled === true;
  } catch {
    return false;
  }
}

/** Mini App hints on web pages appear only once the owner has switched Mini App sign-in on. */
export function useTelegramMiniAppEnabled(): boolean {
  const query = useQuery({
    queryKey: ["telegram-mini-app-status"],
    queryFn: getTelegramMiniAppEnabled,
    staleTime: 10 * 60 * 1000,
    retry: false,
  });
  return query.data === true;
}
