import { createFileRoute, redirect } from "@tanstack/react-router";

/**
 * Feature 202: the old «اتصال تلگرام» page is now the Telegram card on «اتصال به پیام‌رسان‌ها». Old links, bot
 * messages and bookmarks still land here and move on.
 */
export const Route = createFileRoute("/_app/telegram-link")({
  beforeLoad: () => {
    throw redirect({ to: "/messengers", hash: "telegram", replace: true });
  },
});
