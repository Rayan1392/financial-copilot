import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import type {
  FundSecurityDecisionKind,
  FundSecurityPreview,
} from "@/integrations/financial-copilot/fund-mapping-client";

// Feature 206: labels and texts of «نگاشت صندوق‌ها».

type Tone = "success" | "danger" | "warning" | "running" | "info" | "neutral";

export const FUND_STATUS: Record<string, { label: string; tone: Tone }> = {
  Mapped: { label: "نگاشت‌شده", tone: "success" },
  NameDiffers: { label: "نام متفاوت", tone: "warning" },
  Unlisted: { label: "بدون نماد معاملاتی", tone: "neutral" },
};

export const SECURITY_SOURCE: Record<string, { label: string; tone: Tone }> = {
  Automatic: { label: "خودکار", tone: "info" },
  Manual: { label: "دستی", tone: "success" },
  Backfill: { label: "تطبیق اقلام بی‌نماد", tone: "success" },
  NoListedSymbol: { label: "نماد بورسی ندارد", tone: "neutral" },
  Unmapped: { label: "حذف‌شده", tone: "danger" },
  None: { label: "بی‌نماد", tone: "warning" },
};

export const DECISION_LABEL: Record<FundSecurityDecisionKind, string> = {
  Instrument: "تغییر نماد",
  Unmapped: "حذف نگاشت",
  NoListedSymbol: "نماد بورسی ندارد",
  Automatic: "بازگشت به تطبیق خودکار",
};

const fa = (value: number) => value.toLocaleString("fa-IR");

/** «۱۲ ردیف در ۳ گزارش از ۲ صندوق تغییر می‌کند: فولاد → بی‌نماد (۱۲)»; nothing to change says so. */
export function previewSentence(preview: FundSecurityPreview): string {
  const { lines, snapshots, reports, funds } = preview.counts;
  if (lines === 0 && snapshots === 0)
    return "هیچ ردیف ذخیره‌شده‌ای تغییر نمی‌کند؛ فقط تصمیم برای گزارش‌های بعدی ثبت می‌شود.";
  const head = `${fa(lines)} ردیف در ${fa(reports)} گزارش از ${fa(funds)} صندوق تغییر می‌کند`;
  const groups = preview.groups
    .map(
      (group) =>
        `${group.fromSymbol ?? "بی‌نماد"} ← ${group.toSymbol ?? "بی‌نماد"} (${fa(group.lines)})`,
    )
    .join("، ");
  const variants =
    preview.names.length > 1 ? ` · همراه ${fa(preview.names.length - 1)} نام وابسته` : "";
  return groups ? `${head}: ${groups}${variants}` : `${head}${variants}`;
}

/** The server's Persian refusal (problem detail) when there is one. */
export function describeMappingError(error: unknown): string {
  if (error instanceof FinancialCopilotApiError) {
    if (error.status === 403) return "دسترسی مدیریت داده لازم است.";
    if (error.message && /[؀-ۿ]/.test(error.message)) return error.message;
    if (error.status === 409)
      return "این نگاشت هم‌زمان تغییر کرده یا کار دیگری در حال اجراست؛ صفحه را تازه کنید.";
  }
  return "درخواست انجام نشد؛ دوباره تلاش کنید.";
}
