import type { ReactNode } from "react";
import { Link } from "@tanstack/react-router";
import { CandlestickChart, MessageSquarePlus, Sparkles } from "lucide-react";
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
import { useChartAvailable } from "@/lib/chart/use-chart-availability";

/**
 * Desktop counterpart of the mobile symbol sheet: the same analysis prompts (one owner, `symbol-prompts.ts`) and a
 * free question, each starting a new conversation on `/chat`. `trigger` must be a single focusable element.
 * Inside a chat answer (Feature 212 comparison card) `onAsk` sends the prompt in the same conversation instead, and the
 * menu starts with the symbol's own card.
 */
export function SymbolActionsMenu({
  symbol,
  companyName,
  trigger,
  onAsk,
  side = "right",
}: {
  symbol: string;
  companyName?: string | null;
  trigger: ReactNode;
  onAsk?: (question: string) => void;
  side?: "right" | "bottom";
}) {
  const newChat = useOpenNewChat("/chat");
  const ask = onAsk ?? newChat.ask;
  const { askAbout } = newChat;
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
  const chart = useChartAvailable();
  return (
    <DropdownMenu dir="rtl">
      <DropdownMenuTrigger asChild>{trigger}</DropdownMenuTrigger>
      <DropdownMenuContent side={side} align="start" className="w-64">
        <DropdownMenuLabel className="flex flex-col gap-0.5">
          <bdi className="text-sm">{symbol}</bdi>
          {companyName && (
            <span className="truncate text-[11px] font-normal text-muted-foreground">
              {companyName}
            </span>
          )}
        </DropdownMenuLabel>
        <DropdownMenuSeparator />
        {onAsk && (
          <DropdownMenuItem onSelect={() => onAsk(symbol)}>
            <Sparkles className="size-3.5 text-emerald" aria-hidden="true" />
            کارت خلاصهٔ <bdi>{symbol}</bdi>
          </DropdownMenuItem>
        )}
        {chart && (
          // Feature 215: opens the Sapio chart; no chat message, no credit.
          <DropdownMenuItem asChild>
            <Link to="/chart/$symbol" params={{ symbol: symbol.trim() }}>
              <CandlestickChart className="size-3.5 text-emerald" aria-hidden="true" />
              نمودار <bdi>{symbol}</bdi>
            </Link>
          </DropdownMenuItem>
        )}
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
