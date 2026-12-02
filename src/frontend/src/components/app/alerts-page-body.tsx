import {
  isMonthlyActivityAlertOff,
  useMonthlyActivityAlertSettings,
} from "./monthly-activity-alert-queries";
import { MonthlyActivityAlertSettings } from "./monthly-activity-alert-settings";

/**
 * Body of the «هشدارها» page on desktop (`/alerts`) and phone (`/m/account/alerts`), BUG-081. The monthly activity
 * alert is set here with or without a Telegram link; while the alert is off on the server the page says so.
 */
export function AlertsPageBody() {
  const settings = useMonthlyActivityAlertSettings();
  if (settings.isError && isMonthlyActivityAlertOff(settings.error)) {
    return (
      <p className="rounded-2xl border border-dashed border-hairline px-4 py-6 text-center text-sm text-muted-foreground">
        این بخش فعلاً در دسترس نیست.
      </p>
    );
  }
  return (
    <MonthlyActivityAlertSettings className="rounded-2xl border border-border bg-surface p-5" />
  );
}
