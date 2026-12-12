import { Link } from "@tanstack/react-router";
import { ChatCircleText } from "@phosphor-icons/react";
import { useState } from "react";
import { BottomSheet } from "@/components/mobile/bottom-sheet";
import { APP_BAR_ICON_BUTTON } from "@/components/mobile/app-bar-styles";
import { Sheet, SheetContent, SheetDescription, SheetTitle } from "@/components/ui/sheet";
import { HELP_SUBTITLE, HELP_TITLE } from "@/lib/help-assistant/conversation";
import {
  useHelpAssistantAvailable,
  useHelpAssistantStatus,
} from "@/lib/help-assistant/use-help-assistant";
import { HelpAssistantConversation } from "./help-assistant-conversation";

/**
 * Feature 194 (Gate A D2), desktop: a floating «راهنما» button at the bottom-left of the workspace that opens the
 * helper in a side panel. Hidden while the helper is off or the user is a guest.
 */
export function HelpAssistantLauncher() {
  const { scope, enabled } = useHelpAssistantStatus();
  const [open, setOpen] = useState(false);
  if (!enabled || !scope) return null;
  return (
    <>
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-label={HELP_TITLE}
        className="absolute bottom-28 left-4 z-20 flex h-11 items-center gap-2 rounded-full border border-emerald/30 bg-background/95 px-4 text-sm font-semibold text-emerald shadow-lg backdrop-blur transition-colors hover:bg-emerald-soft focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50"
      >
        <ChatCircleText weight="duotone" className="size-5" aria-hidden="true" />
        راهنما
      </button>
      <HelpAssistantDesktopSheet open={open} onOpenChange={setOpen} />
    </>
  );
}

/** Feature 194 desktop side sheet; Feature 203 also opens it from the account menu. Renders nothing while unavailable. */
export function HelpAssistantDesktopSheet({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const { scope, enabled, remainingToday, starters } = useHelpAssistantStatus();
  if (!enabled || !scope) return null;
  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetContent side="left" dir="rtl" className="flex w-full flex-col gap-0 p-0 sm:max-w-md">
        <div className="border-b border-hairline py-3 pr-12 pl-4">
          <SheetTitle className="text-base font-bold">{HELP_TITLE}</SheetTitle>
          <SheetDescription className="text-xs">{HELP_SUBTITLE}</SheetDescription>
        </div>
        <HelpAssistantConversation
          starters={starters}
          channel="web"
          scope={scope}
          remainingToday={remainingToday}
          onNavigate={() => onOpenChange(false)}
        />
      </SheetContent>
    </Sheet>
  );
}

/**
 * Feature 194, phone: an app-bar button (a floating one would cover the composer) that opens the helper in a
 * bottom sheet.
 */
export function HelpAssistantAppBarButton() {
  const available = useHelpAssistantAvailable();
  const [open, setOpen] = useState(false);
  if (!available) return null;
  return (
    <>
      <button
        type="button"
        aria-label={HELP_TITLE}
        onClick={() => setOpen(true)}
        className={APP_BAR_ICON_BUTTON}
      >
        <ChatCircleText weight="duotone" className="size-6" aria-hidden="true" />
      </button>
      <HelpAssistantPhoneSheet open={open} onOpenChange={setOpen} />
    </>
  );
}

/** Feature 194 phone bottom sheet; Feature 203 also opens it from `/m/account/help`. Renders nothing while unavailable. */
export function HelpAssistantPhoneSheet({
  open,
  onOpenChange,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
}) {
  const { scope, enabled, remainingToday, starters } = useHelpAssistantStatus();
  if (!enabled || !scope) return null;
  return (
    <BottomSheet
      open={open}
      onOpenChange={onOpenChange}
      title={HELP_TITLE}
      description={HELP_SUBTITLE}
      fullHeight
      autoFocus
    >
      <HelpAssistantConversation
        starters={starters}
        channel="mobile"
        scope={scope}
        remainingToday={remainingToday}
        onNavigate={() => onOpenChange(false)}
      />
    </BottomSheet>
  );
}

/**
 * Feature 194 FR-13: the helper inline on `/support` and `/guide`. A guest sees a sign-in prompt; nothing shows
 * while the helper is off.
 */
export function HelpAssistantEmbed({ mobile, returnTo }: { mobile: boolean; returnTo: string }) {
  const { scope, enabled, remainingToday, starters } = useHelpAssistantStatus();
  if (!enabled) return null;
  return (
    <section
      aria-label={HELP_TITLE}
      className="overflow-hidden rounded-3xl border border-emerald/25 bg-background"
    >
      <div className="flex items-center gap-3 border-b border-hairline px-4 py-3">
        <span className="flex size-10 shrink-0 items-center justify-center rounded-2xl bg-emerald-soft text-emerald">
          <ChatCircleText weight="duotone" className="size-6" aria-hidden="true" />
        </span>
        <div className="min-w-0">
          <h2 className="font-bold">{HELP_TITLE}</h2>
          <p className="text-xs text-muted-foreground">
            قبل از پیام به پشتیبانی، از راهنما بپرسید؛ {HELP_SUBTITLE}.
          </p>
        </div>
      </div>
      {scope ? (
        <HelpAssistantConversation
          starters={starters}
          channel={mobile ? "mobile" : "web"}
          scope={scope}
          remainingToday={remainingToday}
          embedded
        />
      ) : (
        <div className="px-4 py-4 text-sm leading-7">
          <Link
            to="/auth"
            search={{ redirect: returnTo }}
            className="font-semibold text-emerald underline-offset-4 hover:underline"
          >
            برای پرسیدن از دستیار راهنما وارد شوید
          </Link>
        </div>
      )}
    </section>
  );
}
