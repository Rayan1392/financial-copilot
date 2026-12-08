import { useId, useMemo, useState, type FormEvent } from "react";
import { useQuery } from "@tanstack/react-query";
import { Command as CommandPrimitive } from "cmdk";
import { Search, X } from "lucide-react";
import { HedgeGuideLink } from "@/components/app/hedge-guide-link";
import { Command, CommandGroup, CommandItem, CommandList } from "@/components/ui/command";
import { getOptionUnderlyingsDetail } from "@/lib/chat.functions";
import { fillWording } from "@/lib/chat/option-analytics";
import { formatOptionDate, formatOptionMoney } from "@/lib/chat/option-comparison";
import type { OptionUnderlyingsRow } from "@/lib/chat/option-underlyings";
import { OPTION_UNDERLYINGS_QUERY_KEY } from "@/lib/chat/use-option-underlyings";
import {
  HEDGE_FORM,
  formatShareCount,
  hedgeQuestion,
  hedgeUnderlyings,
  matchHedgeUnderlyings,
  readHolding,
  type HedgeAmountUnit,
  type HedgeHoldingMode,
} from "@/lib/chat/hedge-form";
import { useSymbolSearch } from "@/lib/market/use-symbol-search";
import { cn } from "@/lib/utils";

const ROW_CLASS =
  "min-h-12 cursor-pointer gap-3 rounded-xl px-3 text-right data-[selected=true]:bg-surface-2 data-[selected=true]:text-foreground";
const STATUS_CLASS = "px-4 py-6 text-center text-sm text-muted-foreground";
const FIELD_CLASS =
  "min-h-12 w-full rounded-xl bg-surface px-3 text-base text-foreground outline-none ring-1 ring-inset ring-hairline placeholder:text-muted-foreground focus-visible:ring-2 focus-visible:ring-emerald/40";
const SEGMENT_CLASS =
  "min-h-11 flex-1 rounded-lg px-3 text-sm font-medium text-muted-foreground transition-colors aria-checked:bg-background aria-checked:text-foreground aria-checked:shadow-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";

/**
 * Change 188 hedge-input-form: the form behind the «پوشش ریسک» catalog question, hosted by the desktop dialog and the
 * phone catalog sheet. The user picks an underlying with puts and writes a share count or an amount; the form sends
 * one hedge question («پوشش ریسک ۱۹۹٬۰۰۰ سهم وبملت با اختیار فروش») through `onAsk`. An amount becomes an approximate
 * share count at the last price after a 0.4% buy fee, rounded down (OQ-435).
 */
export function HedgeQuestionForm({
  disabled = false,
  onAsk,
}: {
  disabled?: boolean;
  onAsk: (text: string) => void;
}) {
  const ids = useId();
  const underlyings = useQuery({
    queryKey: OPTION_UNDERLYINGS_QUERY_KEY,
    queryFn: () => getOptionUnderlyingsDetail(),
    staleTime: 30 * 60_000,
    retry: false,
    throwOnError: false,
    refetchOnWindowFocus: false,
  });
  const rows = useMemo(() => hedgeUnderlyings(underlyings.data), [underlyings.data]);
  const [chosen, setChosen] = useState<OptionUnderlyingsRow | null>(null);
  const [mode, setMode] = useState<HedgeHoldingMode>("shares");
  const [unit, setUnit] = useState<HedgeAmountUnit>("toman");
  const [holdingText, setHoldingText] = useState("");

  const price = chosen?.lastPrice && chosen.lastPrice > 0 ? chosen.lastPrice : null;
  const amountAvailable = price !== null;
  const effectiveMode: HedgeHoldingMode = amountAvailable ? mode : "shares";
  const holding = readHolding(effectiveMode, holdingText, unit, price);
  const question =
    chosen && holding.kind === "ok" ? hedgeQuestion(holding.shares, chosen.symbol) : null;

  function submit(event: FormEvent) {
    event.preventDefault();
    if (question && !disabled) onAsk(question);
  }

  return (
    <form onSubmit={submit} className="flex flex-col gap-4 px-2 pb-2" noValidate>
      <section aria-labelledby={`${ids}-symbol`} className="flex flex-col gap-2">
        <h3 id={`${ids}-symbol`} className="px-2 text-sm font-bold text-foreground">
          {HEDGE_FORM.symbolLabel}
        </h3>
        {chosen ? (
          <div className="flex items-center gap-3 rounded-xl bg-surface px-3 py-2 ring-1 ring-inset ring-hairline">
            <div className="min-w-0 flex-1">
              <bdi
                className="block text-base font-bold text-foreground"
                data-testid="hedge-form-symbol"
              >
                {chosen.symbol}
              </bdi>
              <p className="text-xs leading-5 text-muted-foreground" data-testid="hedge-form-price">
                {price !== null && chosen.priceDate
                  ? fillWording(
                      HEDGE_FORM.lastPrice,
                      formatOptionMoney(price),
                      formatOptionDate(chosen.priceDate),
                    )
                  : HEDGE_FORM.noPrice}
              </p>
            </div>
            <button
              type="button"
              onClick={() => setChosen(null)}
              aria-label={`تغییر نماد ${chosen.symbol}`}
              className="flex size-11 shrink-0 items-center justify-center rounded-xl text-muted-foreground hover:bg-surface-2 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
            >
              <X className="size-5" aria-hidden="true" />
            </button>
          </div>
        ) : (
          <UnderlyingSearch
            rows={rows}
            loading={underlyings.isLoading}
            failed={underlyings.isError}
            onRetry={() => void underlyings.refetch()}
            onPick={(row) => {
              setChosen(row);
              if (!(row.lastPrice && row.lastPrice > 0)) setMode("shares");
            }}
          />
        )}
      </section>

      <section aria-labelledby={`${ids}-holding`} className="flex flex-col gap-2">
        <h3 id={`${ids}-holding`} className="px-2 text-sm font-bold text-foreground">
          {HEDGE_FORM.holdingLabel}
        </h3>
        <div
          role="radiogroup"
          aria-labelledby={`${ids}-holding`}
          className="flex gap-1 rounded-xl bg-surface p-1 ring-1 ring-inset ring-hairline"
        >
          <button
            type="button"
            role="radio"
            aria-checked={effectiveMode === "shares"}
            onClick={() => setMode("shares")}
            className={SEGMENT_CLASS}
          >
            {HEDGE_FORM.sharesMode}
          </button>
          <button
            type="button"
            role="radio"
            aria-checked={effectiveMode === "amount"}
            aria-disabled={chosen !== null && !amountAvailable}
            onClick={() => (chosen === null || amountAvailable) && setMode("amount")}
            className={cn(SEGMENT_CLASS, chosen !== null && !amountAvailable && "opacity-50")}
          >
            {HEDGE_FORM.amountMode}
          </button>
        </div>
        <div className="flex gap-2">
          <label htmlFor={`${ids}-value`} className="sr-only">
            {effectiveMode === "shares" ? HEDGE_FORM.sharesLabel : HEDGE_FORM.amountLabel}
          </label>
          <input
            id={`${ids}-value`}
            value={holdingText}
            onChange={(event) => setHoldingText(event.target.value)}
            inputMode="decimal"
            autoComplete="off"
            maxLength={40}
            placeholder={
              effectiveMode === "shares"
                ? HEDGE_FORM.sharesPlaceholder
                : HEDGE_FORM.amountPlaceholder
            }
            aria-describedby={`${ids}-note`}
            aria-invalid={holding.kind === "invalid"}
            className={FIELD_CLASS}
          />
          {effectiveMode === "amount" && (
            <div
              role="radiogroup"
              aria-label="واحد مبلغ"
              className="flex shrink-0 gap-1 rounded-xl bg-surface p-1 ring-1 ring-inset ring-hairline"
            >
              {(["toman", "rial"] as const).map((value) => (
                <button
                  key={value}
                  type="button"
                  role="radio"
                  aria-checked={unit === value}
                  onClick={() => setUnit(value)}
                  className={SEGMENT_CLASS}
                >
                  {HEDGE_FORM[value]}
                </button>
              ))}
            </div>
          )}
        </div>
        <p
          id={`${ids}-note`}
          aria-live="polite"
          data-testid="hedge-form-note"
          className={cn(
            "min-h-5 px-2 text-xs leading-5",
            holding.kind === "invalid" ? "text-destructive" : "text-muted-foreground",
          )}
        >
          {holding.kind === "invalid"
            ? holding.message
            : holding.kind === "ok" && holding.estimated
              ? fillWording(HEDGE_FORM.estimate, formatShareCount(holding.shares))
              : ""}
        </p>
      </section>

      <p className="px-2 text-xs leading-6 text-muted-foreground" data-testid="hedge-form-preview">
        {HEDGE_FORM.preview} <bdi className="font-medium text-foreground">«{question ?? "—"}»</bdi>
      </p>
      <div className="flex flex-col gap-1.5">
        <button
          type="submit"
          disabled={!question || disabled}
          className="min-h-12 rounded-xl bg-emerald px-4 text-base font-bold text-primary-foreground transition-opacity hover:opacity-90 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40 focus-visible:ring-offset-2 disabled:pointer-events-none disabled:opacity-50"
        >
          {HEDGE_FORM.send}
        </button>
        <p className="text-center text-xs text-muted-foreground">{HEDGE_FORM.cost}</p>
        <HedgeGuideLink anchor="ask" className="text-center" />
      </div>
    </form>
  );
}

function UnderlyingSearch({
  rows,
  loading,
  failed,
  onRetry,
  onPick,
}: {
  rows: readonly OptionUnderlyingsRow[];
  loading: boolean;
  failed: boolean;
  onRetry: () => void;
  onPick: (row: OptionUnderlyingsRow) => void;
}) {
  const [query, setQuery] = useState("");
  const typed = query.trim();
  // The symbol search matches company names; only its symbols that have puts are offered.
  const { results } = useSymbolSearch(query, { enabled: typed.length >= 2, limit: 30 });
  const found = useMemo(() => (results.data ?? []).map((item) => item.symbolCode), [results.data]);
  const names = useMemo(
    () =>
      Object.fromEntries((results.data ?? []).map((item) => [item.symbolCode, item.companyName])),
    [results.data],
  );
  const shown = useMemo(() => matchHedgeUnderlyings(rows, typed, found), [rows, typed, found]);

  return (
    <Command
      dir="rtl"
      shouldFilter={false}
      label={HEDGE_FORM.symbolLabel}
      className="bg-transparent text-right"
    >
      <div className="flex items-center gap-2 rounded-xl bg-surface px-3 ring-1 ring-inset ring-hairline focus-within:ring-2 focus-within:ring-emerald/40">
        <Search className="size-5 shrink-0 text-muted-foreground" aria-hidden="true" />
        {/* Autofocus is acceptable here: the user opened the form to pick a symbol. */}
        <CommandPrimitive.Input
          autoFocus
          value={query}
          onValueChange={setQuery}
          maxLength={100}
          placeholder={HEDGE_FORM.symbolPlaceholder}
          className="min-h-12 min-w-0 flex-1 bg-transparent text-base outline-none placeholder:text-muted-foreground"
        />
      </div>
      <p className="px-2 pt-1.5 text-xs text-muted-foreground">{HEDGE_FORM.symbolHint}</p>
      <CommandList className="max-h-[min(16rem,40dvh)] px-1 pb-1 scrollbar-thin">
        {loading ? (
          <p role="status" className={STATUS_CLASS}>
            {HEDGE_FORM.symbolsLoading}
          </p>
        ) : failed ? (
          <div role="alert" className={STATUS_CLASS}>
            <p>{HEDGE_FORM.symbolsFailed}</p>
            <button
              type="button"
              onClick={onRetry}
              className="mt-2 min-h-11 rounded-xl bg-surface px-4 font-medium text-foreground ring-1 ring-hairline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
            >
              {HEDGE_FORM.retry}
            </button>
          </div>
        ) : rows.length === 0 ? (
          <p role="status" className={STATUS_CLASS}>
            {HEDGE_FORM.noUnderlyings}
          </p>
        ) : shown.length === 0 ? (
          <p role="status" className={STATUS_CLASS}>
            {HEDGE_FORM.noSymbol}
          </p>
        ) : (
          <CommandGroup>
            {shown.map((row) => (
              <CommandItem
                key={row.symbol}
                value={row.symbol}
                onSelect={() => onPick(row)}
                className={ROW_CLASS}
              >
                <bdi className="text-sm font-bold text-foreground">{row.symbol}</bdi>
                {names[row.symbol] && (
                  <span className="min-w-0 flex-1 truncate text-xs text-muted-foreground">
                    {names[row.symbol]}
                  </span>
                )}
              </CommandItem>
            ))}
          </CommandGroup>
        )}
      </CommandList>
    </Command>
  );
}
