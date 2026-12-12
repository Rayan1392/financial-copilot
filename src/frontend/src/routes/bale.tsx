import { createFileRoute } from "@tanstack/react-router";
import { MessengerMiniAppEntry } from "@/components/app/messenger-mini-app-entry";
import { NOINDEX_ROBOTS } from "@/lib/seo/head";

/**
 * Feature 202: the Bale Mini App's entry (Bale @botfather URL `https://sapioai.ir/bale`), sharing the `/tg` screens.
 * Signs in with Bale's signed initData. Never indexed.
 */
export const Route = createFileRoute("/bale")({
  validateSearch: (search: Record<string, unknown>): { redirect?: string; link?: "1" } => ({
    redirect: typeof search.redirect === "string" ? search.redirect : undefined,
    link: search.link === "1" ? "1" : undefined,
  }),
  head: () => ({
    meta: [
      { title: "ساپیو در بله" },
      { name: "robots", content: NOINDEX_ROBOTS },
      { name: "referrer", content: "no-referrer" },
    ],
  }),
  component: BaleMiniAppEntry,
});

function BaleMiniAppEntry() {
  const { redirect, link } = Route.useSearch();
  return <MessengerMiniAppEntry messenger="bale" redirect={redirect} link={link} />;
}
