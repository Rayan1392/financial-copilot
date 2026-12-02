import { useQuery } from "@tanstack/react-query";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import { getMyMonthlyActivityAlert } from "@/integrations/financial-copilot/monthly-activity-alerts";

/**
 * Feature 175: the one owner of the user's monthly activity alert settings query. The settings block, the
 * «هشدارها» menu items and the Telegram page share it, so they agree on whether the alert exists and read one
 * cached request.
 */
export const MONTHLY_ACTIVITY_ALERT_QUERY_KEY = ["monthly-activity-alert"] as const;

export function useMonthlyActivityAlertSettings() {
  return useQuery({
    queryKey: MONTHLY_ACTIVITY_ALERT_QUERY_KEY,
    queryFn: getMyMonthlyActivityAlert,
    retry: false,
    throwOnError: false,
  });
}

/** The API answers 404 while `MonthlyActivityAlerts:Enabled` is off on the server. */
export function isMonthlyActivityAlertOff(error: unknown): boolean {
  return error instanceof FinancialCopilotApiError && error.status === 404;
}

/** True once the server has answered with settings: the alert is on, so its entry points may be shown. */
export function useMonthlyActivityAlertAvailable(): boolean {
  return useMonthlyActivityAlertSettings().data !== undefined;
}

export const ALERTS_TITLE = "هشدارها";
