import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Link } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import { Factory } from "lucide-react";
import { Switch } from "@/components/ui/switch";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import {
  MONTHLY_ACTIVITY_ALERT_CAP,
  updateMyMonthlyActivityAlert,
  type MonthlyActivityAlertChange,
  type MonthlyActivityAlertMode,
  type MonthlyActivityAlertScope,
  type MonthlyActivityAlertSettings as Settings,
} from "@/integrations/financial-copilot/monthly-activity-alerts";
import { formatNumber } from "@/lib/format/persian";
import {
  isMonthlyActivityAlertOff,
  MONTHLY_ACTIVITY_ALERT_QUERY_KEY as SETTINGS_KEY,
  useMonthlyActivityAlertSettings,
} from "./monthly-activity-alert-queries";

const SCOPES: { value: MonthlyActivityAlertScope; label: string }[] = [
  { value: "FollowedSymbols", label: "نمادهای دنبال‌شدهٔ من" },
  { value: "AllCompanies", label: "همهٔ شرکت‌ها" },
];

const MODES: { value: MonthlyActivityAlertMode; label: string; detail: string }[] = [
  {
    value: "BigMoves",
    label: "جهش‌ها و افت‌های بزرگ",
    detail:
      "دو برابر شدن یا نصف شدن مبلغ فروش، سه برابر یا یک‌سوم شدن تولید یک محصول عمده، و محصول جدیدی که سهم بزرگی از فروش ماه دارد.",
  },
  {
    value: "AllImportantChanges",
    label: "همهٔ تغییرات مهم",
    detail:
      "تغییرهای ۱٫۵ برابری به بالا در مبلغ فروش، تولید و مقدار فروش محصولات عمده، و هر محصول جدید بااهمیت.",
  },
];

/**
 * Feature 175: the user's alert for monthly production and sales reports — on or off, which companies, which
 * changes, and a monthly spending cap. Hidden while the feature is off on the server (404).
 */
export function MonthlyActivityAlertSettings({
  className = "mt-6 border-t border-hairline pt-5",
}: {
  /** Frame of the section; the «هشدارها» page shows it as a card instead of a divided block. */
  className?: string;
} = {}) {
  const qc = useQueryClient();
  const settings = useMonthlyActivityAlertSettings();
  const [cap, setCap] = useState("");
  const [failure, setFailure] = useState<string | null>(null);

  const current = settings.data;
  useEffect(() => {
    if (current) setCap(String(current.monthlyCreditCap));
  }, [current]);

  const save = useMutation({
    mutationFn: updateMyMonthlyActivityAlert,
    onSuccess: (saved) => {
      setFailure(null);
      qc.setQueryData(SETTINGS_KEY, saved);
    },
    onError: (error) => {
      const conflict = error instanceof FinancialCopilotApiError && error.status === 409;
      setFailure(
        conflict
          ? "این تنظیم جای دیگری تغییر کرده است. دوباره تلاش کنید."
          : "ذخیرهٔ تنظیم هشدار ممکن نشد. دوباره تلاش کنید.",
      );
      if (conflict) void settings.refetch();
    },
  });

  if (settings.isError && isMonthlyActivityAlertOff(settings.error)) return null;

  const change = (patch: Partial<MonthlyActivityAlertChange>) => {
    if (!current) return;
    save.mutate({
      enabled: current.enabled,
      scope: current.scope,
      mode: current.mode,
      monthlyCreditCap: current.monthlyCreditCap,
      version: current.version,
      ...patch,
    });
  };

  const capNumber = Number(cap);
  const capValid =
    Number.isInteger(capNumber) &&
    capNumber >= MONTHLY_ACTIVITY_ALERT_CAP.min &&
    capNumber <= MONTHLY_ACTIVITY_ALERT_CAP.max;
  const busy = save.isPending;
  const inAppDelivery = current?.inAppDelivery ?? false;
  const needsTelegram = !inAppDelivery;

  return (
    <section aria-labelledby="monthly-activity-alert-heading" className={className}>
      <h2
        id="monthly-activity-alert-heading"
        className="flex items-center gap-2 text-base font-semibold"
      >
        <Factory className="size-4 text-emerald" aria-hidden="true" />
        هشدار گزارش تولید و فروش ماهانه
      </h2>
      <p className="mt-1 text-sm leading-7 text-muted-foreground">
        وقتی گزارش ماهانهٔ یک شرکت تغییر بزرگی در مبلغ فروش یا مقدار تولید نشان بدهد، یا محصول جدیدی
        در آن دیده شود،{" "}
        {inAppDelivery
          ? "یک پیام در بخش «پیام‌ها»ی برنامه برایتان می‌آید؛ اگر تلگرام یا بله را وصل کرده باشید همان پیام آنجا هم فرستاده می‌شود."
          : "یک پیام در تلگرام یا بله برایتان فرستاده می‌شود."}
      </p>

      {failure && (
        <p
          role="alert"
          className="mt-3 rounded-lg bg-rose/10 px-3 py-2 text-xs leading-6 text-rose"
        >
          {failure}
        </p>
      )}

      {settings.isLoading ? (
        <p className="mt-4 text-sm text-muted-foreground">در حال بارگذاری تنظیم هشدار…</p>
      ) : !current ? (
        <p role="alert" className="mt-4 text-sm text-muted-foreground">
          تنظیم هشدار در دسترس نیست.{" "}
          <button
            type="button"
            onClick={() => void settings.refetch()}
            className="text-emerald underline"
          >
            تلاش مجدد
          </button>
        </p>
      ) : (
        <div className="mt-4 space-y-5">
          {needsTelegram && !current.telegramLinked && (
            <p className="rounded-xl border border-dashed border-hairline px-4 py-3 text-sm leading-7 text-muted-foreground">
              این هشدار در تلگرام یا بله فرستاده می‌شود. ابتدا{" "}
              <Link to="/messengers" className="text-emerald underline">
                حساب تلگرام یا بله خود را وصل کنید
              </Link>
              .
            </p>
          )}

          <label className="flex min-h-11 items-center justify-between gap-3 text-sm font-medium">
            هشدار فعال باشد
            <Switch
              checked={current.enabled}
              disabled={busy || (needsTelegram && !current.telegramLinked)}
              onCheckedChange={(enabled) => change({ enabled })}
              aria-label="هشدار گزارش تولید و فروش ماهانه فعال باشد"
            />
          </label>
          {inAppDelivery && !current.telegramLinked && (
            <p className="text-xs leading-6 text-muted-foreground">
              پیام‌رسانی وصل نیست؛ پیام فقط در «پیام‌ها» می‌آید. برای دریافت در تلگرام یا بله هم،{" "}
              <Link to="/messengers" className="text-emerald underline">
                آن را وصل کنید
              </Link>
              .
            </p>
          )}

          <fieldset disabled={busy} className="space-y-2">
            <legend className="text-sm font-medium">برای کدام شرکت‌ها</legend>
            {SCOPES.map((scope) => (
              <label key={scope.value} className="flex min-h-11 items-center gap-3 text-sm">
                <input
                  type="radio"
                  name="monthly-activity-alert-scope"
                  checked={current.scope === scope.value}
                  // The cap follows the scope's default, so a wider scope does not silently keep a small cap.
                  onChange={() => change({ scope: scope.value, monthlyCreditCap: null })}
                  className="size-4 accent-emerald"
                />
                {scope.label}
                {scope.value === "FollowedSymbols" && (
                  <span className="text-xs text-muted-foreground">
                    ({formatNumber(current.followedCompanies)} نماد)
                  </span>
                )}
              </label>
            ))}
          </fieldset>

          <fieldset disabled={busy} className="space-y-2">
            <legend className="text-sm font-medium">کدام تغییرها</legend>
            {MODES.map((mode) => {
              const estimate = current.estimates.find((item) => item.mode === mode.value);
              return (
                <label key={mode.value} className="flex items-start gap-3 py-1.5 text-sm">
                  <input
                    type="radio"
                    name="monthly-activity-alert-mode"
                    checked={current.mode === mode.value}
                    onChange={() => change({ mode: mode.value })}
                    className="mt-1.5 size-4 accent-emerald"
                  />
                  <span>
                    <span className="font-medium">{mode.label}</span>
                    <span className="block text-xs leading-6 text-muted-foreground">
                      {mode.detail}
                    </span>
                    {estimate && current.estimateMonths > 0 && (
                      <span className="block text-xs leading-6 text-muted-foreground">
                        در {formatNumber(current.estimateMonths)} ماه گذشته، به‌طور میانگین ماهی{" "}
                        {formatNumber(estimate.messagesPerMonth)} پیام و{" "}
                        {formatNumber(estimate.creditsPerMonth)} اعتبار.
                      </span>
                    )}
                  </span>
                </label>
              );
            })}
          </fieldset>

          <div>
            <label htmlFor="monthly-activity-alert-cap" className="text-sm font-medium">
              سقف مصرف ماهانه (اعتبار)
            </label>
            <div className="mt-2 flex flex-wrap items-center gap-2">
              <input
                id="monthly-activity-alert-cap"
                type="number"
                inputMode="numeric"
                min={MONTHLY_ACTIVITY_ALERT_CAP.min}
                max={MONTHLY_ACTIVITY_ALERT_CAP.max}
                value={cap}
                onChange={(event) => setCap(event.target.value)}
                className="min-h-10 w-28 rounded-lg border border-input bg-background px-3 text-sm focus:outline-none focus:ring-2 focus:ring-ring"
              />
              <button
                type="button"
                disabled={busy || !capValid || capNumber === current.monthlyCreditCap}
                onClick={() => change({ monthlyCreditCap: capNumber })}
                className="min-h-10 rounded-lg bg-emerald px-4 text-sm font-semibold text-primary-foreground transition hover:brightness-110 disabled:opacity-50"
              >
                ذخیرهٔ سقف
              </button>
            </div>
            <p className="mt-2 text-xs leading-6 text-muted-foreground">
              مصرف این ماه: {formatNumber(current.creditsUsedThisMonth)} از{" "}
              {formatNumber(current.monthlyCreditCap)} اعتبار. با رسیدن به سقف، تا ماه بعد پیامی
              فرستاده نمی‌شود.
            </p>
          </div>

          <p className="rounded-xl bg-muted/40 px-4 py-3 text-xs leading-6 text-muted-foreground">
            هزینهٔ هر پیام: کمتر از ۱۰ نماد دنبال‌شده ۱ اعتبار، ۱۰ تا ۲۰ نماد ۲ اعتبار، بیش از ۲۰
            نماد یا همهٔ شرکت‌ها ۵ اعتبار. با انتخاب فعلی شما هر پیام{" "}
            <strong className="font-semibold text-foreground">
              {formatNumber(current.creditsPerMessage)} اعتبار
            </strong>{" "}
            است و{" "}
            {inAppDelivery
              ? "هنگام ثبت پیام در «پیام‌ها» کسر می‌شود؛ ارسال در تلگرام و بله رایگان است."
              : "فقط پس از رسیدن پیام کسر می‌شود."}
          </p>
        </div>
      )}
    </section>
  );
}
