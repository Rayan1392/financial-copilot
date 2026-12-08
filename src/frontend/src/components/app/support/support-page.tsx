import { Link, useRouter } from "@tanstack/react-router";
import { Lifebuoy } from "@phosphor-icons/react/dist/csr/Lifebuoy";
import { ArrowRight } from "lucide-react";
import { useState } from "react";
import { HelpAssistantEmbed } from "@/components/app/help-assistant/help-assistant-entry";
import { SapioMark } from "@/components/app/sapio-mark";
import { ThemeToggle } from "@/components/app/theme-toggle";
import { isAuthenticated } from "@/integrations/financial-copilot/auth";
import { clientMobileRedirectTarget } from "@/lib/experience/client";
import { SUPPORT_TITLE, type SupportSource } from "@/lib/support/channels";
import { SupportChannelCards, SupportGuideHint, SupportSafetyNote } from "./support-channels";

/**
 * Feature 192: the public «پشتیبانی و ارتباط با ما» page. Guests open it too; «ثبت درخواست» opens the messages page
 * with the new-request dialog (sign-in first for a guest).
 */
export function SupportPage({ source }: { source?: SupportSource }) {
  const router = useRouter();
  const [error, setError] = useState("");
  const mobile = source === "mobile";

  async function startRequest() {
    setError("");
    const phone = mobile || clientMobileRedirectTarget("/chat") === "/m";
    const target = phone ? "/m/account/messages?new=1" : "/messages?new=1";
    try {
      if (!(await isAuthenticated())) {
        await router.navigate({ to: "/auth", search: { redirect: target } });
        return;
      }
      await router.navigate({ href: target });
    } catch {
      setError("باز کردن پیام‌ها ممکن نشد. دوباره تلاش کنید.");
    }
  }

  return (
    <main dir="rtl" className="min-h-screen bg-background text-foreground">
      <div className="mx-auto max-w-4xl px-4 pb-10 sm:px-8">
        <div className="flex min-h-17 items-center justify-between gap-3">
          <Link
            to={mobile ? "/m/account" : source === "desktop" ? "/chat" : "/"}
            className="flex min-h-11 items-center gap-2 rounded-xl text-sm font-semibold focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            <ArrowRight className="size-4" aria-hidden="true" />
            <SapioMark className="size-8 text-emerald" />
            بازگشت به ساپیو
          </Link>
          <ThemeToggle />
        </div>

        <header className="rounded-3xl border border-emerald/20 bg-linear-to-bl from-emerald-soft via-surface to-surface p-5 sm:p-8">
          <div className="flex items-center gap-3">
            <span className="flex size-12 shrink-0 items-center justify-center rounded-2xl bg-emerald-soft text-emerald">
              <Lifebuoy weight="duotone" className="size-7" aria-hidden="true" />
            </span>
            <h1 className="text-2xl leading-tight font-bold sm:text-4xl">{SUPPORT_TITLE}</h1>
          </div>
          <p className="mt-3 max-w-prose leading-8 text-muted-foreground">
            پرسش، مشکل یا پیشنهادی دارید؟ از هر راهی که برایتان راحت‌تر است با تیم ساپیو در ارتباط
            باشید.
          </p>
        </header>

        <div className="mt-6">
          <HelpAssistantEmbed
            mobile={mobile}
            returnTo={`/support${source ? `?source=${source}` : ""}`}
          />
        </div>

        <section className="mt-6" aria-label="راه‌های ارتباط">
          <SupportChannelCards onStartRequest={() => void startRequest()} />
          {error && (
            <p role="alert" className="mt-2 text-sm text-destructive">
              {error}
            </p>
          )}
        </section>
        <div className="mt-4 grid gap-3 md:grid-cols-2">
          <SupportGuideHint source={source} />
          <SupportSafetyNote />
        </div>
      </div>
    </main>
  );
}
