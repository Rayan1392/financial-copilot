import { Link } from "@tanstack/react-router";
import { useQuery } from "@tanstack/react-query";
import { useEffect, useState } from "react";
import {
  Bell,
  ChevronDown,
  BookOpenText,
  ChartLine,
  ChartPie,
  Compass,
  GraduationCap,
  Headset,
  LifeBuoy,
  LogOut,
  Mail,
  MessagesSquare,
  MessageSquareText,
  Umbrella,
  Settings,
  UserRound,
  Wallet,
  type LucideIcon,
} from "lucide-react";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuGroup,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuPortal,
  DropdownMenuSeparator,
  DropdownMenuSub,
  DropdownMenuSubContent,
  DropdownMenuSubTrigger,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import {
  getOwnProfile,
  getStoredAuthenticatedUser,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import {
  HELP_ASSISTANT_ENTRY_TITLE,
  HELP_HUB_TITLE,
  visibleHelpHubGroups,
  type HelpHubIcon,
} from "@/lib/help-hub/entries";
import { MESSENGERS_TITLE } from "@/lib/messengers/wording";
import { CURRENT_RELEASE } from "@/lib/release-notes/release-history";
import { ReleaseVersionText } from "@/components/release-notes/release-version-link";
import { officialDisplayName } from "@/lib/profile-display-name";
import { OWN_PROFILE_QUERY_KEY } from "@/lib/workspace/query-keys";
import { HelpAssistantDesktopSheet } from "./help-assistant/help-assistant-entry";
import { useHelpAssistantAvailable } from "@/lib/help-assistant/use-help-assistant";
import { useUnreadMessages } from "./in-app-message-queries";
import { ALERTS_TITLE, useMonthlyActivityAlertAvailable } from "./monthly-activity-alert-queries";

const HUB_ICONS: Record<HelpHubIcon, LucideIcon> = {
  "product-guide": Compass,
  "market-guide": BookOpenText,
  "options-guide": ChartLine,
  "hedge-guide": Umbrella,
  "funds-guide": ChartPie,
  practice: GraduationCap,
  support: Headset,
};

const ITEM_CLASS =
  "flex min-h-9 cursor-pointer items-center gap-2.5 rounded-lg px-2.5 text-[13px] focus:bg-emerald-soft/50 focus:text-foreground";

/**
 * The always-available account entry point of the desktop shell: avatar, name/email, remaining credit and the
 * account destinations (profile, messengers, the Feature 203 «راهنما و پشتیبانی» sub-menu, admin) plus sign-out. It does not depend on a TahlilApp display name
 * (the header chip hides without one), so the profile page is always reachable.
 */
export function AccountMenu({
  variant,
  creditSummary,
  showAdmin,
  showPractice,
  onSignOut,
}: {
  variant: "full" | "rail";
  /** Already formatted remaining-credit text, e.g. «۶۶۴ از ۲٬۶۰۰»; omitted while unknown. */
  creditSummary?: string | null;
  showAdmin: boolean;
  /** Feature 174: the option practice is switched on. */
  showPractice?: boolean;
  onSignOut: () => void;
}) {
  const [email, setEmail] = useState<string | null>(null);
  const unread = useUnreadMessages();
  const showAlerts = useMonthlyActivityAlertAvailable();
  const showAssistant = useHelpAssistantAvailable();
  const [assistantOpen, setAssistantOpen] = useState(false);
  const groups = visibleHelpHubGroups({ practice: showPractice === true });
  useEffect(() => {
    const update = () => setEmail(getStoredAuthenticatedUser()?.email ?? null);
    update();
    return subscribeToAuthChanges(update);
  }, []);
  // Same query as the header chip, so both share one cached request.
  const { data: displayName } = useQuery({
    queryKey: OWN_PROFILE_QUERY_KEY,
    queryFn: getOwnProfile,
    select: (profile) => officialDisplayName(profile.displayName),
    staleTime: Infinity,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
  const primary = displayName ?? "حساب کاربری";
  const initial = Array.from(displayName ?? email ?? "؟")[0]?.toUpperCase() ?? "؟";
  const avatar = (size: string) => (
    <span
      aria-hidden="true"
      className={`relative flex ${size} shrink-0 items-center justify-center rounded-full bg-emerald-soft text-sm font-semibold text-emerald ring-1 ring-emerald/30`}
    >
      {initial}
      {unread.count > 0 && (
        <span className="absolute -end-0.5 -top-0.5 size-2.5 rounded-full bg-emerald ring-2 ring-background" />
      )}
    </span>
  );

  return (
    <>
      <DropdownMenu dir="rtl">
        <DropdownMenuTrigger asChild>
          {variant === "full" ? (
            <button
              type="button"
              className="flex w-full items-center gap-2.5 rounded-xl px-2 py-2 text-right transition hover:bg-white/5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 data-[state=open]:bg-white/5"
              aria-label={`منوی حساب: ${primary}${unread.count ? `، ${unread.label} پیام خوانده‌نشده` : ""}`}
            >
              {avatar("size-9")}
              <span className="min-w-0 flex-1">
                <span className="block truncate text-sm font-medium text-foreground">
                  {primary}
                </span>
                {email && (
                  <span
                    dir="ltr"
                    className="block truncate text-right text-[11px] text-muted-foreground"
                  >
                    {email}
                  </span>
                )}
              </span>
              <ChevronDown className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
            </button>
          ) : (
            <button
              type="button"
              className="flex size-11 items-center justify-center rounded-xl transition hover:bg-white/5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 data-[state=open]:bg-white/5"
              aria-label={`منوی حساب: ${primary}${unread.count ? `، ${unread.label} پیام خوانده‌نشده` : ""}`}
              title="حساب کاربری"
            >
              {avatar("size-8")}
            </button>
          )}
        </DropdownMenuTrigger>
        <DropdownMenuContent
          side={variant === "full" ? "top" : "left"}
          align={variant === "full" ? "start" : "end"}
          sideOffset={8}
          className="w-64 rounded-2xl border-hairline bg-surface p-1.5 text-right shadow-2xl"
        >
          <DropdownMenuLabel className="flex items-center gap-2.5 px-2.5 py-2 font-normal">
            {avatar("size-9")}
            <span className="min-w-0 flex-1">
              <span className="block truncate text-sm font-semibold text-foreground">
                {primary}
              </span>
              {email && (
                <span
                  dir="ltr"
                  className="block truncate text-right text-[11px] text-muted-foreground"
                >
                  {email}
                </span>
              )}
            </span>
          </DropdownMenuLabel>
          {creditSummary && (
            // Links to the account page: plan, expiry, purchases and how to top up (purchase stays text-only, D-Q6).
            <DropdownMenuItem
              asChild
              className="mx-1 mb-1 flex cursor-pointer items-center justify-between gap-2 rounded-lg bg-background/70 px-2.5 py-2 text-[12px] focus:bg-emerald-soft/50"
            >
              <Link
                to="/profile"
                aria-label={`اعتبار هوش مصنوعی: ${creditSummary}. مشاهدهٔ اشتراک و خریدها`}
              >
                <span className="flex items-center gap-1.5 text-muted-foreground">
                  <Wallet className="size-3.5" aria-hidden="true" />
                  اعتبار هوش مصنوعی
                </span>
                <span className="font-semibold tabular-nums font-fanum text-foreground">
                  {creditSummary}
                </span>
              </Link>
            </DropdownMenuItem>
          )}
          <DropdownMenuSeparator className="bg-hairline" />
          <DropdownMenuItem asChild className={ITEM_CLASS}>
            <Link to="/profile">
              <UserRound className="size-4 text-muted-foreground" aria-hidden="true" />
              پروفایل حساب
            </Link>
          </DropdownMenuItem>
          <DropdownMenuItem asChild className={ITEM_CLASS}>
            <Link to="/messages">
              <Mail className="size-4 text-muted-foreground" aria-hidden="true" />
              <span className="flex-1">پیام‌ها</span>
              {unread.count > 0 && (
                <span
                  aria-label={`${unread.label} پیام خوانده‌نشده`}
                  className="rounded-full bg-emerald-soft px-2 text-emerald"
                >
                  {unread.label}
                </span>
              )}
            </Link>
          </DropdownMenuItem>
          {showAlerts && (
            <DropdownMenuItem asChild className={ITEM_CLASS}>
              <Link to="/alerts">
                <Bell className="size-4 text-muted-foreground" aria-hidden="true" />
                {ALERTS_TITLE}
              </Link>
            </DropdownMenuItem>
          )}
          <DropdownMenuItem asChild className={ITEM_CLASS}>
            <Link to="/messengers">
              <MessagesSquare className="size-4 text-muted-foreground" aria-hidden="true" />
              {MESSENGERS_TITLE}
            </Link>
          </DropdownMenuItem>
          <DropdownMenuSub>
            <DropdownMenuSubTrigger
              className={`${ITEM_CLASS} data-[state=open]:bg-emerald-soft/50 [&>svg:last-child]:rotate-180 [&>svg:last-child]:text-muted-foreground`}
            >
              <LifeBuoy className="size-4 text-muted-foreground" aria-hidden="true" />
              <span className="flex-1">{HELP_HUB_TITLE}</span>
            </DropdownMenuSubTrigger>
            <DropdownMenuPortal>
              <DropdownMenuSubContent
                sideOffset={6}
                className="w-60 rounded-2xl border-hairline bg-surface p-1.5 text-right shadow-2xl"
              >
                {groups.map((group, index) => (
                  <DropdownMenuGroup key={group.id} aria-label={group.title}>
                    {index > 0 && <DropdownMenuSeparator className="bg-hairline" />}
                    <DropdownMenuLabel className="px-2.5 pt-1.5 pb-0.5 text-[11px] font-semibold text-muted-foreground">
                      {group.title}
                    </DropdownMenuLabel>
                    {index === 0 && showAssistant && (
                      <DropdownMenuItem
                        className={ITEM_CLASS}
                        onSelect={() => setAssistantOpen(true)}
                      >
                        <MessageSquareText
                          className="size-4 text-muted-foreground"
                          aria-hidden="true"
                        />
                        {HELP_ASSISTANT_ENTRY_TITLE}
                      </DropdownMenuItem>
                    )}
                    {group.entries.map((entry) => {
                      const Icon = HUB_ICONS[entry.icon];
                      return (
                        <DropdownMenuItem key={entry.id} asChild className={ITEM_CLASS}>
                          <Link {...entry.desktop} data-testid={`help-hub-${entry.id}`}>
                            <Icon className="size-4 text-muted-foreground" aria-hidden="true" />
                            {entry.title}
                          </Link>
                        </DropdownMenuItem>
                      );
                    })}
                  </DropdownMenuGroup>
                ))}
              </DropdownMenuSubContent>
            </DropdownMenuPortal>
          </DropdownMenuSub>
          {showAdmin && (
            <DropdownMenuItem asChild className={ITEM_CLASS}>
              <Link to="/admin">
                <Settings className="size-4 text-muted-foreground" aria-hidden="true" />
                پنل مدیریت
              </Link>
            </DropdownMenuItem>
          )}
          <DropdownMenuSeparator className="bg-hairline" />
          <DropdownMenuItem
            onSelect={onSignOut}
            className={`${ITEM_CLASS} text-rose focus:bg-rose/10 focus:text-rose`}
          >
            <LogOut className="size-4" aria-hidden="true" />
            خروج از حساب
          </DropdownMenuItem>
          {CURRENT_RELEASE && (
            // Feature 213: the version moved here from under the home composer, where it meant nothing to most users.
            <DropdownMenuItem
              asChild
              className="mt-1 flex cursor-pointer justify-center rounded-lg px-2.5 py-1.5 text-[11px] text-muted-foreground focus:bg-emerald-soft/50 focus:text-foreground"
            >
              <Link to="/releases" data-testid="account-menu-release">
                <ReleaseVersionText version={CURRENT_RELEASE.version} />
              </Link>
            </DropdownMenuItem>
          )}
        </DropdownMenuContent>
      </DropdownMenu>
      <HelpAssistantDesktopSheet open={assistantOpen} onOpenChange={setAssistantOpen} />
    </>
  );
}
