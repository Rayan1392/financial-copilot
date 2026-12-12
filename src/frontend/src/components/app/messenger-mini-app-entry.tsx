import { Link } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import { AuthScreen } from "@/routes/auth";
import {
  FinancialCopilotAuthError,
  getAuthenticatedUser,
  linkFromMiniApp,
  signInWithMiniApp,
} from "@/integrations/financial-copilot/auth";
import {
  captureTelegramLaunch,
  currentInitData,
  loadTelegramWebApp,
  miniAppDestination,
} from "@/lib/telegram-mini-app/telegram-mini-app";
import {
  BALE_BOT_URL,
  BALE_ENTRY_PATH,
  baleClientSupported,
  currentBaleInitData,
  isBaleMiniApp,
  loadBaleWebApp,
  readBaleLaunchInitData,
  rememberBaleLaunch,
} from "@/lib/messenger-mini-app/bale-mini-app";
import type { MiniAppMessenger } from "@/lib/messenger-mini-app/messenger-mini-app";

export const TELEGRAM_BOT_URL = "https://t.me/financialcopilot_bot";

/** What the entry learned about the WebView it runs in. */
type Launch = { inside: boolean; outdatedClient: boolean };

/** Everything that differs between the Telegram (`/tg`) and the Bale (`/bale`) entry; the screens are shared. */
interface MessengerEntryConfig {
  messenger: MiniAppMessenger;
  /** «تلگرام» / «بله» */
  name: string;
  entryPath: string;
  botUrl: string;
  botLabel: string;
  /** The button in the messenger that opens Sapio. */
  openButton: string;
  /** Where the web account links this messenger. */
  linkSection: string;
  guideHash: string;
  prepare(): Promise<Launch>;
  initData(): string | null;
}

/** Drops the signed launch data from the address bar; it stays in this WebView's sessionStorage only. */
function dropLaunchHash() {
  if (window.location.hash)
    window.history.replaceState(null, "", window.location.pathname + window.location.search);
}

const CONFIGS: Record<MiniAppMessenger, MessengerEntryConfig> = {
  telegram: {
    messenger: "telegram",
    name: "تلگرام",
    entryPath: "/tg",
    botUrl: TELEGRAM_BOT_URL,
    botLabel: "باز کردن ربات ساپیو",
    openButton: "«Open App»",
    linkSection: "«اتصال به پیام‌رسان‌ها»",
    guideHash: "telegram-mini-app",
    async prepare() {
      if (!captureTelegramLaunch(window.location)) return { inside: false, outdatedClient: false };
      dropLaunchHash();
      await loadTelegramWebApp();
      return { inside: true, outdatedClient: false };
    },
    initData: currentInitData,
  },
  bale: {
    messenger: "bale",
    name: "بله",
    entryPath: BALE_ENTRY_PATH,
    botUrl: BALE_BOT_URL,
    botLabel: "باز کردن بازوی ساپیو",
    openButton: "«باز کردن ساپیو»",
    linkSection: "«اتصال به پیام‌رسان‌ها»",
    guideHash: "bale",
    async prepare() {
      rememberBaleLaunch(readBaleLaunchInitData(window.location.hash));
      dropLaunchHash();
      // This page is Bale's Mini App URL, so Bale's script is loaded here even before a launch was seen.
      const webApp = await loadBaleWebApp({ force: true });
      rememberBaleLaunch(webApp?.initData);
      if (webApp && !baleClientSupported(webApp)) return { inside: false, outdatedClient: true };
      if (!isBaleMiniApp()) return { inside: false, outdatedClient: false };
      webApp?.ready?.();
      return { inside: true, outdatedClient: false };
    },
    initData: currentBaleInitData,
  },
};

type EntryState =
  | { kind: "working" }
  | { kind: "outside" }
  | { kind: "outdated-client" }
  | { kind: "sign-in"; reason: "not-linked" | "expired" | "unavailable" }
  | { kind: "offer-link" }
  | { kind: "linked"; botCanWrite: boolean | null }
  | { kind: "link-failed"; conflict: boolean };

/**
 * Feature 200/202: the Mini App entry for Telegram (`/tg`) and Bale (`/bale`). A messenger-linked account is signed in
 * from the signed initData; anyone else signs in with email and password and can then link this messenger account in
 * one tap.
 */
export function MessengerMiniAppEntry({
  messenger,
  redirect,
  link,
}: {
  messenger: MiniAppMessenger;
  redirect?: string;
  link?: "1";
}) {
  const config = CONFIGS[messenger];
  const [state, setState] = useState<EntryState>({ kind: "working" });
  const started = useRef(false);
  const destination = miniAppDestination(redirect, null);

  useEffect(() => {
    // StrictMode runs effects twice in development; sign in only once.
    if (started.current) return;
    started.current = true;
    void (async () => {
      const launch = await config.prepare();
      if (!launch.inside) {
        setState({ kind: launch.outdatedClient ? "outdated-client" : "outside" });
        return;
      }
      const signedIn = (await getAuthenticatedUser().catch(() => null)) !== null;
      if (signedIn) {
        if (link === "1") setState({ kind: "offer-link" });
        else window.location.replace(destination);
        return;
      }
      const initData = config.initData();
      if (!initData) {
        setState({ kind: "sign-in", reason: "expired" });
        return;
      }
      try {
        const { startParameter } = await signInWithMiniApp(config.messenger, initData);
        window.location.replace(miniAppDestination(redirect, startParameter));
      } catch (error: unknown) {
        const type = error instanceof FinancialCopilotAuthError ? (error.type ?? "") : "";
        const status = error instanceof FinancialCopilotAuthError ? error.status : 0;
        setState({
          kind: "sign-in",
          reason: type.endsWith(`/${config.messenger}-not-linked`)
            ? "not-linked"
            : status === 401
              ? "expired"
              : "unavailable",
        });
      }
    })();
  }, [config, destination, link, redirect]);

  async function linkThisMessenger() {
    const initData = config.initData();
    if (!initData) {
      setState({ kind: "link-failed", conflict: false });
      return;
    }
    setState({ kind: "working" });
    try {
      const result = await linkFromMiniApp(config.messenger, initData);
      setState({ kind: "linked", botCanWrite: result.botCanWrite });
    } catch (error: unknown) {
      setState({
        kind: "link-failed",
        conflict: error instanceof FinancialCopilotAuthError && error.status === 409,
      });
    }
  }

  if (state.kind === "sign-in") {
    return (
      <div dir="rtl" className="min-h-dvh bg-background">
        <MiniAppSignInIntro config={config} reason={state.reason} />
        <AuthScreen
          fillScreen={false}
          redirect={`${config.entryPath}?link=1${redirect ? `&redirect=${encodeURIComponent(destination)}` : ""}`}
        />
      </div>
    );
  }

  const name = config.name;
  return (
    <main dir="rtl" className="flex min-h-dvh items-center justify-center bg-background p-6">
      <section className="w-full max-w-md rounded-2xl border border-border bg-surface p-6 text-right">
        {state.kind === "working" && (
          <p className="text-sm text-muted-foreground">در حال ورود به ساپیو…</p>
        )}

        {state.kind === "outside" && (
          <>
            <h1 className="text-lg font-bold">این صفحه برای {name} است</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              ساپیو را داخل {name} از {messenger === "bale" ? "بازوی" : "ربات"} ساپیو با دکمهٔ{" "}
              {config.openButton} باز کنید، یا همین‌جا در مرورگر وارد شوید.
            </p>
            <a
              href={config.botUrl}
              className="mt-5 block w-full rounded-lg bg-emerald px-4 py-2.5 text-center text-sm font-semibold text-primary-foreground"
            >
              {config.botLabel}
            </a>
            <Link
              to="/chat"
              className="mt-3 block w-full rounded-lg border border-border px-4 py-2.5 text-center text-sm"
            >
              ادامه در مرورگر
            </Link>
          </>
        )}

        {state.kind === "outdated-client" && (
          <>
            <h1 className="text-lg font-bold">نسخهٔ بله را به‌روز کنید</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              این نسخهٔ بله مینی‌اپ‌ها را کامل پشتیبانی نمی‌کند. بله را از فروشگاه برنامه به‌روز
              کنید و دوباره ساپیو را باز کنید، یا همین‌جا در مرورگر ادامه دهید.
            </p>
            <Link
              to="/chat"
              className="mt-5 block w-full rounded-lg border border-border px-4 py-2.5 text-center text-sm"
            >
              ادامه در مرورگر
            </Link>
          </>
        )}

        {state.kind === "offer-link" && (
          <>
            <h1 className="text-lg font-bold">این {name} را به حساب ساپیو وصل کنیم؟</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              با اتصال، دفعهٔ بعد ساپیو داخل {name} بدون ایمیل و گذرواژه باز می‌شود، پرسش‌ها را در
              {messenger === "bale" ? " بازو" : " ربات"} هم می‌توانید بفرستید و هشدارها در {name}{" "}
              می‌آیند.
            </p>
            <button
              type="button"
              onClick={() => void linkThisMessenger()}
              className="mt-5 w-full rounded-lg bg-emerald px-4 py-2.5 text-sm font-semibold text-primary-foreground"
            >
              وصل کردن این {name}
            </button>
            <button
              type="button"
              onClick={() => window.location.replace(destination)}
              className="mt-3 w-full rounded-lg border border-border px-4 py-2.5 text-sm"
            >
              حالا نه
            </button>
          </>
        )}

        {state.kind === "linked" && (
          <>
            <h1 className="text-lg font-bold">{name} شما وصل شد</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              از این پس ساپیو داخل {name} خودکار وارد حساب شما می‌شود.
              {state.botCanWrite === false &&
                ` برای گرفتن هشدارها در ${name}، یک بار در ${messenger === "bale" ? "بازوی" : "ربات"} ساپیو دکمهٔ START را بزنید.`}
            </p>
            <button
              type="button"
              onClick={() => window.location.replace(destination)}
              className="mt-5 w-full rounded-lg bg-emerald px-4 py-2.5 text-sm font-semibold text-primary-foreground"
            >
              ادامه
            </button>
          </>
        )}

        {state.kind === "link-failed" && (
          <>
            <h1 className="text-lg font-bold">اتصال انجام نشد</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              {state.conflict
                ? `این حساب ساپیو یا این ${name} قبلاً به حساب دیگری وصل شده است. اتصال قبلی را از ${config.linkSection} در حساب ساپیو بردارید و دوباره امتحان کنید.`
                : `اطلاعات ${name} منقضی شده است. ساپیو را ببندید و دوباره از دکمهٔ ${config.openButton} باز کنید.`}
            </p>
            <button
              type="button"
              onClick={() => window.location.replace(destination)}
              className="mt-5 w-full rounded-lg border border-border px-4 py-2.5 text-sm"
            >
              ادامه بدون اتصال
            </button>
          </>
        )}
      </section>
    </main>
  );
}

/** What the messenger user needs before the password form; the two ways to prepare an account. */
function MiniAppSignInIntro({
  config,
  reason,
}: {
  config: MessengerEntryConfig;
  reason: "not-linked" | "expired" | "unavailable";
}) {
  const name = config.name;
  return (
    <section className="mx-auto max-w-sm px-6 pt-[max(1.5rem,env(safe-area-inset-top))] text-right">
      <h1 className="text-base font-bold text-foreground">ورود به ساپیو در {name}</h1>
      {reason === "expired" ? (
        <p className="mt-2 text-xs leading-6 text-gold">
          اطلاعات ورود {name} منقضی شده است. ساپیو را ببندید و دوباره از دکمهٔ {config.openButton}{" "}
          باز کنید، یا با ایمیل و گذرواژه وارد شوید.
        </p>
      ) : reason === "unavailable" ? (
        <p className="mt-2 text-xs leading-6 text-muted-foreground">
          ورود خودکار با {name} الان در دسترس نیست؛ با ایمیل و گذرواژه وارد شوید.
        </p>
      ) : (
        <p className="mt-2 text-xs leading-6 text-muted-foreground">
          این {name} هنوز به حساب ساپیو وصل نیست.
        </p>
      )}
      <div className="mt-3 rounded-xl border border-border bg-surface p-4 text-xs leading-6 text-muted-foreground">
        <p className="font-semibold text-foreground">
          برای ورود یکی از این دو کار را یک بار انجام دهید:
        </p>
        <ol className="mt-2 list-decimal space-y-1 pr-4">
          <li>
            ساپیو را از تحلیل‌اپ باز کنید و در منوی حساب {config.linkSection} را بزنید
            {config.messenger === "bale" ? " و بله را وصل کنید" : ""}. پس از آن ساپیو داخل {name}{" "}
            خودکار وارد می‌شود.
          </li>
          <li>
            ساپیو را از تحلیل‌اپ باز کنید و در «پروفایل حساب» ایمیل خود را ثبت و تأیید کنید و
            گذرواژه بگذارید؛ سپس همین‌جا وارد شوید.
          </li>
        </ol>
        <Link to="/guide" hash={config.guideHash} className="mt-2 inline-block text-emerald">
          راهنمای کامل
        </Link>
      </div>
    </section>
  );
}
