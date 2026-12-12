import { createFileRoute } from "@tanstack/react-router";
import { MessengerMiniAppEntry } from "@/components/app/messenger-mini-app-entry";
import { NOINDEX_ROBOTS } from "@/lib/seo/head";

/**
 * Feature 200: the Telegram Mini App's entry (BotFather URL `https://sapioai.ir/tg`). The screens are shared with the
 * Bale entry `/bale` (Feature 202). Never indexed.
 */
export const Route = createFileRoute("/tg")({
  validateSearch: (search: Record<string, unknown>): { redirect?: string; link?: "1" } => ({
    redirect: typeof search.redirect === "string" ? search.redirect : undefined,
    link: search.link === "1" ? "1" : undefined,
  }),
  head: () => ({
    meta: [
      { title: "ساپیو در تلگرام" },
      { name: "robots", content: NOINDEX_ROBOTS },
      { name: "referrer", content: "no-referrer" },
    ],
  }),
  component: TelegramMiniAppEntry,
});

function TelegramMiniAppEntry() {
  const { redirect, link } = Route.useSearch();
  return <MessengerMiniAppEntry messenger="telegram" redirect={redirect} link={link} />;
}
