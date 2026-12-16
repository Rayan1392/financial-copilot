import type { ReactNode } from "react";
import { MessageSquarePlus, Sparkles } from "lucide-react";
import {
  DropdownMenu,
  DropdownMenuContent,
  DropdownMenuItem,
  DropdownMenuLabel,
  DropdownMenuSeparator,
  DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { symbolAnalysisPrompts } from "@/lib/chat/symbol-prompts";
import { useOpenNewChat } from "@/lib/chat/new-chat-intent";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";
import { useListedOptions } from "@/lib/chat/use-option-underlyings";
import { useSymbolAnswerScope } from "@/lib/chat/use-symbol-answer-scope";

/**
 * Desktop counterpart of the mobile symbol sheet: the same analysis prompts (one owner, `symbol-prompts.ts`) and a
 * free question, each starting a new conversation on `/chat`. `trigger` must be a single focusable element.
 */
export function SymbolActionsMenu({
  symbol,
  companyName,
  trigger,
}: {
  symbol: string;
  companyName?: string | null;
  trigger: ReactNode;
}) {
  const { ask, askAbout } = useOpenNewChat("/chat");
  const {
    valuationGaugeCards,
    productionSalesTrend,
    majorShareholders,
    optionHedge,
    fundPortfolio,
    technicalOverview,
  } = useChatCapabilityAvailability();
  const listedOptions = useListedOptions(symbol);
  const scope = useSymbolAnswerScope(symbol);
  return (
    <DropdownMenu dir="rtl">
      <DropdownMenuTrigger asChild>{trigger}</DropdownMenuTrigger>
      <DropdownMenuContent side="right" align="start" className="w-64">
        <DropdownMenuLabel className="flex flex-col gap-0.5">
          <bdi className="text-sm">{symbol}</bdi>
          {companyName && (
            <span className="truncate text-[11px] font-normal text-muted-foreground">
              {companyName}
            </span>
          )}
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        {symbolAnalysisPrompts(symbol, {
          valuationGauges: valuationGaugeCards,
          technicalOverview,
          optionCalls: listedOptions.any,
          optionPuts: listedOptions.puts,
          optionHedge: optionHedge && listedOptions.puts,
          productionSales: productionSalesTrend,
          majorShareholders,
          fundPortfolio,
          scope,
        }).map((prompt) => (
          <DropdownMenuItem key={prompt.id} onSelect={() => ask(prompt.text)}>
            <Sparkles className="size-3.5 text-emerald" aria-hidden="true" />
            {prompt.text}
          </DropdownMenuItem>
        ))}
        <DropdownMenuItem onSelect={() => askAbout(symbol)}>
          <MessageSquarePlus className="size-3.5 text-muted-foreground" aria-hidden="true" />
          پرسش دیگری درباره <bdi>{symbol}</bdi>…
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
