import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  dayLabel,
  fullShareCount,
  jalaliDayText,
  persianInteger,
  shareCount,
  sharePercent,
} from "@/lib/chat/major-shareholders";
import {
  SHAREHOLDER_HOLDINGS_NAME_NOTE,
  SHAREHOLDER_HOLDINGS_SOURCE_LINE,
  SHAREHOLDER_HOLDINGS_VALUE_NOTE,
  holdingValue,
  shareholdersQuestion,
  type ShareholderHoldingsCard as ShareholderHoldingsCardData,
  type ShareholderHoldingsHolder,
} from "@/lib/chat/shareholder-holdings";
import { cn } from "@/lib/utils";

/**
 * Change 182 «holder-holdings»: the shares a holder is a major shareholder of, in the visual language of the Feature 182
 * card. Several holders matching the typed name get chips (a tab list); each row names the share, its company, the
 * percent, the share count and the approximate value, and asks for that share's major shareholders when tapped. In an
 * answer picture the card shows the chosen holder without controls. No advice wording.
 */

const WIDE_FROM = 640;
const focusRing = "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";

function useIsWide(layout: "auto" | "rows" | "table") {
  const ref = useRef<HTMLElement | null>(null);
  const [wide, setWide] = useState(false);
  useEffect(() => {
    const element = ref.current;
    if (layout !== "auto" || !element || typeof ResizeObserver === "undefined") return;
    const observer = new ResizeObserver(([entry]) => setWide(entry.contentRect.width >= WIDE_FROM));
    observer.observe(element);
    return () => observer.disconnect();
  }, [layout]);
  return { ref, wide: layout === "table" || (layout === "auto" && wide) };
}

export function ShareholderHoldingsCard({
  data,
  holderKey,
  onHolderChange,
  onAskShare,
  layout = "auto",
}: {
  data: ShareholderHoldingsCardData;
  /** The holder shown; without it the card keeps its own, starting from the best match. */
  holderKey?: string;
  onHolderChange?: (key: string) => void;
  /** Sends «سهامداران عمده {نماد}»; without it the rows are not buttons. */
  onAskShare?: (question: string) => void;
  /** `auto` follows the card's own width; tests and pictures fix it. */
  layout?: "auto" | "rows" | "table";
}) {
  const picture = useIsAnswerPicture();
  const [ownKey, setOwnKey] = useState(data.holders[0]?.key ?? "");
  const key = holderKey ?? ownKey;
  const holder = data.holders.find((item) => item.key === key) ?? data.holders[0];
  const { ref, wide } = useIsWide(picture ? "rows" : layout);
  const tabsId = useId();
  if (!holder) return null;

  const choose = (next: string) => {
    setOwnKey(next);
    onHolderChange?.(next);
  };
  const ask = picture ? undefined : onAskShare;

  return (
    <section
      ref={ref}
      className="min-w-0 space-y-4 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={`سهم‌های ${holder.name}`}
      data-testid="shareholder-holdings-card"
    >
      <header className="min-w-0 space-y-0.5">
        <h3 className="text-sm font-semibold text-foreground">سهامدار عمدهٔ کدام سهم‌ها؟</h3>
        <p className="text-sm leading-6 text-foreground" data-testid="shareholder-holdings-name">
          {holder.name}
        </p>
        <p className="text-[11px] leading-5 text-muted-foreground">
          بر پایهٔ آخرین فهرست سهامداران عمدهٔ هر سهم ·{" "}
          <span className="whitespace-nowrap">{dayLabel(holder.asOf)}</span>
        </p>
      </header>

      {!picture && data.holders.length > 1 && (
        <HolderChips id={tabsId} data={data} selected={holder.key} onChange={choose} />
      )}

      <dl className="grid grid-cols-2 gap-2" data-testid="shareholder-holdings-tiles">
        <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
          <dt className="text-[11px] text-muted-foreground">تعداد سهم‌ها</dt>
          <dd className="text-sm font-semibold tabular-nums font-fanum text-foreground">
            {persianInteger(holder.shareCount)}
            <span className="ms-1 text-[10px] font-normal text-muted-foreground">سهم</span>
          </dd>
        </div>
        <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
          <dt className="text-[11px] text-muted-foreground">ارزش تقریبی</dt>
          <dd className="whitespace-nowrap text-sm font-semibold tabular-nums font-fanum text-foreground">
            {holdingValue(holder.totalValueToman) ?? "—"}
          </dd>
          {holder.rowsWithoutValue > 0 && (
            <dd className="text-[10px] leading-4 text-muted-foreground">
              بدون {persianInteger(holder.rowsWithoutValue)} سهم بی‌قیمت
            </dd>
          )}
        </div>
      </dl>

      <div
        role={!picture && data.holders.length > 1 ? "tabpanel" : undefined}
        id={`${tabsId}-panel`}
        className="min-w-0"
      >
        {wide ? (
          <HoldingsTable holder={holder} onAsk={ask} />
        ) : (
          <HoldingsRows holder={holder} onAsk={ask} />
        )}
      </div>

      {data.moreHolders > 0 && (
        <p
          className="text-[11px] leading-5 text-muted-foreground"
          data-testid="shareholder-holdings-more"
        >
          و {persianInteger(data.moreHolders)} سهامدار دیگر هم با این نام پیدا شد؛ نام کامل‌تری
          بنویسید.
        </p>
      )}

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{SHAREHOLDER_HOLDINGS_SOURCE_LINE}</p>
        <p>{SHAREHOLDER_HOLDINGS_NAME_NOTE}</p>
        {holder.totalValueToman != null && <p>{SHAREHOLDER_HOLDINGS_VALUE_NOTE}</p>}
      </footer>
    </section>
  );
}

function HolderChips({
  id,
  data,
  selected,
  onChange,
}: {
  id: string;
  data: ShareholderHoldingsCardData;
  selected: string;
  onChange: (key: string) => void;
}) {
  const keys = data.holders.map((holder) => holder.key);
  const onKeyDown = (event: KeyboardEvent<HTMLButtonElement>) => {
    const step = { ArrowLeft: 1, ArrowRight: -1, ArrowDown: 1, ArrowUp: -1 }[event.key];
    if (step == null) return;
    event.preventDefault();
    const index = keys.indexOf(selected);
    const next = keys[(index + step + keys.length) % keys.length];
    onChange(next);
    document.getElementById(`${id}-${next}`)?.focus();
  };
  return (
    <div
      role="tablist"
      aria-label="سهامداران با این نام"
      className="flex flex-wrap gap-1.5"
      data-testid="shareholder-holdings-chips"
    >
      {data.holders.map((holder) => {
        const active = holder.key === selected;
        return (
          <button
            key={holder.key}
            id={`${id}-${holder.key}`}
            type="button"
            role="tab"
            aria-selected={active}
            aria-controls={`${id}-panel`}
            tabIndex={active ? 0 : -1}
            onClick={() => onChange(holder.key)}
            onKeyDown={onKeyDown}
            className={cn(
              "min-h-11 max-w-full rounded-lg px-3 py-1.5 text-start text-xs leading-5 ring-1",
              active
                ? "bg-emerald/10 text-foreground ring-emerald/40"
                : "text-muted-foreground ring-hairline hover:text-foreground",
              focusRing,
            )}
          >
            {holder.name}
            <span className="ms-1 tabular-nums font-fanum text-muted-foreground">
              ({persianInteger(holder.shareCount)})
            </span>
          </button>
        );
      })}
    </div>
  );
}

function RowShell({
  symbol,
  onAsk,
  children,
  className,
}: {
  symbol: string;
  onAsk?: (question: string) => void;
  children: ReactNode;
  className?: string;
}) {
  if (!onAsk) return <div className={className}>{children}</div>;
  return (
    <button
      type="button"
      onClick={() => onAsk(shareholdersQuestion(symbol))}
      title={shareholdersQuestion(symbol)}
      className={cn("w-full text-start hover:bg-muted/50", focusRing, className)}
    >
      {children}
    </button>
  );
}

function HoldingsRows({
  holder,
  onAsk,
}: {
  holder: ShareholderHoldingsHolder;
  onAsk?: (question: string) => void;
}) {
  return (
    <ol className="divide-y divide-hairline" data-testid="shareholder-holdings-rows">
      {holder.rows.map((row) => {
        const value = holdingValue(row.valueToman);
        return (
          <li key={row.symbol}>
            <RowShell
              symbol={row.symbol}
              onAsk={onAsk}
              className="flex min-h-11 items-start gap-3 px-1 py-2"
            >
              <span className="min-w-0 flex-1">
                <span className="block text-sm font-semibold text-foreground">{row.symbol}</span>
                <span className="block text-[11px] leading-5 text-muted-foreground">
                  {row.companyName}
                  {row.listDate && <> · فهرست {jalaliDayText(row.listDate.jalali)}</>}
                </span>
              </span>
              <span className="shrink-0 text-end">
                <span className="block text-sm font-semibold tabular-nums font-fanum text-foreground">
                  {sharePercent(row.percent)}
                </span>
                <span
                  className="block text-[11px] tabular-nums font-fanum text-muted-foreground"
                  title={fullShareCount(row.shares)}
                >
                  {shareCount(row.shares)}
                  {value && <> · {value}</>}
                </span>
              </span>
            </RowShell>
          </li>
        );
      })}
    </ol>
  );
}

function HoldingsTable({
  holder,
  onAsk,
}: {
  holder: ShareholderHoldingsHolder;
  onAsk?: (question: string) => void;
}) {
  return (
    <table className="w-full text-sm" data-testid="shareholder-holdings-table">
      <thead>
        <tr className="text-[11px] text-muted-foreground">
          <th className="px-2 py-1.5 text-start font-normal">نماد</th>
          <th className="px-2 py-1.5 text-start font-normal">شرکت</th>
          <th className="px-2 py-1.5 text-end font-normal">درصد</th>
          <th className="px-2 py-1.5 text-end font-normal">تعداد سهم</th>
          <th className="px-2 py-1.5 text-end font-normal">ارزش تقریبی</th>
        </tr>
      </thead>
      <tbody className="divide-y divide-hairline">
        {holder.rows.map((row) => (
          <tr key={row.symbol}>
            <td className="px-2 py-2 font-semibold">
              {onAsk ? (
                <button
                  type="button"
                  onClick={() => onAsk(shareholdersQuestion(row.symbol))}
                  title={shareholdersQuestion(row.symbol)}
                  className={cn("min-h-11 underline-offset-4 hover:underline", focusRing)}
                >
                  {row.symbol}
                </button>
              ) : (
                row.symbol
              )}
            </td>
            <td className="px-2 py-2 text-[12px] text-muted-foreground">
              {row.companyName}
              {row.listDate && <> · فهرست {jalaliDayText(row.listDate.jalali)}</>}
            </td>
            <td className="px-2 py-2 text-end font-semibold tabular-nums font-fanum">
              {sharePercent(row.percent)}
            </td>
            <td
              className="px-2 py-2 text-end tabular-nums font-fanum"
              title={fullShareCount(row.shares)}
            >
              {shareCount(row.shares)}
            </td>
            <td className="px-2 py-2 text-end tabular-nums font-fanum">
              {holdingValue(row.valueToman) ?? "—"}
            </td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
