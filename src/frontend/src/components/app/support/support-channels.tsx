import { Link } from "@tanstack/react-router";
import { BookOpenText } from "@phosphor-icons/react/dist/csr/BookOpenText";
import { ChatsCircle } from "@phosphor-icons/react/dist/csr/ChatsCircle";
import { Headset } from "@phosphor-icons/react/dist/csr/Headset";
import { InstagramLogo } from "@phosphor-icons/react/dist/csr/InstagramLogo";
import { ShieldCheck } from "@phosphor-icons/react/dist/csr/ShieldCheck";
import { TelegramLogo } from "@phosphor-icons/react/dist/csr/TelegramLogo";
import { Check, ChevronLeft, Copy, Plus } from "lucide-react";
import { useEffect, useState, type ReactNode } from "react";
import {
  EXTERNAL_LINK,
  INSTAGRAM_SUPPORT,
  TELEGRAM_SUPPORT,
  type SupportSource,
} from "@/lib/support/channels";
import { cn } from "@/lib/utils";

/** Feature 192: the support channel pieces shared by /support, the messages page and the sign-in card. */

type BadgeSize = "sm" | "md" | "lg";
export type SupportChannel = "in-app" | "telegram" | "instagram";

const BADGE_BOX: Record<BadgeSize, string> = {
  sm: "size-8 rounded-lg",
  md: "size-11 rounded-xl",
  lg: "size-14 rounded-2xl",
};
const BADGE_ICON: Record<BadgeSize, string> = { sm: "size-[18px]", md: "size-6", lg: "size-8" };
const BADGE_FILL: Record<SupportChannel, string> = {
  "in-app": "bg-emerald text-primary-foreground",
  telegram: "bg-[#229ED9] text-white",
  instagram: "bg-[linear-gradient(45deg,#F58529_0%,#DD2A7B_55%,#8134AF_100%)] text-white",
};

/** The channel's mark on its brand colour; decorative, the text beside it names the channel. */
export function ChannelBadge({
  channel,
  size = "md",
}: {
  channel: SupportChannel;
  size?: BadgeSize;
}) {
  const icon = BADGE_ICON[size];
  return (
    <span
      aria-hidden="true"
      data-channel={channel}
      className={cn(
        "flex shrink-0 items-center justify-center shadow-sm",
        BADGE_BOX[size],
        BADGE_FILL[channel],
      )}
    >
      {channel === "telegram" ? (
        <TelegramLogo weight="fill" className={icon} />
      ) : channel === "instagram" ? (
        <InstagramLogo weight="bold" className={icon} />
      ) : (
        <ChatsCircle weight="fill" className={icon} />
      )}
    </span>
  );
}

const canCopy = () => typeof navigator !== "undefined" && !!navigator.clipboard?.writeText;

/** `@handle` shown left-to-right, with a copy button where the clipboard is available. */
export function HandleCopy({ handle }: { handle: string }) {
  const [copied, setCopied] = useState(false);
  const [copyable, setCopyable] = useState(false);
  useEffect(() => setCopyable(canCopy()), []);
  useEffect(() => {
    if (!copied) return;
    const timer = window.setTimeout(() => setCopied(false), 2000);
    return () => window.clearTimeout(timer);
  }, [copied]);
  const text = `@${handle}`;

  return (
    <span className="inline-flex max-w-full items-center gap-1 rounded-lg bg-surface-2/80 ps-2 text-[13px]">
      <span dir="ltr" className="truncate py-1 font-mono text-[12.5px] text-foreground">
        {text}
      </span>
      {copyable ? (
        <button
          type="button"
          onClick={() =>
            void navigator.clipboard.writeText(text).then(
              () => setCopied(true),
              () => setCopied(false),
            )
          }
          aria-label={`رونوشت شناسهٔ ${text}`}
          className="flex size-8 items-center justify-center rounded-lg text-muted-foreground hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
        >
          {copied ? (
            <Check className="size-3.5 text-emerald" aria-hidden="true" />
          ) : (
            <Copy className="size-3.5" aria-hidden="true" />
          )}
        </button>
      ) : (
        <span className="w-2" />
      )}
      <span role="status" className="sr-only">
        {copied ? "شناسه رونوشت شد" : ""}
      </span>
    </span>
  );
}

const CTA =
  "inline-flex min-h-11 items-center justify-center gap-2 rounded-xl px-4 text-sm font-semibold transition hover:brightness-110 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-2 focus-visible:ring-offset-background";

function ChannelCard({
  channel,
  title,
  tag,
  subtitle,
  text,
  action,
  secondary,
  highlighted = false,
}: {
  channel: SupportChannel;
  title: string;
  tag?: string;
  subtitle: ReactNode;
  text: string;
  action: ReactNode;
  secondary?: ReactNode;
  highlighted?: boolean;
}) {
  return (
    <article
      aria-label={title}
      className={cn(
        "flex flex-col rounded-2xl border bg-card p-5",
        highlighted ? "border-emerald/35 ring-1 ring-emerald/15" : "border-hairline",
      )}
    >
      <div className="flex items-start gap-3">
        <ChannelBadge channel={channel} />
        <div className="min-w-0 flex-1">
          <div className="flex flex-wrap items-center gap-2">
            <h2 className="text-base font-bold">{title}</h2>
            {tag && (
              <span className="rounded-full bg-emerald-soft px-2 py-0.5 text-[11px] font-semibold emerald-ink-text">
                {tag}
              </span>
            )}
          </div>
          <div className="mt-1.5">{subtitle}</div>
        </div>
      </div>
      <p className="mt-4 flex-1 text-sm leading-7 text-muted-foreground">{text}</p>
      <div className="mt-4 flex flex-wrap items-center gap-x-3 gap-y-2">
        {action}
        {secondary}
      </div>
    </article>
  );
}

/** The three official channels as cards: in-app (recommended), Telegram, Instagram Direct. */
export function SupportChannelCards({ onStartRequest }: { onStartRequest: () => void }) {
  return (
    <div className="grid gap-3 md:grid-cols-3">
      <ChannelCard
        channel="in-app"
        title="پیام در ساپیو"
        tag="پیشنهاد ما"
        subtitle={<p className="text-[13px] text-muted-foreground">داخل حساب ساپیو</p>}
        text="درخواستتان با سابقهٔ حساب ثبت می‌شود و پاسخ را همین‌جا، در «پیام‌ها»، می‌بینید. بدون نیاز به برنامهٔ دیگر."
        action={
          <button
            type="button"
            onClick={onStartRequest}
            className={`${CTA} bg-emerald text-primary-foreground`}
          >
            <Plus className="size-4" aria-hidden="true" />
            ثبت درخواست
          </button>
        }
        highlighted
      />
      <ChannelCard
        channel="telegram"
        title="تلگرام پشتیبانی"
        subtitle={<HandleCopy handle={TELEGRAM_SUPPORT.handle} />}
        text="پرسش کوتاه یا راهنمایی سریع؟ به اکانت پشتیبانی ساپیو در تلگرام پیام بدهید."
        action={
          <a
            href={TELEGRAM_SUPPORT.url}
            {...EXTERNAL_LINK}
            className={`${CTA} bg-[#1878AB] text-white`}
          >
            <TelegramLogo weight="fill" className="size-4" aria-hidden="true" />
            پیام در تلگرام
          </a>
        }
      />
      <ChannelCard
        channel="instagram"
        title="دایرکت اینستاگرام"
        subtitle={<HandleCopy handle={INSTAGRAM_SUPPORT.handle} />}
        text="در دایرکت پیج ساپیو بپرسید؛ آموزش‌ها و امکانات تازه را هم همان‌جا دنبال کنید."
        action={
          <a
            href={INSTAGRAM_SUPPORT.directUrl}
            {...EXTERNAL_LINK}
            className={`${CTA} bg-[linear-gradient(45deg,#D62E6A,#7B33A8)] text-white`}
          >
            <InstagramLogo weight="bold" className="size-4" aria-hidden="true" />
            ارسال دایرکت
          </a>
        }
        secondary={
          <a
            href={INSTAGRAM_SUPPORT.pageUrl}
            {...EXTERNAL_LINK}
            className="inline-flex min-h-11 items-center px-1 text-[13px] font-medium text-muted-foreground underline underline-offset-4 hover:text-foreground focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
          >
            دیدن صفحه
          </a>
        }
      />
    </div>
  );
}

/** Anti-impersonation note: only these channels are official; support never asks for secrets. */
export function SupportSafetyNote() {
  return (
    <div className="flex items-start gap-3 rounded-2xl border border-gold/30 bg-gold/8 p-4 text-sm leading-7">
      <ShieldCheck
        weight="duotone"
        className="mt-0.5 size-6 shrink-0 text-gold"
        aria-hidden="true"
      />
      <p>
        <span className="font-semibold">فقط همین سه راه، رسمی ساپیو هستند.</span>{" "}
        <span className="text-muted-foreground">
          پشتیبانی ساپیو هرگز گذرواژه، کد تأیید یا اطلاعات کارت بانکی شما را نمی‌خواهد. پیش از پیام
          دادن، شناسه را با همین صفحه مقایسه کنید.
        </span>
      </p>
    </div>
  );
}

/** Points to the guide first: many questions are answered there without waiting. */
export function SupportGuideHint({ source }: { source?: SupportSource }) {
  return (
    <Link
      to="/guide"
      search={{ source }}
      className="flex items-center gap-3 rounded-2xl border border-hairline bg-surface p-4 hover:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
    >
      <span className="flex size-11 shrink-0 items-center justify-center rounded-xl bg-valuation/12 text-valuation">
        <BookOpenText weight="duotone" className="size-6" aria-hidden="true" />
      </span>
      <span className="min-w-0 flex-1">
        <span className="block text-sm font-semibold">شاید پاسختان در راهنمای ساپیو باشد</span>
        <span className="mt-0.5 block text-[13px] text-muted-foreground">
          هر امکان کجاست و چطور از آن استفاده کنید؛ بدون انتظار.
        </span>
      </span>
      <ChevronLeft className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
    </Link>
  );
}

/** A pill link to one external channel: badge plus label (the handle by default). */
export function ChannelChip({
  channel,
  label,
  className,
}: {
  channel: Exclude<SupportChannel, "in-app">;
  label?: string;
  className?: string;
}) {
  const telegram = channel === "telegram";
  const handle = telegram ? TELEGRAM_SUPPORT.handle : INSTAGRAM_SUPPORT.handle;
  const name = telegram ? "تلگرام" : "دایرکت اینستاگرام";
  return (
    <a
      href={telegram ? TELEGRAM_SUPPORT.url : INSTAGRAM_SUPPORT.directUrl}
      {...EXTERNAL_LINK}
      aria-label={`پشتیبانی ساپیو در ${name}: @${handle}`}
      className={cn(
        "inline-flex min-h-10 items-center gap-2 rounded-full border border-border bg-card ps-1 pe-3 text-[13px] font-medium hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring",
        className,
      )}
    >
      <ChannelBadge channel={channel} size="sm" />
      {label ?? <span dir="ltr">@{handle}</span>}
    </a>
  );
}

/** Under the user's support conversations: the two other channels, quietly. */
export function SupportChannelStrip() {
  return (
    <div className="flex flex-wrap items-center gap-2 rounded-2xl border border-hairline bg-surface px-3 py-2.5">
      <span className="text-[13px] text-muted-foreground">یا در شبکه‌های اجتماعی بپرسید:</span>
      <ChannelChip channel="telegram" />
      <ChannelChip channel="instagram" />
    </div>
  );
}

/** The user inbox with no conversation yet. */
export function SupportInboxEmpty() {
  return (
    <div className="rounded-2xl border border-border bg-card p-6 text-center">
      <span className="mx-auto flex size-14 items-center justify-center rounded-2xl bg-emerald-soft text-emerald">
        <Headset weight="duotone" className="size-8" aria-hidden="true" />
      </span>
      <h2 className="mt-3 text-base font-bold">از تیم پشتیبانی ساپیو بپرسید</h2>
      <p className="mx-auto mt-1 max-w-md text-sm leading-7 text-muted-foreground">
        «درخواست جدید» را بزنید؛ پاسخ را همین‌جا می‌بینید. اگر راحت‌ترید، در تلگرام یا دایرکت
        اینستاگرام هم پاسخگو هستیم.
      </p>
      <div className="mt-4 flex flex-wrap justify-center gap-2">
        <ChannelChip channel="telegram" className="bg-background" />
        <ChannelChip channel="instagram" className="bg-background" />
      </div>
    </div>
  );
}

/** Sign-in card footer: people who cannot sign in cannot use in-app messages. */
export function SignInSupportLinks() {
  return (
    <div className="mt-5 border-t border-hairline pt-4">
      <p className="text-center text-xs text-muted-foreground">
        مشکل ورود دارید؟ به پشتیبانی پیام بدهید:
      </p>
      <div className="mt-2 flex justify-center gap-2">
        <ChannelChip channel="telegram" label="تلگرام" className="min-h-9 text-xs" />
        <ChannelChip channel="instagram" label="اینستاگرام" className="min-h-9 text-xs" />
      </div>
    </div>
  );
}
