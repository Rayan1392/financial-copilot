import { createFileRoute, Link } from "@tanstack/react-router";
import { useState } from "react";
import { HelpAssistantPhoneSheet } from "@/components/app/help-assistant/help-assistant-entry";
import { IconTile } from "@/components/mobile/icon-tile";
import {
  ChevronIcon,
  HubAssistantIcon,
  HubFundsGuideIcon,
  HubHedgeGuideIcon,
  HubMarketGuideIcon,
  HubOptionsGuideIcon,
  HubProductGuideIcon,
  HubSupportIcon,
  OptionPracticeIcon,
  type MobileIcon,
} from "@/components/mobile/icons";
import { useHelpAssistantAvailable } from "@/lib/help-assistant/use-help-assistant";
import { MobileScreen } from "@/components/mobile/mobile-screen";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";
import {
  HELP_ASSISTANT_ENTRY_HINT,
  HELP_ASSISTANT_ENTRY_TITLE,
  HELP_HUB_TITLE,
  visibleHelpHubGroups,
  type HelpHubIcon,
} from "@/lib/help-hub/entries";

export const Route = createFileRoute("/m/account/help")({
  head: () => ({ meta: [{ title: `${HELP_HUB_TITLE} — ساپیو` }] }),
  component: MobileHelpHub,
});

const ICONS: Record<HelpHubIcon, MobileIcon> = {
  "product-guide": HubProductGuideIcon,
  "market-guide": HubMarketGuideIcon,
  "options-guide": HubOptionsGuideIcon,
  "hedge-guide": HubHedgeGuideIcon,
  "funds-guide": HubFundsGuideIcon,
  practice: OptionPracticeIcon,
  support: HubSupportIcon,
};

const ROW =
  "flex min-h-14 w-full items-center gap-3 px-4 py-2 text-right active:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-inset focus-visible:ring-emerald/40";

const chevron = (
  <ChevronIcon className="size-4 shrink-0 text-muted-foreground" aria-hidden="true" />
);

function RowText({ title, hint }: { title: string; hint: string }) {
  return (
    <span className="flex min-w-0 flex-1 flex-col">
      <span className="text-m-body">{title}</span>
      <span className="truncate text-m-sub text-muted-foreground">{hint}</span>
    </span>
  );
}

/**
 * Feature 203: the phone «راهنما و پشتیبانی» page, one row on `/m/account` away. Guides, tutorials and support in
 * three groups from `lib/help-hub/entries.ts`, with the help assistant on top while it is available.
 */
function MobileHelpHub() {
  const { optionPractice } = useChatCapabilityAvailability();
  const assistant = useHelpAssistantAvailable();
  const [assistantOpen, setAssistantOpen] = useState(false);
  const groups = visibleHelpHubGroups({ practice: optionPractice });

  return (
    <MobileScreen title={HELP_HUB_TITLE} backFallback="/m/account" showTabBar={false} hideNewChat>
      <div className="space-y-4 px-4 pb-8 pt-4">
        {assistant && (
          <button
            type="button"
            onClick={() => setAssistantOpen(true)}
            className={`${ROW} rounded-2xl bg-linear-to-l from-emerald-soft to-surface ring-1 ring-emerald/30`}
          >
            <IconTile icon={HubAssistantIcon} />
            <span className="flex min-w-0 flex-1 flex-col">
              <span className="text-m-body font-semibold">{HELP_ASSISTANT_ENTRY_TITLE}</span>
              <span className="truncate text-m-sub text-muted-foreground">
                {HELP_ASSISTANT_ENTRY_HINT}
              </span>
            </span>
            {chevron}
          </button>
        )}
        {groups.map((group) => (
          <section key={group.id} aria-labelledby={`help-hub-${group.id}`}>
            <h2
              id={`help-hub-${group.id}`}
              className="mb-1.5 px-2 text-m-cap font-semibold text-muted-foreground"
            >
              {group.title}
            </h2>
            <ul className="overflow-hidden rounded-2xl bg-surface ring-1 ring-hairline [&>li]:border-b [&>li]:border-hairline [&>li:last-child]:border-b-0">
              {group.entries.map((entry) => (
                <li key={entry.id}>
                  <Link {...entry.phone} className={ROW} data-testid={`help-hub-${entry.id}`}>
                    <IconTile icon={ICONS[entry.icon]} />
                    <RowText title={entry.title} hint={entry.hint} />
                    {chevron}
                  </Link>
                </li>
              ))}
            </ul>
          </section>
        ))}
      </div>
      <HelpAssistantPhoneSheet open={assistantOpen} onOpenChange={setAssistantOpen} />
    </MobileScreen>
  );
}
