import {
  Bell,
  BellRing,
  Bot,
  ChevronDown,
  CircleHelp,
  GraduationCap,
  Headset,
  LogOut,
  Mail,
  Send,
  Sparkles,
  UserRound,
  Wallet,
} from "lucide-react";
import type { ReactNode } from "react";
import { createRoot } from "react-dom/client";
import "../../../../styles.css";

// Feature 186 change «telegram-connect-illustrated»: the Sapio screens of the Telegram connect steps, redrawn with the
// app's own classes and a neutral user, so the guide pictures carry no real person's name, email or credit.
// ?theme=light|dark. Rendered to public/guide/telegram/ by scripts/telegram-guide-pictures.browser.mjs.
const params = new URLSearchParams(window.location.search);
if (params.get("theme") === "light") document.documentElement.classList.add("light");

const HIGHLIGHT = "ring-2 ring-emerald ring-offset-2 ring-offset-surface bg-emerald-soft/60";
const ITEM = "flex min-h-9 items-center gap-2.5 rounded-lg px-2.5 text-[13px] text-foreground";
const NAME = "کاربر ساپیو";
const EMAIL = "you@example.com";

function Avatar() {
  return (
    <span className="flex size-9 shrink-0 items-center justify-center rounded-full bg-emerald-soft text-sm font-semibold text-emerald ring-1 ring-emerald/30">
      ک
    </span>
  );
}

function Who({ bold }: { bold?: boolean }) {
  return (
    <span className="min-w-0 flex-1">
      <span
        className={`block truncate text-sm text-foreground ${bold ? "font-semibold" : "font-medium"}`}
      >
        {NAME}
      </span>
      <span dir="ltr" className="block truncate text-right text-[11px] text-muted-foreground">
        {EMAIL}
      </span>
    </span>
  );
}

function Item({
  icon: Icon,
  children,
  active,
}: {
  icon: typeof Bell;
  children: ReactNode;
  active?: boolean;
}) {
  return (
    <div className={`${ITEM} ${active ? HIGHLIGHT : ""}`}>
      <Icon
        className={`size-4 ${active ? "text-emerald" : "text-muted-foreground"}`}
        aria-hidden="true"
      />
      <span className={`flex-1 ${active ? "font-semibold" : ""}`}>{children}</span>
    </div>
  );
}

/** Steps 1–2: the account button at the foot of the sidebar and the menu it opens, «اتصال تلگرام» marked. */
function MenuPicture() {
  return (
    <div data-picture="menu" className="w-[300px] bg-background p-4">
      <div className="w-64 rounded-2xl border border-hairline bg-surface p-1.5 text-right shadow-2xl">
        <div className="flex items-center gap-2.5 px-2.5 py-2">
          <Avatar />
          <Who bold />
        </div>
        <div className="mx-1 mb-1 flex items-center justify-between gap-2 rounded-lg bg-background/70 px-2.5 py-2 text-[12px]">
          <span className="flex items-center gap-1.5 text-muted-foreground">
            <Wallet className="size-3.5" aria-hidden="true" />
            اعتبار هوش مصنوعی
          </span>
          <span className="font-fanum font-semibold tabular-nums text-foreground">
            ۱٬۲۰۰ از ۲٬۶۰۰
          </span>
        </div>
        <div className="-mx-1.5 my-1 h-px bg-hairline" />
        <div className="space-y-1">
          <Item icon={UserRound}>پروفایل حساب</Item>
          <Item icon={Mail}>پیام‌ها</Item>
          <Item icon={Bell}>هشدارها</Item>
          <Item icon={CircleHelp}>راهنمای ساپیو</Item>
          <Item icon={Headset}>پشتیبانی و ارتباط با ما</Item>
          <Item icon={Send} active>
            اتصال تلگرام
          </Item>
          <Item icon={GraduationCap}>تمرین اختیار معامله</Item>
        </div>
        <div className="-mx-1.5 my-1 h-px bg-hairline" />
        <div className={`${ITEM} text-rose`}>
          <LogOut className="size-4" aria-hidden="true" />
          خروج از حساب
        </div>
      </div>
      <div className="mt-3 w-64 rounded-xl border border-hairline bg-surface">
        <div className="flex w-full items-center gap-2.5 rounded-xl px-2 py-2 text-right ring-2 ring-emerald/60">
          <Avatar />
          <Who />
          <ChevronDown className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
        </div>
      </div>
    </div>
  );
}

function CardHead() {
  return (
    <>
      <h1 className="text-lg font-bold">اتصال حساب تلگرام</h1>
      <p className="mt-2 text-sm leading-7 text-muted-foreground">
        تلگرام فقط یک مسیر دسترسی است و حساب، اعتبار و سابقه شما همان حساب فعلی باقی می‌ماند.
      </p>
    </>
  );
}

/** Step 3: the «اتصال به تلگرام» page before a link exists. */
function ConnectPicture() {
  return (
    <div data-picture="connect" className="w-[600px] bg-background p-4">
      <div className="rounded-2xl border border-border bg-surface p-6 text-right">
        <CardHead />
        <div className={`mt-5 inline-block rounded-lg ${HIGHLIGHT} bg-transparent`}>
          <span className="block rounded-lg bg-emerald px-4 py-2.5 text-sm font-semibold text-primary-foreground">
            اتصال به تلگرام
          </span>
        </div>
        <div className="mt-6 border-t border-hairline pt-5">
          <h2 className="text-base font-semibold">در تلگرام چه دریافت می‌کنید</h2>
          <ul className="mt-3 space-y-3">
            <Feature icon={Bot} title="پرسش از ساپیو در ربات">
              همان پرسش‌های سایت را در ربات بفرستید؛ پاسخ با همان داده‌ها و در صورت نیاز همراه با
              نمودار برمی‌گردد.
            </Feature>
            <Feature icon={BellRing} title="هشدار اطلاعیه‌های کدال">
              انتشار صورت مالی یا گزارش ماهانهٔ نمادهای انتخابی، با پیام تلگرام به شما اطلاع داده
              می‌شود.
            </Feature>
            <Feature icon={Sparkles} title="خلاصهٔ هوشمند اطلاعیه">
              اگر برای یک نماد فعالش کنید، خلاصهٔ کوتاهی از اطلاعیه هم همراه پیام می‌آید.
            </Feature>
          </ul>
        </div>
      </div>
    </div>
  );
}

/** Step 4: the one-time link and its «باز کردن ربات تلگرام» button. */
function LinkPicture() {
  return (
    <div data-picture="link" className="w-[600px] bg-background p-4">
      <div className="rounded-2xl border border-border bg-surface p-6 text-right">
        <CardHead />
        <div className="mt-5 space-y-3">
          <p className="text-sm text-muted-foreground">
            این پیوند یک‌بارمصرف است و در <span className="font-fanum">۱۵:۱۸:۱۴</span> منقضی می‌شود.
          </p>
          <div className={`rounded-lg ${HIGHLIGHT} bg-transparent`}>
            <span className="block rounded-lg bg-emerald px-4 py-2.5 text-center text-sm font-semibold text-primary-foreground">
              باز کردن ربات تلگرام
            </span>
          </div>
          <span className="block text-sm text-muted-foreground">ساخت پیوند جدید</span>
        </div>
      </div>
    </div>
  );
}

function Feature({
  icon: Icon,
  title,
  children,
}: {
  icon: typeof Bot;
  title: string;
  children: ReactNode;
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

createRoot(document.getElementById("root")!).render(
  <main dir="rtl" className="flex flex-col items-start gap-6 bg-background p-4 text-foreground">
    <MenuPicture />
    <ConnectPicture />
    <LinkPicture />
  </main>,
);
