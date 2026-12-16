import {
  ChartLine,
  CircleHelp,
  FileText,
  Filter,
  Landmark,
  Layers,
  MessageSquare,
  Activity,
  type LucideIcon,
} from "lucide-react";
import type { ConversationKind } from "@/lib/chat.functions";

/** Feature 213 FR-21: one icon per conversation kind; conversations from before it get the plain chat icon. */
export const CONVERSATION_KIND_ICONS: Record<ConversationKind, LucideIcon> = {
  Symbol: ChartLine,
  Fund: Landmark,
  Screener: Filter,
  Statements: FileText,
  Options: Layers,
  Market: Activity,
  Help: CircleHelp,
  General: MessageSquare,
};

export const CONVERSATION_KIND_LABELS: Record<ConversationKind, string> = {
  Symbol: "نماد",
  Fund: "صندوق",
  Screener: "فیلتر",
  Statements: "صورت‌های مالی",
  Options: "اختیار معامله",
  Market: "بازار",
  Help: "راهنما",
  General: "گفتگو",
};

export function conversationKindIcon(kind: ConversationKind | null | undefined): LucideIcon {
  return (kind && CONVERSATION_KIND_ICONS[kind]) || MessageSquare;
}
