import { ArrowDown, ArrowUp, LogIn, LogOut, X, type LucideIcon } from "lucide-react";
import { useId, useState, type ReactNode } from "react";
import {
  FUND_CAUSE_WORD,
  FUND_CHANGE_WORD,
  fundAmount,
  fundShareChange,
  fundShares,
  fundWeight,
  holdingName,
  isTradedChange,
  type FundHoldingChange,
  type FundPortfolioCard as FundPortfolioCardData,
  type FundPortfolioHolding,
} from "@/lib/chat/fund-portfolio";
import { persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

/*
 * Feature 179, change `changes-board`: the changes section of the fund portfolio card. Four counters that filter;
 * without a filter, the entries and exits side by side with large symbols, then the month's largest purchases and
 * sales on one scale. A click on a symbol opens its details under its section. Colour always comes with an icon and a
 * word. The answer picture (change `picture-top-part`) draws the counters and then the box each counter opens, every
 * symbol of each kind, without buttons and details; it has no board and no purchases and sales.
 */

const BOARD_LIMIT = 6;

type ChangeFilter = "NewEntry" | "FullExit" | "Increase" | "Decrease";
type Where = "board" | "flow";
type Tone = "up" | "down" | "plain";

const TONE: Record<
  Tone,
  { text: string; bar: string; track: string; panel: string; active: string }
> = {
  up: {
    text: "text-emerald",
    bar: "bg-emerald",
    track: "bg-emerald/20",
    panel: "bg-emerald/5 ring-emerald/40",
    active: "bg-emerald/15 ring-emerald/50",
  },
  down: {
    text: "text-rose",
    bar: "bg-rose",
    track: "bg-rose/20",
    panel: "bg-rose/5 ring-rose/40",
    active: "bg-rose/15 ring-rose/50",
  },
  plain: {
    text: "text-muted-foreground",
    bar: "bg-muted-foreground/60",
    track: "bg-muted",
    panel: "bg-muted/40 ring-hairline",
    active: "bg-muted ring-hairline",
  },
};

const FILTERS: ReadonlyArray<{
  id: ChangeFilter;
  label: string;
  tone: Tone;
  icon: LucideIcon;
  count: (card: FundPortfolioCardData) => number;
}> = [
  {
    id: "NewEntry",
    label: "ورود",
    tone: "up",
    icon: LogIn,
    count: (card) => card.counts.newEntries,
  },
  {
    id: "FullExit",
    label: "خروج",
    tone: "down",
    icon: LogOut,
    count: (card) => card.counts.fullExits,
  },
  {
    id: "Increase",
    label: "افزایش",
    tone: "up",
    icon: ArrowUp,
    count: (card) => card.counts.increases,
  },
  {
    id: "Decrease",
    label: "کاهش",
    tone: "down",
    icon: ArrowDown,
    count: (card) => card.counts.decreases,
  },
];

function toneOf(change: FundHoldingChange): Tone {
  if (change === "NewEntry" || change === "Increase") return "up";
  if (change === "FullExit" || change === "Decrease") return "down";
  return "plain";
}

const amount = (rial: number) => fundAmount(rial);
const share = (value: number, max: number) => (max > 0 ? value / max : 0);

export function FundPortfolioChanges({
  data,
  picture,
}: {
  data: FundPortfolioCardData;
  picture: boolean;
}) {
  const [filter, setFilter] = useState<ChangeFilter | null>(null);
  const [open, setOpen] = useState<{ key: string; where: Where } | null>(null);
  const baseId = useId();

  const toggle = (key: string, where: Where) =>
    setOpen((current) =>
      current && current.key === key && current.where === where ? null : { key, where },
    );
  const choose = (next: ChangeFilter | null) => {
    setFilter(next);
    setOpen(null);
  };
  const isOpen = (key: string, where: Where) =>
    !picture && open !== null && open.key === key && open.where === where;
  const opened = (where: Where, items: FundPortfolioHolding[]) =>
    !picture && open?.where === where ? items.find((item) => item.key === open.key) : undefined;
  const panelId = (where: Where) => `${baseId}-${where}`;
  const button = (holding: FundPortfolioHolding, where: Where) => ({
    open: isOpen(holding.key, where),
    controls: panelId(where),
    onToggle: () => toggle(holding.key, where),
  });

  const boardItems = filter ? filtered(data, filter) : [...data.newEntries, ...data.fullExits];
  const flowItems = [...data.topPurchases, ...data.topSales];

  return (
    <div
      className="space-y-3"
      onKeyDown={(event) => {
        if (event.key === "Escape" && open) {
          event.stopPropagation();
          setOpen(null);
        }
      }}
    >
      <h4 className="text-xs font-semibold text-foreground">تغییرات نسبت به ابتدای ماه</h4>
      <div className="grid grid-cols-4 gap-1.5" role="group" aria-label="فیلتر تغییرات">
        {FILTERS.map((item) => {
          const tone = TONE[item.tone];
          const active = filter === item.id;
          const Icon = item.icon;
          const content = (
            <>
              <span
                className={cn(
                  "block text-lg font-bold leading-6 tabular-nums font-fanum",
                  tone.text,
                )}
              >
                {persianCount(item.count(data))}
              </span>
              <span className="inline-flex items-center gap-1 text-[11px] text-muted-foreground">
                <Icon className={cn("size-3.5 shrink-0 rtl:-scale-x-100", tone.text)} aria-hidden />
                {item.label}
              </span>
            </>
          );
          return picture ? (
            <div key={item.id} className="rounded-lg py-1.5 text-center ring-1 ring-hairline">
              {content}
            </div>
          ) : (
            <button
              key={item.id}
              type="button"
              aria-pressed={active}
              onClick={() => choose(active ? null : item.id)}
              className={cn(
                "flex min-h-14 flex-col items-center justify-center rounded-lg py-1.5 text-center ring-1 transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
                active ? tone.active : "ring-hairline hover:bg-foreground/5",
              )}
            >
              {content}
            </button>
          );
        })}
      </div>

      {picture ? (
        // The picture draws the box each counter opens, in counter order; a kind without symbols has no box.
        <div className="space-y-2">
          {FILTERS.map((item) => {
            const items = filtered(data, item.id);
            return items.length === 0 ? null : (
              <FilteredColumn
                key={item.id}
                filter={item.id}
                items={items}
                picture
                button={(holding) => button(holding, "board")}
              />
            );
          })}
        </div>
      ) : filter ? (
        <FilteredColumn
          filter={filter}
          items={filtered(data, filter)}
          picture={picture}
          button={(holding) => button(holding, "board")}
        />
      ) : (
        <div className="grid grid-cols-2 gap-2">
          <BoardColumn
            title="ورود به پرتفوی"
            hint="وزن"
            icon={LogIn}
            tone="up"
            count={data.counts.newEntries}
            empty="این ماه نماد تازه‌ای وارد نشد."
            items={data.newEntries}
            figure={(holding) => fundWeight(holding.endingWeight)}
            value={(holding) => holding.endingWeight ?? 0}
            picture={picture}
            onAll={() => choose("NewEntry")}
            button={(holding) => button(holding, "board")}
          />
          <BoardColumn
            title="خروج کامل"
            hint="فروش"
            icon={LogOut}
            tone="down"
            count={data.counts.fullExits}
            empty="این ماه از هیچ نمادی کامل خارج نشد."
            items={data.fullExits}
            figure={(holding) => amount(holding.saleAmount)}
            value={(holding) => holding.saleAmount}
            picture={picture}
            onAll={() => choose("FullExit")}
            button={(holding) => button(holding, "board")}
          />
        </div>
      )}
      <DetailsSlot
        id={panelId("board")}
        holding={opened("board", boardItems)}
        onClose={() => setOpen(null)}
      />

      {!picture && !filter && flowItems.length > 0 && (
        <div className="space-y-1">
          <h4 className="flex items-baseline justify-between gap-2 text-xs font-semibold text-foreground">
            <span>بیشترین خرید و فروش ماه</span>
          </h4>
          <Flow data={data} picture={picture} button={(holding) => button(holding, "flow")} />
          <DetailsSlot
            id={panelId("flow")}
            holding={opened("flow", flowItems)}
            onClose={() => setOpen(null)}
          />
        </div>
      )}

      {data.bonusShareLines > 0 && (
        <p className="text-[11px] leading-5 text-muted-foreground">
          سهام جایزهٔ افزایش سرمایه (خرید با بهای صفر) در خرید ماه شمرده نشده است.
        </p>
      )}
      {((data.transferPurchases ?? 0) > 0 || (data.transferSales ?? 0) > 0) && (
        <p className="text-[11px] leading-5 text-muted-foreground">
          خرید و فروش ماه شامل{" "}
          {fundAmount(Math.max(data.transferPurchases ?? 0, data.transferSales ?? 0))} جابه‌جایی
          نماد است (انتقال از نماد قدیمی به نماد جدید، نه معامله) و در بیشترین خرید و فروش نیامده
          است.
        </p>
      )}
    </div>
  );
}

function filtered(card: FundPortfolioCardData, change: ChangeFilter): FundPortfolioHolding[] {
  if (change === "FullExit") return card.fullExits;
  if (change === "NewEntry") return card.newEntries;
  // Change portfolio-accuracy: a holding moved only by a capital increase or a transfer is not an increase or a
  // decrease of the fund's trading (the counters leave it out too).
  return card.holdings.filter((holding) => holding.change === change && isTradedChange(holding));
}

type ButtonProps = { open: boolean; controls: string; onToggle: () => void };

function BoardColumn({
  title,
  hint,
  icon: Icon,
  tone,
  count,
  empty,
  items,
  figure,
  value,
  picture,
  onAll,
  button,
}: {
  title: string;
  hint: string;
  icon: LucideIcon;
  tone: Tone;
  count: number;
  empty: string;
  items: FundPortfolioHolding[];
  figure: (holding: FundPortfolioHolding) => string;
  value: (holding: FundPortfolioHolding) => number;
  picture: boolean;
  onAll: () => void;
  button: (holding: FundPortfolioHolding) => ButtonProps;
}) {
  const style = TONE[tone];
  const shown = picture ? items : items.slice(0, BOARD_LIMIT);
  const max = Math.max(0, ...items.map(value));
  return (
    <div className={cn("min-w-0 rounded-xl p-2 ring-1", style.panel)}>
      <div className="mb-1 flex flex-wrap items-center gap-x-1.5 px-1">
        <Icon className={cn("size-4 shrink-0 rtl:-scale-x-100", style.text)} aria-hidden />
        <span className={cn("text-xs font-bold", style.text)}>{title}</span>
        <span className="text-[11px] tabular-nums font-fanum text-muted-foreground">
          {persianCount(count)} نماد
        </span>
        <span className="basis-full text-[10px] text-muted-foreground">{hint}</span>
      </div>
      {items.length === 0 ? (
        <p className="px-1 py-2 text-[11px] leading-5 text-muted-foreground">{empty}</p>
      ) : (
        <ul className="space-y-0.5">
          {shown.map((holding) => (
            <li key={holding.key}>
              <SymbolItem
                holding={holding}
                tone={tone}
                figure={figure(holding)}
                bar={share(value(holding), max)}
                picture={picture}
                {...button(holding)}
              />
            </li>
          ))}
        </ul>
      )}
      {!picture && items.length > BOARD_LIMIT && (
        <button
          type="button"
          onClick={onAll}
          className={cn(
            "mt-1 min-h-11 w-full rounded-lg text-xs font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
            style.text,
          )}
        >
          همه ({persianCount(items.length)})
        </button>
      )}
    </div>
  );
}

function FilteredColumn({
  filter,
  items,
  picture,
  button,
}: {
  filter: ChangeFilter;
  items: FundPortfolioHolding[];
  picture: boolean;
  button: (holding: FundPortfolioHolding) => ButtonProps;
}) {
  const meta = FILTERS.find((item) => item.id === filter)!;
  const style = TONE[meta.tone];
  const Icon = meta.icon;
  const figure = (holding: FundPortfolioHolding) =>
    filter === "NewEntry"
      ? fundWeight(holding.endingWeight)
      : filter === "FullExit"
        ? amount(holding.saleAmount)
        : (fundShareChange(holding.quantityChangePercent) ?? "—");
  const value = (holding: FundPortfolioHolding) =>
    filter === "NewEntry"
      ? (holding.endingWeight ?? 0)
      : filter === "FullExit"
        ? holding.saleAmount
        : 0;
  const max = Math.max(0, ...items.map(value));
  return (
    <div className={cn("rounded-xl p-2 ring-1", style.panel)}>
      <p className="mb-1 flex items-center gap-1.5 px-1">
        <Icon className={cn("size-4 shrink-0 rtl:-scale-x-100", style.text)} aria-hidden />
        <span className={cn("text-xs font-bold", style.text)}>
          {FUND_CHANGE_WORD[filter]} ({persianCount(items.length)})
        </span>
      </p>
      <ul className="grid grid-cols-2 gap-x-2 gap-y-0.5">
        {items.map((holding) => (
          <li key={holding.key} className="min-w-0">
            <SymbolItem
              holding={holding}
              tone={meta.tone}
              figure={figure(holding)}
              bar={max > 0 ? share(value(holding), max) : null}
              picture={picture}
              {...button(holding)}
            />
          </li>
        ))}
      </ul>
    </div>
  );
}

function SymbolItem({
  holding,
  tone,
  figure,
  bar,
  picture,
  open,
  controls,
  onToggle,
}: {
  holding: FundPortfolioHolding;
  tone: Tone;
  figure: string;
  bar: number | null;
  picture: boolean;
} & ButtonProps) {
  const style = TONE[tone];
  const name = holdingName(holding);
  const body = (
    <>
      <span className="flex min-w-0 items-baseline justify-between gap-1.5">
        <span className="flex min-w-0 items-center gap-1">
          <span className="truncate text-[17px] font-bold leading-6 text-foreground">{name}</span>
          {!holding.isResolved && <UnresolvedTag />}
        </span>
        <span
          className="shrink-0 text-[11px] tabular-nums font-fanum text-muted-foreground"
          dir="auto"
        >
          {figure}
        </span>
      </span>
      {bar !== null && (
        <span className={cn("block h-1 overflow-hidden rounded-full", style.track)} aria-hidden>
          <span
            className={cn("block h-full rounded-full", style.bar)}
            style={{ width: `${Math.max(4, bar * 100)}%` }}
          />
        </span>
      )}
    </>
  );
  if (picture) return <div className="grid gap-1 px-1.5 py-1.5">{body}</div>;
  return (
    <button
      type="button"
      aria-expanded={open}
      aria-controls={controls}
      aria-label={`${name}، ${FUND_CHANGE_WORD[holding.change]}، ${figure}`}
      onClick={onToggle}
      className={cn(
        "grid min-h-11 w-full gap-1 rounded-lg px-1.5 py-1.5 text-start transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
        open ? style.active : "hover:bg-foreground/5",
      )}
    >
      {body}
    </button>
  );
}

function Flow({
  data,
  picture,
  button,
}: {
  data: FundPortfolioCardData;
  picture: boolean;
  button: (holding: FundPortfolioHolding) => ButtonProps;
}) {
  const max = Math.max(
    0,
    ...data.topPurchases.map((holding) => holding.purchaseAmount),
    ...data.topSales.map((holding) => holding.saleAmount),
  );
  const group = (
    title: string,
    tone: Tone,
    Icon: LucideIcon,
    items: FundPortfolioHolding[],
    value: (holding: FundPortfolioHolding) => number,
  ) =>
    items.length === 0 ? null : (
      <div>
        <p className={cn("mt-1 flex items-center gap-1 text-[11px] font-bold", TONE[tone].text)}>
          <Icon className="size-3.5 shrink-0" aria-hidden />
          {title}
        </p>
        <ul>
          {items.map((holding) => (
            <li key={holding.key}>
              <FlowRow
                holding={holding}
                tone={tone}
                word={title}
                amount={value(holding)}
                max={max}
                picture={picture}
                {...button(holding)}
              />
            </li>
          ))}
        </ul>
      </div>
    );
  return (
    <div data-testid="fund-portfolio-flow">
      {group("خرید", "up", ArrowUp, data.topPurchases, (holding) => holding.purchaseAmount)}
      {group("فروش", "down", ArrowDown, data.topSales, (holding) => holding.saleAmount)}
    </div>
  );
}

function FlowRow({
  holding,
  tone,
  word,
  amount: value,
  max,
  picture,
  open,
  controls,
  onToggle,
}: {
  holding: FundPortfolioHolding;
  tone: Tone;
  word: string;
  amount: number;
  max: number;
  picture: boolean;
} & ButtonProps) {
  const style = TONE[tone];
  const name = holdingName(holding);
  const figure = amount(value);
  const body = (
    <>
      <span className="flex min-w-0 items-center gap-1">
        <span className="truncate text-base font-bold text-foreground">{name}</span>
        {!holding.isResolved && <UnresolvedTag />}
      </span>
      <span className="h-3 overflow-hidden rounded bg-muted" aria-hidden>
        <span
          className={cn("block h-full rounded", style.bar)}
          data-testid="fund-portfolio-flow-bar"
          style={{ width: `${Math.max(2, share(value, max) * 100)}%` }}
        />
      </span>
      <span className="text-end text-xs font-semibold tabular-nums font-fanum text-foreground">
        {figure}
      </span>
    </>
  );
  const layout = "grid grid-cols-[5rem_minmax(0,1fr)_auto] items-center gap-2 px-1.5";
  if (picture) return <div className={cn(layout, "py-1.5")}>{body}</div>;
  return (
    <button
      type="button"
      aria-expanded={open}
      aria-controls={controls}
      aria-label={`${name}، ${word}، ${figure}`}
      onClick={onToggle}
      className={cn(
        layout,
        "min-h-11 w-full rounded-lg text-start transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
        open ? style.active : "hover:bg-foreground/5",
      )}
    >
      {body}
    </button>
  );
}

function DetailsSlot({
  id,
  holding,
  onClose,
}: {
  id: string;
  holding: FundPortfolioHolding | undefined;
  onClose: () => void;
}) {
  return <div id={id}>{holding ? <Details holding={holding} onClose={onClose} /> : null}</div>;
}

function Details({ holding, onClose }: { holding: FundPortfolioHolding; onClose: () => void }) {
  const tone = toneOf(holding.change);
  const style = TONE[tone];
  const name = holdingName(holding);
  const change =
    holding.change === "Increase" || holding.change === "Decrease"
      ? fundShareChange(holding.quantityChangePercent)
      : null;
  const money = (rial: number | null) => (rial ? amount(rial) : "—");
  const cause = holding.cause ? FUND_CAUSE_WORD[holding.cause] : undefined;
  return (
    <section
      className={cn("rounded-xl p-3 ring-1", style.panel)}
      aria-label={`جزئیات ${name}`}
      data-testid="fund-portfolio-details"
    >
      <div className="flex min-w-0 items-center gap-2">
        <span className="truncate text-xl font-bold text-foreground">{name}</span>
        <span
          className={cn(
            "shrink-0 rounded-full px-2 py-0.5 text-[11px] font-semibold tabular-nums font-fanum ring-1",
            style.text,
            style.panel,
          )}
        >
          {FUND_CHANGE_WORD[holding.change]}
          {change && (
            <span dir="ltr" className="ms-1">
              {change}
            </span>
          )}
        </span>
        {holding.bonusShares && (
          <span className="shrink-0 rounded bg-gold/15 px-1.5 text-[11px] text-foreground">
            سهام جایزه
          </span>
        )}
        {cause && <CauseTag text={cause} />}
        {!holding.isResolved && <UnresolvedTag />}
        <button
          type="button"
          onClick={onClose}
          aria-label="بستن جزئیات"
          className="ms-auto grid size-11 shrink-0 place-items-center rounded-lg text-muted-foreground hover:bg-foreground/5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
        >
          <X className="size-4" aria-hidden />
        </button>
      </div>
      {holding.symbol && holding.name !== holding.symbol && (
        <p className="text-xs text-muted-foreground">{holding.name}</p>
      )}
      <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-2 text-sm">
        <Fact label="تعداد سهم، ابتدا ← پایان ماه" wide>
          {fundShares(holding.beginningQuantity)} ← {fundShares(holding.endingQuantity)}
        </Fact>
        <Fact label="وزن پایان ماه">{fundWeight(holding.endingWeight)}</Fact>
        <Fact label="ارزش پایان ماه">{money(holding.endingValue)}</Fact>
        <Fact label="خرید ماه">{money(holding.purchaseAmount)}</Fact>
        <Fact label="فروش ماه">{money(holding.saleAmount)}</Fact>
        {(holding.capitalIncreaseQuantity ?? 0) > 0 && (
          <Fact label="سهام افزایش سرمایه">{fundShares(holding.capitalIncreaseQuantity ?? 0)}</Fact>
        )}
        {holding.tradeChangePercent !== undefined &&
          holding.tradeChangePercent !== null &&
          holding.cause === "Mixed" && (
            <Fact label="تغییر ناشی از معاملات">
              <span dir="ltr">{fundShareChange(holding.tradeChangePercent)}</span>
            </Fact>
          )}
        {holding.transfer && (
          <Fact label="انتقال از نماد قدیمی" wide>
            {holding.transfer.fromName} · {fundShares(holding.transfer.quantity)} سهم
          </Fact>
        )}
        {(holding.unexplainedQuantity ?? 0) !== 0 && (
          <Fact label="اختلاف تعداد در خود گزارش" wide>
            {fundShares(holding.unexplainedQuantity ?? 0)} سهم (علت نامشخص)
          </Fact>
        )}
      </dl>
      {holding.cause === "CorporateAction" && (
        <p className="mt-2 text-xs text-muted-foreground">
          تغییر تعداد سهم ناشی از افزایش سرمایه است؛ بدون خرید و فروش طی دوره.
        </p>
      )}
    </section>
  );
}

function Fact({ label, wide, children }: { label: string; wide?: boolean; children: ReactNode }) {
  return (
    <div className={cn("min-w-0", wide && "col-span-2")}>
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd className="font-semibold tabular-nums font-fanum text-foreground">{children}</dd>
    </div>
  );
}

export function UnresolvedTag() {
  return (
    <span className="shrink-0 rounded bg-gold/15 px-1 text-[10px] text-muted-foreground">
      نام گزارش
    </span>
  );
}

/** Change portfolio-accuracy: what moved a holding when it was not (only) trading. */
export function CauseTag({ text }: { text: string }) {
  return (
    <span className="shrink-0 rounded bg-sky-500/10 px-1 text-[10px] text-foreground">{text}</span>
  );
}
