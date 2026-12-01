import { financialCopilotApi } from "./api-client";

/** Which companies the alert covers (backend MonthlyActivityAlertScope). */
export type MonthlyActivityAlertScope = "FollowedSymbols" | "AllCompanies";

/** Which reports are sent (backend MonthlyActivityAlertMode). */
export type MonthlyActivityAlertMode = "BigMoves" | "AllImportantChanges";

export type MonthlyActivityAlertModeEstimate = {
  mode: MonthlyActivityAlertMode;
  messagesPerMonth: number;
  creditsPerMonth: number;
};

export type MonthlyActivityAlertSettings = {
  enabled: boolean;
  scope: MonthlyActivityAlertScope;
  mode: MonthlyActivityAlertMode;
  monthlyCreditCap: number;
  version: number;
  followedCompanies: number;
  creditsPerMessage: number;
  creditsUsedThisMonth: number;
  telegramLinked: boolean;
  /** Months of stored reports the estimate was averaged over; zero when there is no history yet. */
  estimateMonths: number;
  estimates: MonthlyActivityAlertModeEstimate[];
  /** Feature 175, slice 2: on, the alert also arrives in «پیام‌ها» and a Telegram link is not required. */
  inAppDelivery?: boolean;
};

export type MonthlyActivityAlertChange = Pick<
  MonthlyActivityAlertSettings,
  "enabled" | "scope" | "mode" | "version"
> & {
  /** Null takes the default cap of the chosen scope. */
  monthlyCreditCap: number | null;
};

export const MONTHLY_ACTIVITY_ALERT_CAP = { min: 1, max: 5000 } as const;

const BASE = "/api/v1/monthly-activity-alerts/me";

export async function getMyMonthlyActivityAlert() {
  return financialCopilotApi<MonthlyActivityAlertSettings>(BASE);
}

export async function updateMyMonthlyActivityAlert(change: MonthlyActivityAlertChange) {
  return financialCopilotApi<MonthlyActivityAlertSettings>(BASE, {
    method: "PUT",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(change),
  });
}
