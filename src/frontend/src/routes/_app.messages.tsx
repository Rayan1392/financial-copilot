import { createFileRoute, useNavigate } from "@tanstack/react-router";
import { MessageInbox } from "@/components/app/in-app-messages";

export const Route = createFileRoute("/_app/messages")({
  // Feature 192: `?new=1` (the /support page's «ثبت درخواست») opens the new-request dialog once.
  validateSearch: (search: Record<string, unknown>): { new?: 1 } =>
    search.new === 1 || search.new === "1" ? { new: 1 } : {},
  component: InboxPage,
});

function InboxPage() {
  const navigate = useNavigate();
  const search = Route.useSearch();
  return (
    <div className="mx-auto w-full max-w-3xl space-y-4 px-4 py-6">
      <h1 className="text-xl font-bold">پیام‌ها</h1>
      <MessageInbox
        startRequest={search.new === 1}
        onStartRequestHandled={() => void navigate({ to: "/messages", search: {}, replace: true })}
        onOpen={(conversationId) =>
          void navigate({ to: "/messages/$conversationId", params: { conversationId } })
        }
      />
    </div>
  );
}
