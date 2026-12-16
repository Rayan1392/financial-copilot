import { useServerFn } from "@tanstack/react-start";
import { useMemo, type ReactNode } from "react";
import { ScreenPageContext, type OpenScreenPage } from "@/components/app/screen-page-context";
import { openScreenPage } from "@/lib/chat.functions";

/** Feature 210: gives the filter answers of the viewer's own conversation their «X نماد بعدی». */
export function ScreenPageScopeProvider({
  threadId,
  children,
}: {
  threadId: string;
  children: ReactNode;
}) {
  const openPage = useServerFn(openScreenPage);
  const open = useMemo<OpenScreenPage>(
    () => (messageId, idempotencyKey) =>
      openPage({ data: { threadId, messageId, idempotencyKey } }),
    [openPage, threadId],
  );
  return <ScreenPageContext.Provider value={open}>{children}</ScreenPageContext.Provider>;
}
