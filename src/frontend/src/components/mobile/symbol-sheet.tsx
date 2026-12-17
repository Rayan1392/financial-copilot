import {
  AddIcon,
  BalanceSheetIcon,
  ChartCandlesIcon,
  ChevronIcon,
  DeleteIcon,
  IndustryComparisonIcon,
  MonthlySalesIcon,
  NavChatIcon,
  QuarterlyReportIcon,
  ValuationGaugesIcon,
  type MobileIcon,
} from "@/components/mobile/icons";
import { BottomSheet, SheetAction } from "@/components/mobile/bottom-sheet";
import { SignedChange } from "@/components/mobile/signed-change";
import { formatNumber, relativeTime } from "@/lib/format/persian";
import { symbolAnalysisPrompts, type SymbolPrompt } from "@/lib/chat/symbol-prompts";
import { useFollowActions } from "@/lib/workspace/follow-actions";
import { useChatCapabilityAvailability } from "@/lib/chat/use-capability-availability";
import { useListedOptions } from "@/lib/chat/use-option-underlyings";
import { useSymbolAnswerScope } from "@/lib/chat/use-symbol-answer-scope";
import { useNavigate } from "@tanstack/react-router";
import { useChartAvailable } from "@/lib/chart/use-chart-availability";

export interface SymbolSheetSubject {
  symbol: string;
  companyName?: string | null;
  price?: number | null;
  changePercent?: number | null;
  asOf?: string | null;
  /** Present when the symbol is followed and its identity is known; null when followed but unidentified. */
  externalCompanyId?: string | null;
  followed: boolean;
}

const PROMPT_ICONS: Record<SymbolPrompt["id"], MobileIcon> = {
  "monthly-sales": MonthlySalesIcon,
  "production-sales": MonthlySalesIcon,
  "quarterly-report": QuarterlyReportIcon,
  "balance-sheet": BalanceSheetIcon,
  "industry-comparison": IndustryComparisonIcon,
  "valuation-gauges": ValuationGaugesIcon,
  "technical-overview": ValuationGaugesIcon,
  "option-calls": ValuationGaugesIcon,
  "option-puts": ValuationGaugesIcon,
  "option-hedge": ValuationGaugesIcon,
  "major-shareholders": IndustryComparisonIcon,
  "fund-portfolio": BalanceSheetIcon,
};
const chevron = <ChevronIcon className="size-4 text-muted-foreground" aria-hidden="true" />;

/**
 * Symbol action sheet (design §6.3): analysis prompts from the shared module (D-Q1), a free question, and
 * follow or unfollow. Starting a chat is delegated, so every caller runs the same new-chat flow.
 */
export function SymbolSheet({
  subject,
  onOpenChange,
  onAsk,
  onAskOther,
}: {
  subject: SymbolSheetSubject | null;
  onOpenChange: (open: boolean) => void;
  onAsk: (prompt: string) => void;
  onAskOther: (symbol: string) => void;
}) {
  const { unfollow, followBySymbol } = useFollowActions();
  const {
    valuationGaugeCards,
    productionSalesTrend,
    majorShareholders,
    optionHedge,
    fundPortfolio,
    technicalOverview,
  } = useChatCapabilityAvailability();
  const symbol = subject?.symbol ?? "";
  const listedOptions = useListedOptions(symbol);
  const scope = useSymbolAnswerScope(symbol);
  const chart = useChartAvailable();
  const navigate = useNavigate();
  const title = subject?.companyName ? `${symbol} · ${subject.companyName}` : symbol;
  const close = () => onOpenChange(false);

  return (
    <BottomSheet open={subject !== null} onOpenChange={onOpenChange} title={title}>
      {subject && (
        <>
          <p className="flex flex-wrap items-center gap-x-3 gap-y-1 px-3 pb-3">
            {subject.price != null && (
              <span className="text-m-hero font-bold tabular-nums font-fanum text-foreground">
                {formatNumber(subject.price)}
              </span>
            )}
            <SignedChange value={subject.changePercent} variant="badge" className="text-m-title" />
            {subject.asOf && (
              <span className="text-m-sub text-muted-foreground">{relativeTime(subject.asOf)}</span>
            )}
          </p>
          {chart && (
            // Feature 215: opens the Sapio chart; no chat message, no credit.
            <div className="pb-1">
              <SheetAction
                icon={ChartCandlesIcon}
                iconTone="emerald"
                onClick={() => {
                  close();
                  void navigate({ to: "/m/chart/$symbol", params: { symbol: symbol.trim() } });
                }}
                trailing={chevron}
              >
                نمودار {symbol}
              </SheetAction>
            </div>
          )}
          <h3 className="px-3 pt-1 text-m-title font-bold text-muted-foreground">
            تحلیل با دستیار
          </h3>
          <div className="py-1">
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
              <SheetAction
                key={prompt.id}
                icon={PROMPT_ICONS[prompt.id]}
                iconTone={
                  prompt.id === "monthly-sales" || prompt.id === "industry-comparison"
                    ? "emerald"
                    : "gold"
                }
                onClick={() => {
                  close();
                  onAsk(prompt.text);
                }}
                trailing={chevron}
              >
                {prompt.text}
              </SheetAction>
            ))}
            <SheetAction
              icon={NavChatIcon}
              onClick={() => {
                close();
                onAskOther(symbol);
              }}
              trailing={chevron}
            >
              پرسش دیگری درباره {symbol}…
            </SheetAction>
          </div>
          <div className="border-t border-hairline pt-1">
            {subject.followed ? (
              <>
                <SheetAction
                  tone="danger"
                  icon={DeleteIcon}
                  disabled={!subject.externalCompanyId || unfollow.isPending}
                  onClick={() => {
                    if (!subject.externalCompanyId) return;
                    unfollow.mutate({ externalCompanyId: subject.externalCompanyId, symbol });
                    close();
                  }}
                >
                  حذف از دیده‌بان
                </SheetAction>
                {!subject.externalCompanyId && (
                  <p className="px-3 pb-2 text-m-sub text-muted-foreground">
                    شناسه شرکت این نماد در دسترس نیست؛ حذف آن از صفحه دیده‌بان نسخه دسکتاپ ممکن است.
                  </p>
                )}
              </>
            ) : (
              <SheetAction
                icon={AddIcon}
                iconTone="emerald"
                disabled={followBySymbol.isPending}
                onClick={() => followBySymbol.mutate({ symbol }, { onSuccess: close })}
              >
                افزودن به دیده‌بان
              </SheetAction>
            )}
          </div>
        </>
      )}
    </BottomSheet>
  );
}
