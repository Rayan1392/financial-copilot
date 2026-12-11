import { createFileRoute, Link } from "@tanstack/react-router";
import { useEffect, useRef, useState } from "react";
import { AuthScreen } from "@/routes/auth";
import {
  FinancialCopilotAuthError,
  getAuthenticatedUser,
  linkTelegramFromMiniApp,
  signInWithTelegramMiniApp,
} from "@/integrations/financial-copilot/auth";
import {
  captureTelegramLaunch,
  currentInitData,
  loadTelegramWebApp,
  miniAppDestination,
} from "@/lib/telegram-mini-app/telegram-mini-app";
import { NOINDEX_ROBOTS } from "@/lib/seo/head";

/**
 * Feature 200: the Telegram Mini App's entry (BotFather URL `https://sapioai.ir/tg`). A Telegram-linked account is
 * signed in from the signed initData; anyone else signs in with email and password and can then link this Telegram
 * account in one tap. Never indexed.
 */
export const Route = createFileRoute("/tg")({
  validateSearch: (search: Record<string, unknown>): { redirect?: string; link?: "1" } => ({
    redirect: typeof search.redirect === "string" ? search.redirect : undefined,
    link: search.link === "1" ? "1" : undefined,
  }),
  head: () => ({
    meta: [
      { title: "ساپیو در تلگرام" },
      { name: "robots", content: NOINDEX_ROBOTS },
      { name: "referrer", content: "no-referrer" },
    ],
  }),
  component: TelegramMiniAppEntry,
});

export const TELEGRAM_BOT_URL = "https://t.me/financialcopilot_bot";

type EntryState =
  | { kind: "working" }
  | { kind: "outside-telegram" }
  | { kind: "sign-in"; reason: "not-linked" | "expired" | "unavailable" }
  | { kind: "offer-link" }
  | { kind: "linked"; botCanWrite: boolean | null }
  | { kind: "link-failed"; conflict: boolean };

function TelegramMiniAppEntry() {
  const { redirect, link } = Route.useSearch();
  const [state, setState] = useState<EntryState>({ kind: "working" });
  const started = useRef(false);
  const destination = miniAppDestination(redirect, null);

  useEffect(() => {
    // StrictMode runs effects twice in development; sign in only once.
    if (started.current) return;
    started.current = true;
    void (async () => {
      if (!captureTelegramLaunch(window.location)) {
        setState({ kind: "outside-telegram" });
        return;
      }
      // Drop the signed launch data from the address bar; it stays in this WebView's sessionStorage only.
      if (window.location.hash)
        window.history.replaceState(null, "", window.location.pathname + window.location.search);
      await loadTelegramWebApp();
      const signedIn = (await getAuthenticatedUser().catch(() => null)) !== null;
      if (signedIn) {
        if (link === "1") setState({ kind: "offer-link" });
        else window.location.replace(destination);
        return;
      }
      const initData = currentInitData();
      if (!initData) {
        setState({ kind: "sign-in", reason: "expired" });
        return;
      }
      try {
        const { startParameter } = await signInWithTelegramMiniApp(initData);
        window.location.replace(miniAppDestination(redirect, startParameter));
      } catch (error: unknown) {
        const type = error instanceof FinancialCopilotAuthError ? (error.type ?? "") : "";
        const status = error instanceof FinancialCopilotAuthError ? error.status : 0;
        setState({
          kind: "sign-in",
          reason: type.endsWith("/telegram-not-linked")
            ? "not-linked"
            : status === 401
              ? "expired"
              : "unavailable",
        });
      }
    })();
  }, [destination, link, redirect]);

  async function linkThisTelegram() {
    const initData = currentInitData();
    if (!initData) {
      setState({ kind: "link-failed", conflict: false });
      return;
    }
    setState({ kind: "working" });
    try {
      const result = await linkTelegramFromMiniApp(initData);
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
        <MiniAppSignInIntro reason={state.reason} />
        <AuthScreen
          fillScreen={false}
          redirect={`/tg?link=1${redirect ? `&redirect=${encodeURIComponent(destination)}` : ""}`}
        />
      </div>
    );
  }

  return (
    <main dir="rtl" className="flex min-h-dvh items-center justify-center bg-background p-6">
      <section className="w-full max-w-md rounded-2xl border border-border bg-surface p-6 text-right">
        {state.kind === "working" && (
          <p className="text-sm text-muted-foreground">در حال ورود به ساپیو…</p>
        )}

        {state.kind === "outside-telegram" && (
          <>
            <h1 className="text-lg font-bold">این صفحه برای تلگرام است</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              ساپیو را داخل تلگرام از ربات ساپیو با دکمهٔ «Open App» باز کنید، یا همین‌جا در مرورگر
              وارد شوید.
            </p>
            <a
              href={TELEGRAM_BOT_URL}
              className="mt-5 block w-full rounded-lg bg-emerald px-4 py-2.5 text-center text-sm font-semibold text-primary-foreground"
            >
              باز کردن ربات ساپیو
            </a>
            <Link
              to="/chat"
              className="mt-3 block w-full rounded-lg border border-border px-4 py-2.5 text-center text-sm"
            >
              ادامه در مرورگر
            </Link>
          </>
        )}

        {state.kind === "offer-link" && (
          <>
            <h1 className="text-lg font-bold">این تلگرام را به حساب ساپیو وصل کنیم؟</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              با اتصال، دفعهٔ بعد ساپیو داخل تلگرام بدون ایمیل و گذرواژه باز می‌شود، پرسش‌ها را در
              ربات هم می‌توانید بفرستید و هشدارها در تلگرام می‌آیند.
            </p>
            <button
              type="button"
              onClick={() => void linkThisTelegram()}
              className="mt-5 w-full rounded-lg bg-emerald px-4 py-2.5 text-sm font-semibold text-primary-foreground"
            >
              وصل کردن این تلگرام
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
            <h1 className="text-lg font-bold">تلگرام شما وصل شد</h1>
            <p className="mt-3 text-sm leading-7 text-muted-foreground">
              از این پس ساپیو داخل تلگرام خودکار وارد حساب شما می‌شود.
              {state.botCanWrite === false &&
                " برای گرفتن هشدارها در تلگرام، یک بار در ربات ساپیو دکمهٔ START را بزنید."}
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
                ? "این حساب ساپیو یا این تلگرام قبلاً به حساب دیگری وصل شده است. اتصال قبلی را از «اتصال تلگرام» در حساب ساپیو بردارید و دوباره امتحان کنید."
                : "اطلاعات تلگرام منقضی شده است. ساپیو را ببندید و دوباره از دکمهٔ «Open App» باز کنید."}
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

/** What the Telegram user needs before the password form; the two ways to prepare an account. */
function MiniAppSignInIntro({ reason }: { reason: "not-linked" | "expired" | "unavailable" }) {
  return (
    <section className="mx-auto max-w-sm px-6 pt-[max(1.5rem,env(safe-area-inset-top))] text-right">
      <h1 className="text-base font-bold text-foreground">ورود به ساپیو در تلگرام</h1>
      {reason === "expired" ? (
        <p className="mt-2 text-xs leading-6 text-gold">
          اطلاعات ورود تلگرام منقضی شده است. ساپیو را ببندید و دوباره از دکمهٔ «Open App» باز کنید،
          یا با ایمیل و گذرواژه وارد شوید.
        </p>
      ) : reason === "unavailable" ? (
        <p className="mt-2 text-xs leading-6 text-muted-foreground">
          ورود خودکار با تلگرام الان در دسترس نیست؛ با ایمیل و گذرواژه وارد شوید.
        </p>
      ) : (
        <p className="mt-2 text-xs leading-6 text-muted-foreground">
          این تلگرام هنوز به حساب ساپیو وصل نیست.
        </p>
      )}
      <div className="mt-3 rounded-xl border border-border bg-surface p-4 text-xs leading-6 text-muted-foreground">
        <p className="font-semibold text-foreground">
          برای ورود یکی از این دو کار را یک بار انجام دهید:
        </p>
        <ol className="mt-2 list-decimal space-y-1 pr-4">
          <li>
            ساپیو را از تحلیل‌اپ باز کنید و در منوی حساب «اتصال تلگرام» را بزنید. پس از آن ساپیو
            داخل تلگرام خودکار وارد می‌شود.
          </li>
          <li>
            ساپیو را از تحلیل‌اپ باز کنید و در «پروفایل حساب» ایمیل خود را ثبت و تأیید کنید و
            گذرواژه بگذارید؛ سپس همین‌جا وارد شوید.
          </li>
        </ol>
        <Link to="/guide" hash="telegram-mini-app" className="mt-2 inline-block text-emerald">
          راهنمای کامل
        </Link>
      </div>
    </section>
  );
}
