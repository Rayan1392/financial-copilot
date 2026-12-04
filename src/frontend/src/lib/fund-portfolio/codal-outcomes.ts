import type { CodalFetchOutcome } from "@/integrations/financial-copilot/fund-portfolio-codal-client";

// Change 179 «codal-fetch»: wording and tone of a workbook's outcome (the Codal panel and, since «funds-table-redesign», the funds table).

export const OUTCOME_LABELS: Record<CodalFetchOutcome, string> = {
  Imported: "ثبت شد",
  Replaced: "جایگزین شد (اصلاحیه)",
  AlreadyImported: "تکراری",
  MonthExists: "ماه موجود",
  FundNotDetected: "صندوق تشخیص داده نشد",
  FundNotRegistered: "صندوق ثبت نشده",
  ImportRefused: "ثبت نشد",
  DownloadFailed: "خطای دریافت فایل",
  LettersUnavailable: "فهرست اطلاعیه‌ها دریافت نشد",
  AttachmentsUnavailable: "فهرست پیوست‌ها دریافت نشد",
  AlreadyStored: "از قبل دریافت شده",
};

export const OUTCOME_TONE: Record<CodalFetchOutcome, "ok" | "muted" | "warning" | "error"> = {
  Imported: "ok",
  Replaced: "ok",
  AlreadyImported: "muted",
  MonthExists: "muted",
  FundNotDetected: "warning",
  FundNotRegistered: "warning",
  ImportRefused: "error",
  DownloadFailed: "error",
  LettersUnavailable: "error",
  AttachmentsUnavailable: "error",
  AlreadyStored: "muted",
};
