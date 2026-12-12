import { useQuery } from "@tanstack/react-query";
import { buildFinancialCopilotApiUrl } from "@/integrations/financial-copilot/api-url";

/**
 * Feature 202: Sapio inside Bale as a Mini App (docs.bale.ai/miniapp). One adapter owns every `Bale.WebApp` call.
 * Bale's script is requested only on the `/bale` entry or once a Bale launch was seen in this WebView, so ordinary web
 * visitors never load it. A launch counts only when Bale hands over signed initData.
 */

/** The part of `window.Bale.WebApp` Sapio uses. Optional members differ between Bale versions. */
export interface BaleWebApp {
  initData?: string;
  colorScheme?: "light" | "dark";
  version?: string;
  /** A flag or a function, depending on the Bale version; false = this Bale client cannot run Mini Apps fully. */
  isMiniAppSupported?: boolean | (() => boolean);
  ready?: () => void;
  expand?: () => void;
  close?: () => void;
  openLink?: (url: string) => void;
  BackButton?: {
    show(): void;
    hide(): void;
    onClick(callback: () => void): void;
    offClick(callback: () => void): void;
  };
}

declare global {
  interface Window {
    Bale?: { WebApp?: BaleWebApp };
  }
}

export const BALE_SCRIPT_URL = "https://tapi.bale.ai/miniapp.js";
export const BALE_BOT_URL = "https://ble.ir/SapioBot";
export const BALE_ENTRY_PATH = "/bale";
const MINI_APP_FLAG_KEY = "sapio-bale-mini-app";
const INIT_DATA_KEY = "sapio-bale-init-data";
const MAX_INIT_DATA_LENGTH = 4096;
/** Bale's launch fragment, if a Bale version passes it like Telegram does (`#tgWebAppData=…`). */
const LAUNCH_PARAMETERS = ["tgWebAppData", "baleWebAppData"];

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
    // Storage unavailable: detection falls back to the live Bale object.
  }
}

/** Signed initData from a launch fragment, when Bale passes one. */
export function readBaleLaunchInitData(hash: string): string | null {
  const fragment = hash.startsWith("#") ? hash.slice(1) : hash;
  if (!fragment) return null;
  const parameters = new URLSearchParams(fragment);
  for (const name of LAUNCH_PARAMETERS) {
    const value = parameters.get(name);
    if (value && value.length <= MAX_INIT_DATA_LENGTH) return value;
  }
  return null;
}

/** Remembers signed Bale initData for this WebView (one Mini App session). Empty or oversized data is ignored. */
export function rememberBaleLaunch(initData: string | null | undefined): boolean {
  if (typeof window === "undefined" || !initData || initData.length > MAX_INIT_DATA_LENGTH)
    return isBaleMiniApp();
  writeSession(MINI_APP_FLAG_KEY, "1");
  writeSession(INIT_DATA_KEY, initData);
  return true;
}

/** True only inside a Bale Mini App that handed over signed data. */
export function isBaleMiniApp(): boolean {
  if (typeof window === "undefined") return false;
  return readSession(MINI_APP_FLAG_KEY) === "1" || Boolean(window.Bale?.WebApp?.initData);
}

/** The freshest initData: the live Bale object first, then the launch copy. */
export function currentBaleInitData(): string | null {
  if (typeof window === "undefined") return null;
  return window.Bale?.WebApp?.initData || readSession(INIT_DATA_KEY);
}

/** False only when Bale says this client cannot run Mini Apps (then the user should update Bale). */
export function baleClientSupported(webApp: BaleWebApp | null): boolean {
  const flag = webApp?.isMiniAppSupported;
  if (typeof flag === "function") {
    try {
      return flag.call(webApp) !== false;
    } catch {
      return true;
    }
  }
  return flag !== false;
}

let scriptPromise: Promise<BaleWebApp | null> | null = null;

/**
 * Loads Bale's script once; null after `timeoutMs` or on failure. Only on the `/bale` entry or after a Bale launch
 * (`force` is the entry's own call).
 */
export function loadBaleWebApp(
  options: { force?: boolean; timeoutMs?: number } = {},
): Promise<BaleWebApp | null> {
  const { force = false, timeoutMs = 4000 } = options;
  if (typeof window === "undefined" || (!force && !isBaleMiniApp())) return Promise.resolve(null);
  if (window.Bale?.WebApp) return Promise.resolve(window.Bale.WebApp);
  scriptPromise ??= new Promise((resolve) => {
    const timer = window.setTimeout(() => resolve(window.Bale?.WebApp ?? null), timeoutMs);
    const script = document.createElement("script");
    script.src = BALE_SCRIPT_URL;
    script.async = true;
    script.onload = () => {
      window.clearTimeout(timer);
      resolve(window.Bale?.WebApp ?? null);
    };
    script.onerror = () => {
      window.clearTimeout(timer);
      resolve(null);
    };
    document.head.appendChild(script);
  });
  return scriptPromise;
}

/** Test hook: forget the cached script promise. */
export function resetBaleScriptForTests() {
  scriptPromise = null;
}

/** Whether Bale Mini App sign-in is switched on; false when the server is older, off or unreachable. */
export async function getBaleMiniAppEnabled(): Promise<boolean> {
  try {
    const url = buildFinancialCopilotApiUrl(
      "/api/auth/v1/bale-mini-app/status",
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

/** Bale Mini App hints on web pages appear only once the owner has switched it on. */
export function useBaleMiniAppEnabled(): boolean {
  const query = useQuery({
    queryKey: ["bale-mini-app-status"],
    queryFn: getBaleMiniAppEnabled,
    staleTime: 10 * 60 * 1000,
    retry: false,
  });
  return query.data === true;
}
