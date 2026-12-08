import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { MessageInbox } from "@/components/app/in-app-messages";
import { MobileScreen } from "@/components/mobile/mobile-screen";

export const Route = createFileRoute("/m/account/messages")({
  // Feature 192: `?new=1` (the /support page's «ثبت درخواست») opens the new-request dialog once.
  validateSearch: (search: Record<string, unknown>): { new?: 1 } =>
    search.new === 1 || search.new === "1" ? { new: 1 } : {},
  component: InboxPage,
});

function InboxPage() {
  const navigate = useNavigate();
  const search = Route.useSearch();
  return (
    <MobileScreen title="پیام‌ها" backFallback="/m/account" showTabBar={false} hideNewChat>
      <div className="px-4 py-5">
        <MessageInbox
          startRequest={search.new === 1}
          onStartRequestHandled={() =>
            void navigate({ to: "/m/account/messages", search: {}, replace: true })
          }
          onOpen={(conversationId) =>
            void navigate({ to: "/m/account/messages/$conversationId", params: { conversationId } })
          }
        />
      </div>
    </MobileScreen>
  );
}
