import type {
  HelpReviewEgress,
  HelpReviewStatus,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { formatNumber, toPersianDigits } from "@/lib/format/persian";
import { formatCount, formatSeconds } from "./help-review-format";

/** Read-only view of the server settings; they change in the server .env, not here. */
export function HelpReviewSettings({ status }: { status: HelpReviewStatus }) {
  const config: [string, React.ReactNode][] = [
    ["وضعیت", status.enabled ? "روشن" : "خاموش"],
    [
      "سرویس‌دهنده",
      <span dir="ltr">{`${status.provider}${status.baseHost ? ` (${status.baseHost})` : ""}`}</span>,
    ],
    ["مدل", <span dir="ltr">{status.model}</span>],
    [
      "مدل جایگزین",
      status.fallbackModel ? (
        <span dir="ltr">{`${status.fallbackProvider} · ${status.fallbackModel}`}</span>
      ) : (
        "ندارد"
      ),
    ],
    ["پاسخ راهنمای چت اصلی", status.productGuideUsesHelpEngine ? "با همین موتور" : "با مدل چت"],
    ["سقف روزانهٔ هر کاربر", `${formatCount(status.dailyLimitPerUser)} پرسش`],
    ["سقف روزانهٔ کل", `${formatCount(status.globalDailyLimit)} پرسش`],
    ["نگهداری پرسش‌ها", `${toPersianDigits(status.retentionDays)} روز`],
    [
      "نسخهٔ راهنما",
      <span>
        <span dir="ltr" className="font-mono text-xs">
          {status.corpusHash}
        </span>{" "}
        · {formatNumber(Math.round(status.corpusCharacters / 1000))} هزار نویسه
      </span>,
    ],
  ];
  const used =
    status.globalDailyLimit > 0
      ? Math.min(100, (status.modelCallsToday / status.globalDailyLimit) * 100)
      : 0;

  return (
    <div className="grid gap-3 lg:grid-cols-[minmax(0,1.4fr)_minmax(0,1fr)]">
      <section className="rounded-2xl border border-slate-200 bg-white p-4">
        <h3 className="text-sm font-semibold text-slate-800">پیکربندی فعلی</h3>
        <p className="mt-1 text-xs text-slate-500">
          فقط خواندنی؛ تغییر از تنظیمات سرور (.env) انجام می‌شود.
        </p>
        <dl className="mt-3 divide-y divide-slate-100 text-sm">
          {config.map(([label, value]) => (
            <div key={label} className="flex items-center justify-between gap-3 py-2">
              <dt className="text-slate-500">{label}</dt>
              <dd className="min-w-0 text-left text-slate-800">{value}</dd>
            </div>
          ))}
        </dl>
      </section>
      <section className="h-fit rounded-2xl border border-slate-200 bg-white p-4">
        <h3 className="text-sm font-semibold text-slate-800">مصرف امروز</h3>
        <div className="mt-3 flex items-baseline justify-between text-sm">
          <span className="text-slate-500">تماس با مدل</span>
          <span>
            {formatCount(status.modelCallsToday)} از {formatCount(status.globalDailyLimit)}
          </span>
        </div>
        <div
          className="mt-1.5 h-2 rounded-full bg-slate-100"
          role="progressbar"
          aria-valuenow={Math.round(used)}
          aria-valuemin={0}
          aria-valuemax={100}
        >
          <div
            className={`h-2 rounded-full ${used > 85 ? "bg-rose-500" : "bg-emerald-500"}`}
            style={{ width: `${used}%` }}
          />
        </div>
        <dl className="mt-3 divide-y divide-slate-100 text-sm">
          <div className="flex justify-between py-2">
            <dt className="text-slate-500">همهٔ پرسش‌ها (با سقف‌خورده‌ها)</dt>
            <dd>{formatCount(status.questionsToday)}</dd>
          </div>
          <div className="flex justify-between py-2">
            <dt className="text-slate-500">کاربرانی که به سقف رسیدند</dt>
            <dd>{formatCount(status.usersAtDailyLimitToday)}</dd>
          </div>
          <div className="flex items-center justify-between py-2">
            <dt className="text-slate-500">مدار قطع‌کن</dt>
            <dd>
              {status.breaker === "open" ? (
                <span className="rounded-full bg-rose-50 px-2 py-0.5 text-xs text-rose-800 ring-1 ring-rose-200">
                  باز (مدل اصلی کنار گذاشته شده)
                </span>
              ) : (
                <span className="rounded-full bg-emerald-50 px-2 py-0.5 text-xs text-emerald-800 ring-1 ring-emerald-200">
                  بسته (سالم)
                </span>
              )}
            </dd>
          </div>
          {status.egress && <EgressRow egress={status.egress} />}
        </dl>
      </section>
    </div>
  );
}

const egressChips: Record<HelpReviewEgress["state"], [string, string]> = {
  direct: ["مستقیم (بدون تونل)", "bg-slate-100 text-slate-700 ring-slate-200"],
  reachable: ["برقرار", "bg-emerald-50 text-emerald-800 ring-emerald-200"],
  unreachable: ["قطع یا گیر کرده", "bg-rose-50 text-rose-800 ring-rose-200"],
  unknown: ["هنوز بررسی نشده", "bg-slate-100 text-slate-700 ring-slate-200"],
};

/** BUG-171: whether the tunnel to the foreign AI service really carries a connection (last probe). */
function EgressRow({ egress }: { egress: HelpReviewEgress }) {
  const [label, classes] = egressChips[egress.state];
  const checked = egress.checkedAtUtc
    ? new Date(egress.checkedAtUtc).toLocaleTimeString("fa-IR", {
        hour: "2-digit",
        minute: "2-digit",
        timeZone: "Asia/Tehran",
      })
    : null;
  return (
    <div className="flex items-center justify-between gap-3 py-2">
      <dt className="text-slate-500">مسیر خروجی هوش مصنوعی</dt>
      <dd className="min-w-0 text-left">
        <span className={`rounded-full px-2 py-0.5 text-xs ring-1 ${classes}`}>{label}</span>
        {(egress.reason || checked) && (
          <span className="mt-1 block text-xs text-slate-500">
            {egress.reason && (
              <span dir="ltr" className="font-mono">
                {egress.reason}
              </span>
            )}
            {egress.reason && checked && " · "}
            {checked && `بررسی ${checked}`}
            {egress.state === "reachable" &&
              egress.latencyMilliseconds != null &&
              ` · ${formatSeconds(egress.latencyMilliseconds)}`}
          </span>
        )}
      </dd>
    </div>
  );
}
