import { useEffect, useState } from "react";
import {
  captureTelegramLaunch,
  isTelegramMiniApp,
} from "@/lib/telegram-mini-app/telegram-mini-app";
import { BALE_ENTRY_PATH, isBaleMiniApp } from "@/lib/messenger-mini-app/bale-mini-app";

/** Feature 202: the messenger whose Mini App is showing Sapio, if any. */
export type MiniAppMessenger = "telegram" | "bale";

export function currentMiniAppMessenger(): MiniAppMessenger | null {
  if (typeof window === "undefined") return null;
  if (isTelegramMiniApp()) return "telegram";
  if (isBaleMiniApp()) return "bale";
  return null;
}

/** True inside the Telegram or the Bale Mini App (purchase links hidden, no install prompt). */
export function isMessengerMiniApp(): boolean {
  return currentMiniAppMessenger() !== null;
}

/** The entry page that signs a Mini App user in again: `/tg` or `/bale`. */
export function miniAppEntryPath(messenger: MiniAppMessenger): "/tg" | typeof BALE_ENTRY_PATH {
  return messenger === "bale" ? BALE_ENTRY_PATH : "/tg";
}

/** React state for "running inside a messenger Mini App", false on the server and first render. */
export function useIsMessengerMiniApp(): boolean {
  const [inside, setInside] = useState(false);
  useEffect(() => {
    captureTelegramLaunch(window.location);
    setInside(isMessengerMiniApp());
  }, []);
  return inside;
}
