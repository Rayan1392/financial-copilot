import { useLocation, useRouter } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { adoptThemeIfUnset, THEME_COLORS } from "@/lib/theme";
import {
  captureTelegramLaunch,
  externalLinkKind,
  loadTelegramWebApp,
  openOutboundLink,
  type TelegramWebApp,
} from "@/lib/telegram-mini-app/telegram-mini-app";

/** Pages where Telegram's back button stays hidden: leaving them means closing the Mini App. */
const ROOT_PATHS = new Set(["/m", "/m/", "/tg"]);

/**
 * Feature 200: Telegram chrome for the Mini App (ready, full height, theme, header colour, back button, outbound
 * links). Renders nothing and does nothing outside Telegram.
 */
export function TelegramMiniAppBridge() {
  const router = useRouter();
  const location = useLocation();
  const [webApp, setWebApp] = useState<TelegramWebApp | null>(null);

  useEffect(() => {
    if (!captureTelegramLaunch(window.location)) return;
    document.documentElement.classList.add("tg-mini-app");
    let active = true;
    void loadTelegramWebApp().then((loaded) => {
      if (!active || !loaded) return;
      loaded.ready();
      loaded.expand();
      loaded.disableVerticalSwipes?.();
      const theme = adoptThemeIfUnset(loaded.colorScheme === "light" ? "light" : "dark");
      loaded.setHeaderColor?.(THEME_COLORS[theme]);
      loaded.setBackgroundColor?.(THEME_COLORS[theme]);
      setWebApp(loaded);
    });
    return () => {
      active = false;
    };
  }, []);

  // Outbound links: inside Telegram a plain target=_blank is unreliable, so t.me opens in Telegram and other sites
  // in the browser, keeping the Mini App open.
  useEffect(() => {
    if (!document.documentElement.classList.contains("tg-mini-app")) return;
    const onClick = (event: MouseEvent) => {
      if (event.defaultPrevented || event.button !== 0) return;
      const anchor = (event.target as Element | null)?.closest?.("a[href]");
      if (!(anchor instanceof HTMLAnchorElement)) return;
      const kind = externalLinkKind(anchor.href, window.location.origin);
      if (!kind) return;
      event.preventDefault();
      openOutboundLink(webApp, anchor.href, kind);
    };
    document.addEventListener("click", onClick, true);
    return () => document.removeEventListener("click", onClick, true);
  }, [webApp]);

  useEffect(() => {
    const backButton = webApp?.BackButton;
    if (!backButton) return;
    if (ROOT_PATHS.has(location.pathname)) {
      backButton.hide();
      return;
    }
    const goBack = () => router.history.back();
    backButton.show();
    backButton.onClick(goBack);
    return () => backButton.offClick(goBack);
  }, [webApp, location.pathname, router]);

  return null;
}
