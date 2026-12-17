import {
  ArrowDown,
  ArrowUp,
  ChevronDown,
  Landmark,
  LogIn,
  LogOut,
  X,
  type LucideIcon,
} from "lucide-react";
import { useId, useState, type ReactNode } from "react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  FUND_CHANGE_WORD,
  fundAmount,
  fundMonth,
  fundShares,
  fundWeight,
} from "@/lib/chat/fund-portfolio";
import {
  FUND_HOLDERS_SOURCE_LINE,
  fundHoldersMonthsWord,
  fundHoldersBasisLine,
  fundHoldersWindowLabel,
  fullWindowMonths,
  latestFullMonth,
  fundPortfolioQuestion,
  holderFundName,
  listOrder,
  type FundHoldersCard as FundHoldersCardData,
  type FundHoldersFund,
  type FundHoldersListId,
} from "@/lib/chat/fund-holders";
import { persianCount } from "@/lib/format/fund-portfolio";
import { cn } from "@/lib/utils";

/*
 * Feature 180: which funds hold, entered, left, bought or sold one share, in the visual language of the 179 changes
 * board. Header with the window, tiles, holders per month, the asked list open and the other lists folded with their
 * counts, details of a fund on click with the «پرتفوی کامل این صندوق» button, source line. Colour always comes with
 * an icon and a word. Nothing scrolls sideways: rows wrap and names truncate within the card (360 px phones included).
 * The answer picture shows the same view without buttons and without details. No advice wording.
 */

const LIST_LIMIT = 10;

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
    text: "text-foreground",
    bar: "bg-sky-500",
    track: "bg-muted",
    panel: "bg-muted/30 ring-hairline",
    active: "bg-muted ring-hairline",
  },
};

interface ListMeta {
  title: string;
  tone: Tone;
  icon: LucideIcon;
  empty: string;
  hint: (card: FundHoldersCardData) => string;
  figure: (fund: FundHoldersFund, card: FundHoldersCardData) => string;
  value: (fund: FundHoldersFund, card: FundHoldersCardData) => number;
}

const holderFigure = (fund: FundHoldersFund, card: FundHoldersCardData) =>
  card.order === "value"
    ? fundAmount(fund.endingValue)
    : card.order === "quantity"
      ? `${fundShares(fund.endingQuantity)} سهم`
      : fundWeight(fund.endingWeight);
const holderValue = (fund: FundHoldersFund, card: FundHoldersCardData) =>
  card.order === "value"
    ? (fund.endingValue ?? 0)
    : card.order === "quantity"
      ? fund.endingQuantity
      : (fund.endingWeight ?? 0);

const LISTS: Record<FundHoldersListId, ListMeta> = {
  holders: {
    title: "صندوق‌های دارنده",
    tone: "plain",
    icon: Landmark,
    empty: "در آخرین ماه هیچ صندوقی این سهم را نداشت.",
    hint: (card) =>
      card.order === "value"
        ? "ارزش"
        : card.order === "quantity"
          ? "تعداد سهم"
          : "وزن در دارایی صندوق",
    figure: holderFigure,
    value: holderValue,
  },
  entries: {
    title: "ورود",
    tone: "up",
    icon: LogIn,
    empty: "در این دوره صندوقی وارد این سهم نشد.",
    hint: () => "ماه ورود · وزن",
    figure: (fund) => `${fundMonth(fund.eventPeriodEndJalali)} · ${fundWeight(fund.eventWeight)}`,
    value: (fund) => fund.eventWeight ?? 0,
  },
  exits: {
    title: "خروج کامل",
    tone: "down",
    icon: LogOut,
    empty: "در این دوره صندوقی از این سهم کامل خارج نشد.",
    hint: () => "ماه خروج · فروش",
    figure: (fund) => `${fundMonth(fund.eventPeriodEndJalali)} · ${fundAmount(fund.saleAmount)}`,
    value: (fund) => fund.saleAmount,
  },
  buyers: {
    title: "خرید",
    tone: "up",
    icon: ArrowUp,
    empty: "در این دوره صندوقی این سهم را نخرید.",
    hint: () => "خرید دوره",
    figure: (fund) => fundAmount(fund.purchaseAmount),
    value: (fund) => fund.purchaseAmount,
  },
  sellers: {
    title: "فروش",
    tone: "down",
    icon: ArrowDown,
    empty: "در این دوره صندوقی این سهم را نفروخت.",
    hint: () => "فروش دوره",
    figure: (fund) => fundAmount(fund.saleAmount),
    value: (fund) => fund.saleAmount,
  },
};

const share = (value: number, max: number) => (max > 0 ? value / max : 0);

export function FundHoldersCard({
  data,
  onAskFund,
}: {
  data: FundHoldersCardData;
  /** Sends a question as the user would (OQ-325). Absent in read-only views and pictures. */
  onAskFund?: (question: string) => void;
}) {
  const picture = useIsAnswerPicture();
  const order = listOrder(data.measure);
  const [expanded, setExpanded] = useState<ReadonlySet<FundHoldersListId>>(
    () => new Set([order[0]]),
  );
  const toggle = (list: FundHoldersListId) =>
    setExpanded((current) => {
      const next = new Set(current);
      if (next.has(list)) next.delete(list);
      else next.add(list);
      return next;
    });
  const latest = latestFullMonth(data);
  const basisLine = fundHoldersBasisLine(data);

  return (
    <section
      className="min-w-0 space-y-4 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={`صندوق‌ها و ${data.symbol}`}
      data-testid="fund-holders-card"
    >
      <header className="min-w-0 space-y-0.5">
        <h3 className="text-sm font-semibold text-foreground">
          صندوق‌ها و {data.symbol} — {fundHoldersWindowLabel(data)}
        </h3>
        {data.companyName !== data.symbol && (
          <p className="truncate text-[11px] text-muted-foreground">{data.companyName}</p>
        )}
        {data.capped && (
          <p className="text-[11px] leading-5 text-muted-foreground">
            پاسخ برای {fundHoldersMonthsWord(fullWindowMonths(data).length)} ماه اخیر است؛ بیش از شش
            ماه پاسخ داده نمی‌شود.
          </p>
        )}
      </header>

      <Tiles data={data} />

      {data.perMonth.length > 1 && <HoldersPerMonth data={data} />}

      <div className="space-y-2">
        {order.map((list, index) => (
          <FundList
            key={list}
            list={list}
            data={data}
            open={picture ? index === 0 : expanded.has(list)}
            picture={picture}
            onToggle={() => toggle(list)}
            onAskFund={onAskFund}
          />
        ))}
      </div>

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{FUND_HOLDERS_SOURCE_LINE}</p>
        {basisLine ? (
          <p data-testid="fund-holders-basis">{basisLine}</p>
        ) : (
          <p>
            بر اساس گزارش {persianCount(data.fundsOnFile)} صندوق؛{" "}
            {persianCount(data.fundsInLatestMonth)} صندوق گزارش {fundMonth(latest.periodEndJalali)}{" "}
            را دارند.
          </p>
        )}
        {data.unresolvedNotCounted > 0 && (
          <p>
            {persianCount(data.unresolvedNotCounted)} نام سهم در گزارش‌های این دوره هنوز نماد ندارد
            و برای هیچ سهمی شمرده نشده است.
          </p>
        )}
      </footer>
    </section>
  );
}

function Tiles({ data }: { data: FundHoldersCardData }) {
  const { tiles } = data;
  const several = fullWindowMonths(data).length > 1;
  const net = tiles.netPurchase;
  return (
    <dl className="grid grid-cols-2 gap-2">
      <Tile
        label="صندوق‌های دارنده"
        value={persianCount(tiles.holdersNow)}
        note={several ? `ابتدای دوره ${persianCount(tiles.holdersAtStart)}` : undefined}
      />
      <Tile
        label="خالص خرید − فروش"
        value={`${net < 0 ? "−" : ""}${fundAmount(Math.abs(net))}`}
        tone={net > 0 ? "up" : net < 0 ? "down" : undefined}
        word={net > 0 ? "خالص خرید" : net < 0 ? "خالص فروش" : undefined}
      />
      <Tile label="ورود" value={persianCount(tiles.entries)} tone="up" icon={LogIn} />
      <Tile label="خروج کامل" value={persianCount(tiles.exits)} tone="down" icon={LogOut} />
    </dl>
  );
}

function Tile({
  label,
  value,
  unit,
  note,
  tone,
  icon: Icon,
  word,
}: {
  label: string;
  value: string;
  unit?: string;
  note?: string;
  tone?: Tone;
  icon?: LucideIcon;
  word?: string;
}) {
  return (
    <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
      <dt className="inline-flex items-center gap-1 text-[11px] text-muted-foreground">
        {Icon && (
          <Icon
            className={cn("size-3.5 shrink-0 rtl:-scale-x-100", tone && TONE[tone].text)}
            aria-hidden
          />
        )}
        {label}
      </dt>
      <dd
        className={cn(
          "text-sm font-semibold tabular-nums font-fanum",
          tone ? TONE[tone].text : "text-foreground",
        )}
      >
        {value}
        {unit && <span className="ms-1 text-[10px] font-normal text-muted-foreground">{unit}</span>}
        {word && <span className="sr-only"> {word}</span>}
      </dd>
      {note && (
        <dd className="text-[10px] tabular-nums font-fanum text-muted-foreground">{note}</dd>
      )}
    </div>
  );
}

function HoldersPerMonth({ data }: { data: FundHoldersCardData }) {
  const max = Math.max(0, ...data.perMonth.map((month) => month.holders));
  return (
    <div className="space-y-1.5" data-testid="fund-holders-per-month">
      <h4 className="text-xs font-semibold text-foreground">صندوق‌های دارنده در هر ماه</h4>
      <ul className="space-y-1">
        {data.perMonth.map((month) => (
          <li
            key={month.periodEndDate}
            className="grid grid-cols-[4.5rem_minmax(0,1fr)_auto] items-center gap-2 text-[11px]"
          >
            <span className="truncate text-muted-foreground">
              {fundMonth(month.periodEndJalali)}
              {month.isPartial && <span className="block text-[10px]">ناقص</span>}
            </span>
            <span className="h-2.5 overflow-hidden rounded bg-muted" aria-hidden>
              <span
                className="block h-full rounded bg-sky-500"
                style={{ width: `${Math.max(2, share(month.holders, max) * 100)}%` }}
              />
            </span>
            <span className="tabular-nums font-fanum text-foreground">
              {persianCount(month.holders)}
              <span className="text-muted-foreground"> از {persianCount(month.funds)}</span>
            </span>
          </li>
        ))}
      </ul>
    </div>
  );
}

function FundList({
  list,
  data,
  open,
  picture,
  onToggle,
  onAskFund,
}: {
  list: FundHoldersListId;
  data: FundHoldersCardData;
  open: boolean;
  picture: boolean;
  onToggle: () => void;
  onAskFund?: (question: string) => void;
}) {
  const meta = LISTS[list];
  const style = TONE[meta.tone];
  const Icon = meta.icon;
  const items = data[list];
  const count = data.counts[list];
  const [showAll, setShowAll] = useState(false);
  const [selected, setSelected] = useState<string | null>(null);
  const panelId = useId();
  const listId = useId();
  const shown = picture || showAll ? items : items.slice(0, LIST_LIMIT);
  const max = Math.max(0, ...items.map((fund) => meta.value(fund, data)));
  const opened = picture ? undefined : items.find((fund) => fund.fundId === selected);

  const heading = (
    <>
      <Icon className={cn("size-4 shrink-0 rtl:-scale-x-100", style.text)} aria-hidden />
      <span className={cn("text-xs font-bold", style.text)}>{meta.title}</span>
      {/* BUG-169: the picture capture measures text a little wider; a tight count must not wrap under the row. */}
      <span
        className={cn(
          "text-[11px] tabular-nums font-fanum text-muted-foreground",
          picture && "whitespace-nowrap",
        )}
      >
        {persianCount(count)} صندوق
      </span>
    </>
  );

  return (
    <div
      className={cn("min-w-0 rounded-xl p-2 ring-1", style.panel)}
      data-testid={`fund-holders-list-${list}`}
      onKeyDown={(event) => {
        if (event.key === "Escape" && selected) {
          event.stopPropagation();
          setSelected(null);
        }
      }}
    >
      {picture ? (
        <p className="flex flex-nowrap items-center gap-1.5 whitespace-nowrap px-1 py-1.5">
          {heading}
        </p>
      ) : (
        <button
          type="button"
          aria-expanded={open}
          aria-controls={listId}
          onClick={onToggle}
          className="flex min-h-11 w-full items-center gap-1.5 rounded-lg px-1 text-start focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
        >
          {heading}
          <ChevronDown
            className={cn(
              "ms-auto size-4 shrink-0 text-muted-foreground transition-transform",
              open && "rotate-180",
            )}
            aria-hidden
          />
        </button>
      )}
      {open && (
        <div id={listId} className="space-y-1">
          {items.length > 0 && (
            <p
              className={cn(
                "px-1 text-[10px] text-muted-foreground",
                picture && "whitespace-nowrap",
              )}
            >
              {meta.hint(data)}
            </p>
          )}
          {items.length === 0 ? (
            <p className="px-1 py-1 text-[11px] leading-5 text-muted-foreground">{meta.empty}</p>
          ) : (
            <ul className="space-y-0.5">
              {shown.map((fund) => (
                <li key={fund.fundId}>
                  <FundRow
                    fund={fund}
                    tone={meta.tone}
                    figure={meta.figure(fund, data)}
                    bar={share(meta.value(fund, data), max)}
                    picture={picture}
                    open={selected === fund.fundId}
                    controls={panelId}
                    onToggle={() =>
                      setSelected((current) => (current === fund.fundId ? null : fund.fundId))
                    }
                  />
                </li>
              ))}
            </ul>
          )}
          {!picture && items.length > LIST_LIMIT && (
            <button
              type="button"
              onClick={() => setShowAll((value) => !value)}
              className={cn(
                "min-h-11 w-full rounded-lg text-xs font-medium focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40",
                style.text,
              )}
            >
              {showAll
                ? `فقط ${persianCount(LIST_LIMIT)} صندوق اول`
                : `همه (${persianCount(items.length)})`}
            </button>
          )}
          {count > items.length && (
            <p className="px-1 text-[11px] text-muted-foreground">
              {persianCount(items.length)} صندوق از {persianCount(count)} صندوق نشان داده شده است.
            </p>
          )}
          <div id={panelId}>
            {opened && (
              <Details
                fund={opened}
                tone={meta.tone}
                onClose={() => setSelected(null)}
                onAskFund={onAskFund}
              />
            )}
          </div>
        </div>
      )}
    </div>
  );
}

function FundRow({
  fund,
  tone,
  figure,
  bar,
  picture,
  open,
  controls,
  onToggle,
}: {
  fund: FundHoldersFund;
  tone: Tone;
  figure: string;
  bar: number;
  picture: boolean;
  open: boolean;
  controls: string;
  onToggle: () => void;
}) {
  const style = TONE[tone];
  const name = holderFundName(fund);
  const subtitle = fund.officialName && fund.officialName !== name ? fund.officialName : null;
  const body = (
    <>
      <span className="flex min-w-0 items-baseline justify-between gap-1.5">
        <span className="min-w-0">
          <span className="block truncate text-[17px] font-bold leading-6 text-foreground">
            {name}
          </span>
          {subtitle && (
            <span className="block truncate text-[11px] text-muted-foreground">{subtitle}</span>
          )}
        </span>
        <span className="shrink-0 text-end text-[11px] tabular-nums font-fanum text-muted-foreground">
          <span className="block">{figure}</span>
          {!fund.filedLatestMonth && (
            <span className="block text-[10px]">تا {fundMonth(fund.latestPeriodEndJalali)}</span>
          )}
        </span>
      </span>
      <span className={cn("block h-1 overflow-hidden rounded-full", style.track)} aria-hidden>
        <span
          className={cn("block h-full rounded-full", style.bar)}
          style={{ width: `${Math.max(4, bar * 100)}%` }}
        />
      </span>
    </>
  );
  if (picture) return <div className="grid gap-1 px-1.5 py-1.5">{body}</div>;
  return (
    <button
      type="button"
      aria-expanded={open}
      aria-controls={controls}
      aria-label={`${name}، ${figure}`}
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

function Details({
  fund,
  tone,
  onClose,
  onAskFund,
}: {
  fund: FundHoldersFund;
  tone: Tone;
  onClose: () => void;
  onAskFund?: (question: string) => void;
}) {
  const style = TONE[tone];
  const name = holderFundName(fund);
  const money = (rial: number) => (rial ? fundAmount(rial) : "—");
  return (
    <section
      className={cn("mt-1 rounded-xl bg-surface p-3 ring-1", style.panel)}
      aria-label={`جزئیات ${name}`}
      data-testid="fund-holders-details"
    >
      <div className="flex min-w-0 items-center gap-2">
        <span className="truncate text-xl font-bold text-foreground">{name}</span>
        <span className="shrink-0 rounded-full px-2 py-0.5 text-[11px] font-semibold ring-1 ring-hairline">
          {FUND_CHANGE_WORD[fund.latestChange]}
        </span>
        <button
          type="button"
          onClick={onClose}
          aria-label="بستن جزئیات"
          className="ms-auto grid size-11 shrink-0 place-items-center rounded-lg text-muted-foreground hover:bg-foreground/5 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
        >
          <X className="size-4" aria-hidden />
        </button>
      </div>
      {fund.officialName && fund.officialName !== name && (
        <p className="text-xs text-muted-foreground">{fund.officialName}</p>
      )}
      <ul className="mt-2 space-y-1 text-xs" aria-label="تعداد سهم در هر ماه">
        {fund.history.map((month) => (
          <li
            key={month.periodEndDate}
            className="grid grid-cols-[4.5rem_minmax(0,1fr)_auto] items-baseline gap-2"
          >
            <span className="truncate text-muted-foreground">
              {fundMonth(month.periodEndJalali)}
            </span>
            <span className="truncate tabular-nums font-fanum text-foreground">
              {fundShares(month.endingQuantity)} سهم
            </span>
            <span className="tabular-nums font-fanum text-muted-foreground">
              {fundWeight(month.endingWeight)}
            </span>
          </li>
        ))}
      </ul>
      <dl className="mt-2 grid grid-cols-2 gap-x-3 gap-y-2 text-sm">
        <Fact label="خرید دوره">{money(fund.purchaseAmount)}</Fact>
        <Fact label="فروش دوره">{money(fund.saleAmount)}</Fact>
      </dl>
      {onAskFund && (
        <button
          type="button"
          onClick={() => onAskFund(fundPortfolioQuestion(fund))}
          className="mt-3 min-h-11 w-full rounded-lg bg-emerald/10 px-3 text-sm font-semibold text-emerald ring-1 ring-emerald/30 hover:bg-emerald/15 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40"
        >
          پرتفوی کامل این صندوق
        </button>
      )}
    </section>
  );
}

function Fact({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-[11px] text-muted-foreground">{label}</dt>
      <dd className="font-semibold tabular-nums font-fanum text-foreground">{children}</dd>
    </div>
  );
}
