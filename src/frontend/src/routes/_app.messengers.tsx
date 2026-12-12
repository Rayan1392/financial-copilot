import { createFileRoute, Link } from "@tanstack/react-router";
import { MESSENGERS_TITLE } from "@/lib/messengers/wording";
import { useQuery, useQueryClient } from "@tanstack/react-query";
import { useState } from "react";
import { BellRing, Bot, CheckCircle2, Copy, ExternalLink, Sparkles } from "lucide-react";
import {
  createTelegramLinkChallenge,
  getMessengerConnections,
  getTelegramEntitlement,
  setMessengerNotifications,
  unlinkTelegram,
  type Messenger,
  type MessengerConnection,
  type TelegramLinkChallenge,
} from "@/integrations/financial-copilot/telegram-link";
import { CodalAlertSettings } from "@/components/app/codal-alert-settings";
import {
  ALERTS_TITLE,
  useMonthlyActivityAlertAvailable,
} from "@/components/app/monthly-activity-alert-queries";
import {
  AlertDialog,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import { Switch } from "@/components/ui/switch";
import { formatNumber } from "@/lib/format/persian";
import { useTelegramMiniAppEnabled } from "@/lib/telegram-mini-app/telegram-mini-app";
import { useBaleMiniAppEnabled } from "@/lib/messenger-mini-app/bale-mini-app";

export const Route = createFileRoute("/_app/messengers")({
  head: () => ({ meta: [{ title: `${MESSENGERS_TITLE} — ساپیو - دستیار هوشمند بازار` }] }),
  component: MessengersPage,
});

export const MESSENGERS_QUERY_KEY = ["messengers"] as const;

/** Persian names and the words each messenger uses for its bot. */
const COPY: Record<Messenger, { name: string; bot: string; botOf: string; openApp: string }> = {
  telegram: { name: "تلگرام", bot: "ربات", botOf: "ربات", openApp: "«Open App»" },
  bale: { name: "بله", bot: "بازو", botOf: "بازوی", openApp: "«باز کردن ساپیو»" },
};

/** Before the server knows Feature 202 (or when it fails), the page still offers Telegram as before. */
const TELEGRAM_ONLY: MessengerConnection[] = [
  { platform: "telegram", linked: false, notificationsEnabled: true, botUrl: "" },
];

/**
 * Feature 202: «اتصال به پیام‌رسان‌ها». One card per messenger (Telegram, and Bale once it is switched on) with link,
 * unlink and an alerts switch; the Codal alert settings below apply to every linked messenger.
 */
function MessengersPage() {
  const connections = useQuery({
    queryKey: MESSENGERS_QUERY_KEY,
    queryFn: getMessengerConnections,
    retry: false,
  });
  const messengers = connections.data?.messengers ?? (connections.isError ? TELEGRAM_ONLY : []);
  const anyLinked = messengers.some((messenger) => messenger.linked);

  return (
    <div dir="rtl" className="mx-auto w-full max-w-2xl p-6 text-right">
      <div className="rounded-2xl border border-border bg-surface p-6">
        <h1 className="text-lg font-bold">{MESSENGERS_TITLE}</h1>
        <p className="mt-2 text-sm leading-7 text-muted-foreground">
          تلگرام و بله فقط مسیرهای دسترسی‌اند؛ حساب، اعتبار و سابقهٔ شما همان حساب فعلی باقی
          می‌ماند.
        </p>

        {connections.isLoading ? (
          <p className="mt-5 text-sm text-muted-foreground">در حال بررسی…</p>
        ) : (
          <div className="mt-5 space-y-4">
            {messengers.map((connection) => (
              <MessengerCard
                key={connection.platform}
                connection={connection}
                showAlertsSwitch={messengers.filter((item) => item.linked).length > 1}
              />
            ))}
          </div>
        )}

        <section
          aria-labelledby="messenger-features-heading"
          className="mt-6 border-t border-hairline pt-5"
        >
          <h2 id="messenger-features-heading" className="text-base font-semibold">
            در پیام‌رسان چه دریافت می‌کنید
          </h2>
          <ul className="mt-3 space-y-3">
            <Feature icon={Bot} title="پرسش از ساپیو در ربات تلگرام یا بازوی بله">
              همان پرسش‌های سایت را بفرستید؛ پاسخ با همان داده‌ها و در صورت نیاز همراه با نمودار
              برمی‌گردد.
            </Feature>
            <Feature icon={BellRing} title="هشدار اطلاعیه‌های کدال">
              انتشار صورت مالی یا گزارش ماهانهٔ نمادهای انتخابی، با پیام به پیام‌رسانی که هشدارهایش
              روشن است اطلاع داده می‌شود.
            </Feature>
            <Feature icon={Sparkles} title="خلاصهٔ هوشمند اطلاعیه">
              اگر برای یک نماد فعالش کنید، خلاصهٔ کوتاهی از اطلاعیه هم همراه پیام می‌آید.
            </Feature>
          </ul>
        </section>

        {anyLinked ? (
          <CodalAlertSettings />
        ) : (
          <p className="mt-6 rounded-xl border border-dashed border-hairline px-4 py-3 text-sm leading-7 text-muted-foreground">
            پس از اتصال تلگرام یا بله، تنظیم هشدار اطلاعیه‌های کدال در همین صفحه فعال می‌شود.
          </p>
        )}
        <MonthlyAlertPointer />
      </div>
    </div>
  );
}

function MessengerCard({
  connection,
  showAlertsSwitch,
}: {
  connection: MessengerConnection;
  showAlertsSwitch: boolean;
}) {
  const messenger = connection.platform;
  const copy = COPY[messenger];
  const queryClient = useQueryClient();
  const [challenge, setChallenge] = useState<TelegramLinkChallenge | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [confirmUnlink, setConfirmUnlink] = useState(false);
  const [copied, setCopied] = useState(false);
  const telegramMiniApp = useTelegramMiniAppEnabled();
  const baleMiniApp = useBaleMiniAppEnabled();
  const miniAppEnabled = messenger === "bale" ? baleMiniApp : telegramMiniApp;
  // Today's free allowance on this messenger, shown only once linked; a failure just hides the line.
  const entitlement = useQuery({
    queryKey: ["messenger-entitlement", messenger],
    queryFn: () => getTelegramEntitlement(messenger),
    enabled: connection.linked,
    retry: false,
  });
  const allowance = entitlement.data?.freeDailyAllowance;

  const refresh = () => queryClient.invalidateQueries({ queryKey: MESSENGERS_QUERY_KEY });

  async function run(action: () => Promise<void>, failure: string) {
    setBusy(true);
    setError("");
    try {
      await action();
    } catch {
      setError(failure);
    } finally {
      setBusy(false);
    }
  }

  const createChallenge = () =>
    run(async () => {
      setCopied(false);
      setChallenge(await createTelegramLinkChallenge(messenger));
    }, "ساخت پیوند اتصال ناموفق بود.");

  const unlink = () =>
    run(async () => {
      await unlinkTelegram(messenger);
      setChallenge(null);
      setConfirmUnlink(false);
      await refresh();
    }, "قطع اتصال ناموفق بود.");

  const toggleAlerts = (enabled: boolean) =>
    run(async () => {
      await setMessengerNotifications(messenger, enabled);
      await refresh();
    }, "تغییر هشدارها ناموفق بود.");

  return (
    <section
      id={messenger}
      aria-labelledby={`${messenger}-heading`}
      className="scroll-mt-20 rounded-xl border border-hairline p-4"
    >
      <h2 id={`${messenger}-heading`} className="text-base font-semibold">
        {copy.name}
      </h2>
      {error && (
        <p role="alert" className="mt-2 text-sm text-destructive">
          {error}
        </p>
      )}

      {connection.linked ? (
        <div className="mt-3 rounded-xl bg-emerald-soft/30 p-4 ring-1 ring-emerald/20">
          <p className="flex items-center gap-2 text-sm font-semibold text-emerald">
            <CheckCircle2 className="size-4" aria-hidden="true" />
            اتصال برقرار است
          </p>
          {/* The handle is an LTR run isolated with <bdi>, so «@» stays in place in RTL text. */}
          {connection.username && (
            <p className="mt-2 text-sm">
              متصل به حساب{" "}
              <bdi dir="ltr" className="font-medium">
                @{connection.username}
              </bdi>
            </p>
          )}
          {connection.linkedAtUtc && (
            <p className="mt-1 text-xs text-muted-foreground">
              از {new Date(connection.linkedAtUtc).toLocaleDateString("fa-IR")}
            </p>
          )}
          {allowance && (
            <p className="mt-2 text-xs text-foreground">
              سهمیهٔ رایگان امروز در {copy.bot}: {formatNumber(allowance.remainingCredits)} از{" "}
              {formatNumber(allowance.totalCredits)} اعتبار
            </p>
          )}
          {miniAppEnabled && (
            <p className="mt-2 text-xs leading-6 text-muted-foreground">
              ساپیو را داخل {copy.name} هم باز کنید: در {copy.botOf} ساپیو دکمهٔ {copy.openApp} را
              بزنید؛ بدون ایمیل و گذرواژه وارد حساب شما می‌شود.
            </p>
          )}
          {showAlertsSwitch && (
            <label className="mt-3 flex min-h-11 items-center justify-between gap-3 text-sm font-medium">
              هشدارها در {copy.name} هم فرستاده شود
              <Switch
                checked={connection.notificationsEnabled}
                disabled={busy}
                onCheckedChange={(enabled) => void toggleAlerts(enabled)}
                aria-label={`هشدارها در ${copy.name}`}
              />
            </label>
          )}
          <div className="mt-3 flex flex-wrap items-center gap-2">
            {connection.botUrl && (
              <a
                href={connection.botUrl}
                target="_blank"
                rel="noreferrer"
                className="inline-flex min-h-10 items-center gap-2 rounded-lg bg-emerald px-4 text-sm font-semibold text-primary-foreground transition hover:brightness-110"
              >
                باز کردن {copy.botOf} ساپیو
                <ExternalLink className="size-4" aria-hidden="true" />
              </a>
            )}
            <button
              type="button"
              onClick={() => setConfirmUnlink(true)}
              disabled={busy}
              className="min-h-10 rounded-lg px-3 text-sm text-muted-foreground transition hover:bg-rose/10 hover:text-rose disabled:opacity-50"
            >
              قطع اتصال
            </button>
          </div>
        </div>
      ) : challenge ? (
        <div className="mt-3 space-y-3">
          {challenge.code ? (
            <>
              <p className="text-sm leading-7 text-muted-foreground">
                این کد را در بله برای بازوی ساپیو بفرستید. کد یک‌بارمصرف است و در{" "}
                {new Date(challenge.expiresAtUtc).toLocaleTimeString("fa-IR")} منقضی می‌شود.
              </p>
              <div className="flex items-center gap-2">
                <bdi
                  dir="ltr"
                  className="flex-1 rounded-lg border border-border bg-background px-4 py-2.5 text-center font-mono text-lg tracking-[0.3em]"
                >
                  {challenge.code}
                </bdi>
                <button
                  type="button"
                  onClick={() =>
                    void navigator.clipboard?.writeText(challenge.code!).then(() => setCopied(true))
                  }
                  className="inline-flex min-h-11 items-center gap-1 rounded-lg border border-border px-3 text-sm"
                >
                  <Copy className="size-4" aria-hidden="true" />
                  {copied ? "کپی شد" : "کپی"}
                </button>
              </div>
            </>
          ) : (
            <p className="text-sm text-muted-foreground">
              این پیوند یک‌بارمصرف است و در{" "}
              {new Date(challenge.expiresAtUtc).toLocaleTimeString("fa-IR")} منقضی می‌شود.
            </p>
          )}
          <a
            href={challenge.deepLink}
            target="_blank"
            rel="noreferrer"
            className="block rounded-lg bg-emerald px-4 py-2.5 text-center text-sm font-semibold text-primary-foreground"
          >
            باز کردن {copy.botOf} {copy.name}
          </a>
          <div className="flex flex-wrap gap-4">
            <button
              type="button"
              onClick={() => void refresh()}
              disabled={busy}
              className="text-sm text-emerald"
            >
              وصل کردم، بررسی کن
            </button>
            <button
              type="button"
              onClick={() => void createChallenge()}
              disabled={busy}
              className="text-sm text-muted-foreground"
            >
              {challenge.code ? "ساخت کد جدید" : "ساخت پیوند جدید"}
            </button>
          </div>
        </div>
      ) : (
        <button
          type="button"
          onClick={() => void createChallenge()}
          disabled={busy}
          className="mt-3 rounded-lg bg-emerald px-4 py-2.5 text-sm font-semibold text-primary-foreground disabled:opacity-50"
        >
          {busy ? "در حال بررسی…" : `اتصال به ${copy.name}`}
        </button>
      )}

      <AlertDialog open={confirmUnlink} onOpenChange={(open) => !busy && setConfirmUnlink(open)}>
        <AlertDialogContent dir="rtl" className="max-w-sm rounded-2xl border-hairline bg-surface">
          <AlertDialogHeader className="text-right sm:text-right">
            <AlertDialogTitle className="text-base">قطع اتصال {copy.name}</AlertDialogTitle>
            <AlertDialogDescription className="leading-7">
              پس از قطع اتصال، پرسش در {copy.bot} و هشدارها در {copy.name} متوقف می‌شود. حساب و
              اعتبار شما تغییری نمی‌کند.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter className="gap-2 sm:justify-start sm:space-x-0">
            <button
              type="button"
              onClick={() => void unlink()}
              disabled={busy}
              className="inline-flex min-h-10 items-center justify-center rounded-lg bg-destructive px-4 text-sm font-semibold text-destructive-foreground transition hover:brightness-110 disabled:opacity-60"
            >
              {busy ? "در حال قطع…" : "قطع اتصال"}
            </button>
            <AlertDialogCancel disabled={busy} className="mt-0 min-h-10">
              انصراف
            </AlertDialogCancel>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </section>
  );
}

/**
 * BUG-081: the monthly activity alert is set on «هشدارها», with or without a messenger. This page only points there,
 * and only while the alert is on.
 */
function MonthlyAlertPointer() {
  if (!useMonthlyActivityAlertAvailable()) return null;
  return (
    <p className="mt-6 border-t border-hairline pt-5 text-sm leading-7 text-muted-foreground">
      تنظیم هشدار گزارش تولید و فروش ماهانه در صفحهٔ{" "}
      <Link to="/alerts" className="text-emerald underline">
        «{ALERTS_TITLE}»
      </Link>{" "}
      است.
    </p>
  );
}

function Feature({
  icon: Icon,
  title,
  children,
}: {
  icon: typeof Bot;
  title: string;
  children: React.ReactNode;
}) {
  return (
    <li className="flex gap-3">
      <span className="flex size-9 shrink-0 items-center justify-center rounded-xl bg-emerald-soft/70 text-emerald">
        <Icon className="size-4" aria-hidden="true" />
      </span>
      <span className="min-w-0">
        <span className="block text-sm font-semibold text-foreground">{title}</span>
        <span className="mt-0.5 block text-xs leading-6 text-muted-foreground">{children}</span>
      </span>
    </li>
  );
}
