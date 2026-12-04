import { useEffect, useId, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { ArrowDownRight, ArrowUpRight, LogIn, LogOut, type LucideIcon } from "lucide-react";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import {
  MAJOR_SHAREHOLDERS_CAPITAL_NOTE,
  MAJOR_SHAREHOLDERS_CROSSING_NOTE,
  MAJOR_SHAREHOLDERS_SOURCE_LINE,
  MAJOR_SHAREHOLDERS_VALUE_NOTE,
  dayLabel,
  baseLine,
  changeSetOf,
  changeWord,
  fullShareCount,
  isUnchangedLatest,
  isUp,
  jalaliDayText,
  percentagePoints,
  periodLine,
  persianInteger,
  shareCount,
  shareParts,
  sharePercent,
  tomanValue,
  unchangedLatestSentence,
  unchangedSinceLabel,
  windowLabel,
  windowTitle,
  type MajorShareholdersCard as MajorShareholdersCardData,
  type MajorShareholdersChange,
  type MajorShareholdersChangeSet,
  type MajorShareholdersView,
  type MajorShareholdersWindow,
} from "@/lib/chat/major-shareholders";
import { cn } from "@/lib/utils";

/**
 * Feature 182: the major shareholders (1% or more) of one share, in the visual language of the fund cards (179, 180).
 * Two views behind one switch: «تغییرها» (who bought, sold, entered or left the list, for the latest change or the last
 * 7, 30 or 90 days) and «همهٔ سهامداران» (the latest list, with each holder's change on its row). Green and red always
 * come with an icon and a word. The words «خرید» and «فروش» are used only where the share count is known; crossing 1%
 * is an entry to or an exit from the list.
 *
 * In an answer picture the card shows the view it is given, without controls. No advice wording.
 */

const WIDE_FROM = 640;

const TONE = {
  up: { text: "text-emerald", soft: "bg-emerald/10", bar: "bg-emerald" },
  down: { text: "text-rose", soft: "bg-rose/10", bar: "bg-rose" },
} as const;

const KIND_ICON: Record<MajorShareholdersChange["kind"], LucideIcon> = {
  increased: ArrowUpRight,
  decreased: ArrowDownRight,
  entered: LogIn,
  left: LogOut,
};

const focusRing = "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40";

/** The width of the card itself decides between rows and a table: a card in a narrow chat column is a phone layout. */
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

export function MajorShareholdersCard({
  data,
  view: viewProp,
  window: windowProp,
  onViewChange,
  onWindowChange,
  layout = "auto",
}: {
  data: MajorShareholdersCardData;
  /** The view shown; without it the card keeps its own, starting from the answer's. */
  view?: MajorShareholdersView;
  window?: MajorShareholdersWindow;
  onViewChange?: (view: MajorShareholdersView) => void;
  onWindowChange?: (window: MajorShareholdersWindow) => void;
  /** `auto` follows the card's own width; tests and pictures fix it. */
  layout?: "auto" | "rows" | "table";
}) {
  const picture = useIsAnswerPicture();
  const [ownView, setOwnView] = useState<MajorShareholdersView>(data.view);
  const [ownWindow, setOwnWindow] = useState<MajorShareholdersWindow>(data.window);
  const view = viewProp ?? ownView;
  const set = changeSetOf(data, windowProp ?? ownWindow);
  const unchangedSince = unchangedSinceLabel(data);
  const { ref, wide } = useIsWide(picture ? "rows" : layout);
  const tabsId = useId();

  const chooseView = (next: MajorShareholdersView) => {
    setOwnView(next);
    onViewChange?.(next);
  };
  const chooseWindow = (next: MajorShareholdersWindow) => {
    setOwnWindow(next);
    onWindowChange?.(next);
  };

  const changesPanel = (
    <ChangesView data={data} set={set} picture={picture} onWindowChange={chooseWindow} />
  );
  const listPanel = <AllHolders data={data} set={set} wide={wide} />;
  const valued = set?.items.some((change) => change.valueToman != null) ?? false;

  return (
    <section
      ref={ref}
      className="min-w-0 space-y-4 rounded-xl bg-surface p-3 ring-1 ring-hairline"
      aria-label={`سهامداران عمدهٔ ${data.symbol}`}
      data-testid="major-shareholders-card"
    >
      <header className="min-w-0 space-y-0.5">
        <h3 className="text-sm font-semibold text-foreground">سهامداران عمدهٔ {data.symbol}</h3>
        <p className="text-[11px] leading-5 text-muted-foreground">
          {data.companyName !== data.symbol && <>{data.companyName} · </>}
          {/* BUG-098: the date labels stay on one line in the pictures. */}
          <span className="whitespace-nowrap" data-testid="major-shareholders-as-of">
            {dayLabel(data.asOf)}
          </span>
          {unchangedSince && (
            <>
              {" · "}
              <span className="whitespace-nowrap">{unchangedSince}</span>
            </>
          )}
        </p>
      </header>

      {/* The changes-only picture leaves the ownership bar to the whole-card picture. */}
      {!(picture && view === "changes") && <OwnershipBar data={data} />}

      {/* BUG-103: the changes view names its period by the chips or the title; the list view names it here. */}
      {set && view === "list" && (
        <p
          className="text-[11px] leading-5 text-muted-foreground"
          data-testid="major-shareholders-period"
        >
          {periodLine(data, set)}
        </p>
      )}
      {set && <Tiles set={set} wide={wide} />}

      {picture ? (
        view === "changes" ? (
          changesPanel
        ) : (
          listPanel
        )
      ) : (
        <>
          <ViewSwitch
            id={tabsId}
            view={view}
            changes={set?.items.length ?? 0}
            holders={data.holders.length}
            onChange={chooseView}
          />
          <div
            role="tabpanel"
            id={`${tabsId}-${view}-panel`}
            aria-labelledby={`${tabsId}-${view}`}
            className="min-w-0"
          >
            {view === "changes" ? changesPanel : listPanel}
          </div>
        </>
      )}

      <footer className="space-y-1 text-[11px] leading-5 text-muted-foreground">
        <p>{MAJOR_SHAREHOLDERS_SOURCE_LINE}</p>
        <p>{MAJOR_SHAREHOLDERS_CROSSING_NOTE}</p>
        {valued && <p>{MAJOR_SHAREHOLDERS_VALUE_NOTE}</p>}
      </footer>
    </section>
  );
}

/** One bar for the whole company: a slice per major holder, fading by rank, and the rest. */
function OwnershipBar({ data }: { data: MajorShareholdersCardData }) {
  const { totals } = data;
  return (
    <div className="space-y-1.5" data-testid="major-shareholders-ownership">
      <div
        role="img"
        aria-label={`${persianInteger(totals.holderCount)} سهامدار بالای یک درصد ${sharePercent(totals.totalPercent)} شرکت را دارند`}
        className="flex h-3 gap-px overflow-hidden rounded bg-muted"
      >
        {data.holders.map((holder, index) => (
          <span
            key={holder.key}
            className="min-w-0.5 bg-sky-500"
            style={{
              width: `${Math.min(100, holder.percent)}%`,
              opacity: Math.max(0.3, 1 - index * 0.065),
            }}
          />
        ))}
      </div>
      {/* BUG-098: a picture keeps each element's on-screen size; a label that wraps there spills over the next line. */}
      <p className="flex flex-wrap justify-between gap-x-3 text-[11px] text-muted-foreground">
        <span className="whitespace-nowrap">
          <b className="font-semibold tabular-nums font-fanum text-foreground">
            {persianInteger(totals.holderCount)}
          </b>{" "}
          سهامدار بالای ۱٪ ·{" "}
          <b className="font-semibold tabular-nums font-fanum text-foreground">
            {sharePercent(totals.totalPercent)}
          </b>
        </span>
        <span className="whitespace-nowrap">
          سایر{" "}
          <b className="font-semibold tabular-nums font-fanum text-foreground">
            {sharePercent(totals.othersPercent)}
          </b>
        </span>
      </p>
    </div>
  );
}

function Tiles({ set, wide }: { set: MajorShareholdersChangeSet; wide: boolean }) {
  const holders = (count: number) => `${persianInteger(count)} سهامدار`;
  const total = (kind: "bought" | "sold") => {
    const value = set[kind];
    if (set.capitalChanged || value.shares == null)
      return { figure: persianInteger(value.holders), unit: "سهامدار", note: undefined };
    const { figure, unit } = shareParts(value.shares);
    const worth = tomanValue(value.valueToman);
    return {
      figure,
      unit,
      note: worth ? `${holders(value.holders)} · حدود ${worth}` : holders(value.holders),
    };
  };
  const bought = total("bought");
  const sold = total("sold");
  return (
    <dl
      className={cn("grid gap-2", wide ? "grid-cols-4" : "grid-cols-2")}
      data-testid="major-shareholders-tiles"
    >
      <Tile
        label={set.capitalChanged ? "افزایش سهم" : "خرید"}
        tone="up"
        icon={ArrowUpRight}
        {...bought}
      />
      <Tile
        label={set.capitalChanged ? "کاهش سهم" : "فروش"}
        tone="down"
        icon={ArrowDownRight}
        {...sold}
      />
      <Tile
        label="ورود به فهرست"
        tone="up"
        icon={LogIn}
        figure={persianInteger(set.entered)}
        unit="سهامدار"
        note="از ۱٪ بالاتر رفت"
        plainFigure
      />
      <Tile
        label="خروج از فهرست"
        tone="down"
        icon={LogOut}
        figure={persianInteger(set.left)}
        unit="سهامدار"
        note="به زیر ۱٪ رسید"
        plainFigure
      />
    </dl>
  );
}

function Tile({
  label,
  tone,
  icon: Icon,
  figure,
  unit,
  note,
  plainFigure = false,
}: {
  label: string;
  tone: keyof typeof TONE;
  icon: LucideIcon;
  figure: string;
  unit: string;
  note?: string;
  plainFigure?: boolean;
}) {
  return (
    <div className="min-w-0 rounded-lg px-2.5 py-2 ring-1 ring-hairline">
      <dt
        className={cn(
          "inline-flex items-center gap-1 whitespace-nowrap text-[11px]",
          TONE[tone].text,
        )}
      >
        <Icon className="size-3.5 shrink-0 rtl:-scale-x-100" aria-hidden />
        {label}
      </dt>
      <dd
        className={cn(
          "whitespace-nowrap text-sm font-semibold tabular-nums font-fanum",
          plainFigure ? "text-foreground" : TONE[tone].text,
        )}
      >
        {figure}
        <span className="ms-1 text-[10px] font-normal text-muted-foreground">{unit}</span>
      </dd>
      {note && (
        <dd className="text-[10px] leading-4 tabular-nums font-fanum text-muted-foreground">
          {note}
        </dd>
      )}
    </div>
  );
}

function ViewSwitch({
  id,
  view,
  changes,
  holders,
  onChange,
}: {
  id: string;
  view: MajorShareholdersView;
  changes: number;
  holders: number;
  onChange: (view: MajorShareholdersView) => void;
}) {
  const tabs: { id: MajorShareholdersView; label: string; count: number }[] = [
    { id: "changes", label: "تغییرها", count: changes },
    { id: "list", label: "همهٔ سهامداران", count: holders },
  ];
  // Arrow keys move between the two tabs, in either direction (two tabs: the other one).
  const onKeyDown = (event: KeyboardEvent<HTMLDivElement>) => {
    if (!["ArrowLeft", "ArrowRight", "Home", "End"].includes(event.key)) return;
    event.preventDefault();
    const next = view === "changes" ? "list" : "changes";
    onChange(next);
    document.getElementById(`${id}-${next}`)?.focus();
  };
  return (
    <div
      role="tablist"
      aria-label="نمای کارت"
      onKeyDown={onKeyDown}
      className="grid grid-cols-2 gap-1 rounded-xl bg-muted p-1"
      data-share-hide
    >
      {tabs.map((tab) => (
        <button
          key={tab.id}
          type="button"
          role="tab"
          id={`${id}-${tab.id}`}
          aria-selected={view === tab.id}
          aria-controls={`${id}-${tab.id}-panel`}
          tabIndex={view === tab.id ? 0 : -1}
          onClick={() => onChange(tab.id)}
          className={cn(
            "min-h-11 rounded-lg px-2 text-xs font-semibold transition-colors motion-reduce:transition-none",
            focusRing,
            view === tab.id
              ? "bg-background text-foreground shadow-sm ring-1 ring-hairline"
              : "text-muted-foreground hover:text-foreground",
          )}
        >
          {tab.label}{" "}
          <span className="font-normal tabular-nums font-fanum">({persianInteger(tab.count)})</span>
        </button>
      ))}
    </div>
  );
}

function ChangesView({
  data,
  set,
  picture,
  onWindowChange,
}: {
  data: MajorShareholdersCardData;
  set: MajorShareholdersChangeSet | null;
  picture: boolean;
  onWindowChange: (window: MajorShareholdersWindow) => void;
}) {
  if (!set)
    return (
      <p className="rounded-lg bg-muted/40 px-3 py-3 text-xs leading-6 text-muted-foreground">
        فهرست این نماد از {jalaliDayText(data.trackedSince.jalali)} پایش می‌شود و تا امروز تغییری
        نداشته است.
      </p>
    );

  const ups = set.items.filter((change) => isUp(change.kind));
  const downs = set.items.filter((change) => !isUp(change.kind));
  const unchangedLatest = isUnchangedLatest(data, set);
  return (
    <div className="space-y-3" data-testid="major-shareholders-changes">
      {picture ? (
        <p className="whitespace-nowrap text-xs font-semibold text-foreground">
          تغییر سهامداران عمده — {windowTitle(data, set.window)}
        </p>
      ) : (
        <div role="group" aria-label="بازهٔ تغییر" className="flex flex-wrap gap-1.5">
          {data.changeSets.map((item) => (
            <button
              key={item.window}
              type="button"
              aria-pressed={item.window === set.window}
              onClick={() => onWindowChange(item.window)}
              className={cn(
                "min-h-11 whitespace-nowrap rounded-full px-3.5 text-xs ring-1 transition-colors motion-reduce:transition-none",
                focusRing,
                item.window === set.window
                  ? "bg-muted font-semibold text-foreground ring-sky-500/60"
                  : "text-muted-foreground ring-hairline hover:text-foreground",
              )}
            >
              {windowLabel(data, item.window)}
            </button>
          ))}
        </div>
      )}

      {/* Version 2: an empty latest set names the session and the last change instead of a base. */}
      {!unchangedLatest && (
        <p className="text-[11px] leading-5 text-muted-foreground">{baseLine(set)}</p>
      )}
      {set.capitalChanged && (
        <p className="rounded-lg bg-muted/40 px-3 py-2 text-[11px] leading-5 text-foreground">
          {MAJOR_SHAREHOLDERS_CAPITAL_NOTE}
        </p>
      )}

      {set.items.length === 0 ? (
        <p className="rounded-lg bg-muted/40 px-3 py-3 text-xs leading-6 text-muted-foreground">
          {unchangedLatest
            ? unchangedLatestSentence(data)
            : set.window === "latest"
              ? "تغییری ثبت نشده است."
              : `در ${windowTitle(data, set.window)} تغییری ثبت نشده است.`}
        </p>
      ) : (
        <>
          <ChangeGroup
            title={set.capitalChanged ? "افزایش سهم و ورود" : "خرید و ورود"}
            tone="up"
            icon={ArrowUpRight}
            changes={ups}
          />
          <ChangeGroup
            title={set.capitalChanged ? "کاهش سهم و خروج" : "فروش و خروج"}
            tone="down"
            icon={ArrowDownRight}
            changes={downs}
          />
        </>
      )}
    </div>
  );
}

function ChangeGroup({
  title,
  tone,
  icon: Icon,
  changes,
}: {
  title: string;
  tone: keyof typeof TONE;
  icon: LucideIcon;
  changes: MajorShareholdersChange[];
}) {
  if (changes.length === 0) return null;
  return (
    <div className="space-y-1.5" data-testid={`major-shareholders-group-${tone}`}>
      <h4
        className={cn(
          "flex items-center gap-1.5 whitespace-nowrap text-xs font-bold",
          TONE[tone].text,
        )}
      >
        <Icon className="size-4 shrink-0 rtl:-scale-x-100" aria-hidden />
        {title}
        <span className="font-normal tabular-nums font-fanum text-muted-foreground">
          ({persianInteger(changes.length)})
        </span>
      </h4>
      <ul className="space-y-1.5">
        {changes.map((change) => (
          <ChangeRow key={`${change.kind}-${change.key}`} change={change} />
        ))}
      </ul>
    </div>
  );
}

/** What a change amounts to: the signed share count, the percentage points of a capital change, or the holding that crossed 1%. */
function changeFigure(change: MajorShareholdersChange): { figure: string; unit: string } {
  if (change.sharesDelta != null) {
    const { figure, unit } = shareParts(change.sharesDelta);
    return { figure: `${change.sharesDelta > 0 ? "+" : "−"}${figure}`, unit };
  }
  if (change.percentDelta != null)
    return {
      figure: `${change.percentDelta > 0 ? "+" : "−"}${percentagePoints(change.percentDelta).replace(" واحد درصد", "")}`,
      unit: "واحد درصد",
    };
  return shareParts(
    (change.kind === "entered" ? change.currentShares : change.previousShares) ?? 0,
  );
}

function changeMeta(change: MajorShareholdersChange): string {
  const word = changeWord(change);
  if (change.kind === "entered") return `${word} · اکنون ${sharePercent(change.currentPercent)}`;
  if (change.kind === "left") return `${word} · آخرین ثبت ${sharePercent(change.previousPercent)}`;
  return `${word} · ${sharePercent(change.previousPercent)} ← ${sharePercent(change.currentPercent)}`;
}

function ChangeRow({ change }: { change: MajorShareholdersChange }) {
  const tone = TONE[isUp(change.kind) ? "up" : "down"];
  const Icon = KIND_ICON[change.kind];
  const { figure, unit } = changeFigure(change);
  const worth = tomanValue(change.valueToman);
  return (
    // Two lines: the name next to the figure, then what happened next to the unit and the value. The second line
    // wraps on a narrow phone, so a long value never squeezes the name.
    <li
      className={cn(
        "grid grid-cols-[auto_minmax(0,1fr)_auto] gap-x-2.5 rounded-lg px-2.5 py-2",
        tone.soft,
      )}
    >
      <span
        className={cn("row-span-2 grid size-7 place-items-center rounded-lg bg-surface", tone.text)}
        aria-hidden
      >
        <Icon className="size-4 rtl:-scale-x-100" />
      </span>
      <p className="min-w-0 text-[13px] font-semibold leading-6 text-foreground [overflow-wrap:anywhere]">
        {change.name}
      </p>
      <p
        className={cn(
          "whitespace-nowrap text-end text-sm font-bold leading-6 tabular-nums font-fanum",
          tone.text,
        )}
        dir="ltr"
      >
        {figure}
      </p>
      <p className="col-span-2 col-start-2 flex flex-wrap items-baseline justify-between gap-x-3 text-[11px] leading-5 tabular-nums font-fanum text-muted-foreground">
        <span className="whitespace-nowrap">{changeMeta(change)}</span>
        <span className="whitespace-nowrap text-[10px]">
          {unit}
          {worth && <> · ≈ {worth}</>}
        </span>
      </p>
    </li>
  );
}

function ChangePill({ change }: { change: MajorShareholdersChange }) {
  const tone = TONE[isUp(change.kind) ? "up" : "down"];
  const Icon = KIND_ICON[change.kind];
  const amount =
    change.sharesDelta != null
      ? ` ${shareCount(change.sharesDelta)}`
      : change.percentDelta != null
        ? ` ${percentagePoints(change.percentDelta)}`
        : "";
  return (
    <span
      className={cn(
        "inline-flex items-center gap-1 whitespace-nowrap rounded-full px-2 py-0.5 text-[11px] font-semibold tabular-nums font-fanum",
        tone.soft,
        tone.text,
      )}
    >
      <Icon className="size-3 shrink-0 rtl:-scale-x-100" aria-hidden />
      {changeWord(change)}
      {amount}
    </span>
  );
}

function AllHolders({
  data,
  set,
  wide,
}: {
  data: MajorShareholdersCardData;
  set: MajorShareholdersChangeSet | null;
  wide: boolean;
}) {
  const changes = new Map((set?.items ?? []).map((change) => [change.key, change]));
  const gone = (set?.items ?? []).filter((change) => change.kind === "left");
  const largest = Math.max(0, ...data.holders.map((holder) => holder.percent));
  const bar = (percent: number) => `${largest > 0 ? Math.max(2, (percent / largest) * 100) : 0}%`;

  if (wide)
    return (
      <div className="overflow-x-auto" data-testid="major-shareholders-table">
        <table className="w-full border-collapse text-xs">
          <thead>
            <tr className="text-[11px] text-muted-foreground">
              <Th>#</Th>
              <Th>سهامدار</Th>
              <Th end>درصد</Th>
              <Th end>تعداد سهم</Th>
              <Th>تغییر</Th>
              <Th end>ارزش تقریبی</Th>
            </tr>
          </thead>
          <tbody>
            {data.holders.map((holder) => {
              const change = changes.get(holder.key);
              return (
                <tr key={holder.key} className="border-t border-hairline align-top">
                  <Td className="tabular-nums font-fanum text-muted-foreground">
                    {persianInteger(holder.rank)}
                  </Td>
                  <Td>
                    <span className="font-semibold text-foreground">{holder.name}</span>
                    <span
                      className="mt-1 block h-[3px] rounded bg-sky-500"
                      style={{ width: bar(holder.percent) }}
                      aria-hidden
                    />
                  </Td>
                  <Td end className="font-bold tabular-nums font-fanum text-foreground">
                    {sharePercent(holder.percent)}
                  </Td>
                  <Td end className="tabular-nums font-fanum" title={fullShareCount(holder.shares)}>
                    {shareCount(holder.shares)}
                  </Td>
                  <Td>
                    {change ? (
                      <ChangePill change={change} />
                    ) : (
                      <span className="text-muted-foreground">بدون تغییر</span>
                    )}
                  </Td>
                  <Td end className="tabular-nums font-fanum text-muted-foreground">
                    {tomanValue(change?.valueToman) ?? ""}
                  </Td>
                </tr>
              );
            })}
            {gone.map((change) => (
              <tr
                key={`left-${change.key}`}
                className="border-t border-hairline align-top text-muted-foreground"
              >
                <Td />
                <Td>{change.name}</Td>
                <Td end>زیر ۱٪</Td>
                <Td end className="tabular-nums font-fanum">
                  قبلاً {shareCount(change.previousShares)}
                </Td>
                <Td>
                  <ChangePill change={change} />
                </Td>
                <Td />
              </tr>
            ))}
          </tbody>
        </table>
      </div>
    );

  return (
    <ul className="divide-y divide-hairline" data-testid="major-shareholders-rows">
      {data.holders.map((holder) => {
        const change = changes.get(holder.key);
        return (
          <li key={holder.key} className="grid grid-cols-[1.25rem_minmax(0,1fr)_auto] gap-x-2 py-2">
            <span className="pt-0.5 text-[11px] tabular-nums font-fanum text-muted-foreground">
              {persianInteger(holder.rank)}
            </span>
            <span className="text-[13px] font-semibold leading-6 text-foreground [overflow-wrap:anywhere]">
              {holder.name}
            </span>
            <span className="whitespace-nowrap text-sm font-bold tabular-nums font-fanum text-foreground">
              {sharePercent(holder.percent)}
            </span>
            <span className="col-span-2 col-start-2 flex flex-wrap items-center justify-between gap-x-2 gap-y-1 text-[11px] text-muted-foreground">
              <span
                className="whitespace-nowrap tabular-nums font-fanum"
                title={fullShareCount(holder.shares)}
              >
                {shareCount(holder.shares)}
              </span>
              {change && <ChangePill change={change} />}
            </span>
            <span className="col-span-2 col-start-2 mt-1 h-[3px] rounded bg-muted" aria-hidden>
              <span
                className="block h-full rounded bg-sky-500"
                style={{ width: bar(holder.percent) }}
              />
            </span>
          </li>
        );
      })}
      {gone.map((change) => (
        <li
          key={`left-${change.key}`}
          className="grid grid-cols-[1.25rem_minmax(0,1fr)_auto] gap-x-2 py-2 text-muted-foreground"
        >
          <span />
          <span className="text-[13px] leading-6 [overflow-wrap:anywhere]">{change.name}</span>
          <span className="whitespace-nowrap text-xs">زیر ۱٪</span>
          <span className="col-span-2 col-start-2 flex flex-wrap items-center justify-between gap-x-2 gap-y-1 text-[11px]">
            <span className="whitespace-nowrap tabular-nums font-fanum">
              قبلاً {shareCount(change.previousShares)}
            </span>
            <ChangePill change={change} />
          </span>
        </li>
      ))}
    </ul>
  );
}

function Th({ children, end = false }: { children?: ReactNode; end?: boolean }) {
  return (
    <th
      scope="col"
      className={cn("whitespace-nowrap px-2 py-1.5 font-medium", end ? "text-end" : "text-start")}
    >
      {children}
    </th>
  );
}

function Td({
  children,
  end = false,
  className,
  title,
}: {
  children?: ReactNode;
  end?: boolean;
  className?: string;
  title?: string;
}) {
  return (
    <td
      title={title}
      className={cn("px-2 py-2", end ? "whitespace-nowrap text-end" : "text-start", className)}
    >
      {children}
    </td>
  );
}
