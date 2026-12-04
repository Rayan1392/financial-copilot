import { useLayoutEffect, useRef, useState } from "react";
import { ArrowDownRight, ArrowUpRight, LogIn, LogOut, type LucideIcon } from "lucide-react";
import { SAPIO_SITE_URL } from "@/lib/chat/answer-text";
import {
  MAJOR_SHAREHOLDERS_NOT_ADVICE,
  POSTER_ROW_LIMIT,
  POSTER_SIZE,
  changeWord,
  isUp,
  jalaliDayText,
  percentagePoints,
  persianInteger,
  shareParts,
  sharePercent,
  unchangedSinceLabel,
  windowTitle,
  type MajorShareholdersCard,
  type MajorShareholdersChange,
  type MajorShareholdersChangeSet,
  type MajorShareholdersPosterFormat,
} from "@/lib/chat/major-shareholders";
import { cn } from "@/lib/utils";

/**
 * Feature 182 requirement 19: the changes of a share's major shareholders as a picture for Instagram. A layout of its
 * own with a fixed size, not the card squeezed: 540 × 675 CSS px for a post (4:5) and 540 × 960 for a story (9:16),
 * drawn at twice that. A fixed height holds a fixed number of rows; the largest changes come first and a last line
 * says how many are left out. In the story the top and bottom 13% stay empty for Instagram's own bars.
 */

/** Height kept for the line «و n تغییر دیگر در ساپیو» when not every change fits. */
const REST_LINE_HEIGHT = 32;

const KIND_ICON: Record<MajorShareholdersChange["kind"], LucideIcon> = {
  increased: ArrowUpRight,
  decreased: ArrowDownRight,
  entered: LogIn,
  left: LogOut,
};

function figureOf(change: MajorShareholdersChange): { figure: string; unit: string } {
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

function metaOf(change: MajorShareholdersChange): string {
  const word = changeWord(change);
  if (change.kind === "entered") return `${word} · ${sharePercent(change.currentPercent)}`;
  if (change.kind === "left") return `${word} · آخرین ثبت ${sharePercent(change.previousPercent)}`;
  return `${word} · ${sharePercent(change.previousPercent)} ← ${sharePercent(change.currentPercent)}`;
}

export function MajorShareholdersPoster({
  data,
  set,
  format,
}: {
  data: MajorShareholdersCard;
  set: MajorShareholdersChangeSet;
  format: MajorShareholdersPosterFormat;
}) {
  const { width, height } = POSTER_SIZE[format];
  const story = format === "story";
  const limit = POSTER_ROW_LIMIT[format];
  // The picture has a fixed height, and a long holder name takes two lines: after the first layout the rows that do
  // not fit above the footer are left to the count of the last line. Without a layout (tests) the limit stands.
  const list = useRef<HTMLUListElement>(null);
  const signature = `${format}:${set.window}:${set.items.length}`;
  const [fit, setFit] = useState<{ signature: string; rows: number } | null>(null);
  const fitted = fit?.signature === signature ? fit.rows : null;
  const shown = set.items.slice(0, Math.min(limit, fitted ?? limit));
  const rest = set.items.length - shown.length;
  useLayoutEffect(() => {
    const element = list.current;
    if (!element || fitted !== null || element.clientHeight <= 0) return;
    const rows = [...element.querySelectorAll<HTMLElement>("[data-row]")];
    let used = 0;
    let rowsThatFit = 0;
    for (const row of rows) {
      const more = set.items.length > rowsThatFit + 1;
      if (used + row.offsetHeight + (more ? REST_LINE_HEIGHT : 0) > element.clientHeight) break;
      used += row.offsetHeight;
      rowsThatFit++;
    }
    if (rowsThatFit < rows.length) setFit({ signature, rows: Math.max(1, rowsThatFit) });
  }, [fitted, signature, set.items.length]);
  return (
    <div
      dir="rtl"
      data-testid={`major-shareholders-poster-${format}`}
      className="flex flex-col bg-background text-right text-foreground"
      style={{
        width,
        height,
        // The story keeps its top and bottom 13% free of text.
        padding: story ? `${Math.round(height * 0.13)}px 38px` : "26px 32px 22px",
        gap: story ? 14 : 12,
      }}
    >
      {/* BUG-098: the picture keeps each element's on-screen size, so short labels are kept on one line. */}
      <div className="flex items-baseline justify-between text-[15px] text-muted-foreground">
        <span className="text-[20px] font-extrabold text-foreground">ساپیو</span>
        <span className="whitespace-nowrap tabular-nums font-fanum">
          {jalaliDayText(set.current.jalali)}
          {unchangedSinceLabel(data) && <> · {unchangedSinceLabel(data)}</>}
        </span>
      </div>

      <div>
        <p className="whitespace-nowrap text-[17px] text-muted-foreground">
          تغییر سهامداران عمده · {windowTitle(data, set.window)}
        </p>
        <p
          className={cn(
            "font-extrabold leading-tight text-foreground",
            story ? "text-[60px]" : "text-[46px]",
          )}
        >
          {data.symbol}
        </p>
      </div>

      <div className="grid grid-cols-2 gap-3">
        <Total
          label={set.capitalChanged ? "افزایش سهم" : "خرید"}
          tone="up"
          icon={ArrowUpRight}
          total={set.bought}
        />
        <Total
          label={set.capitalChanged ? "کاهش سهم" : "فروش"}
          tone="down"
          icon={ArrowDownRight}
          total={set.sold}
        />
      </div>

      <ul ref={list} className="min-h-0 flex-1 overflow-hidden">
        {shown.map((change) => {
          const up = isUp(change.kind);
          const Icon = KIND_ICON[change.kind];
          const { figure, unit } = figureOf(change);
          return (
            <li
              key={`${change.kind}-${change.key}`}
              data-row
              className="grid grid-cols-[auto_minmax(0,1fr)_auto] items-center gap-x-3 border-t border-hairline py-1.5"
            >
              <span
                className={cn(
                  "grid size-8 place-items-center rounded-lg",
                  up ? "bg-emerald/10 text-emerald" : "bg-rose/10 text-rose",
                )}
                aria-hidden
              >
                <Icon className="size-5 rtl:-scale-x-100" />
              </span>
              <div className="min-w-0">
                {/* A fixed height holds two lines of a name at most; the card itself never cuts a name. */}
                <p className="line-clamp-2 text-[15px] font-semibold leading-snug text-foreground">
                  {change.name}
                </p>
                <p className="whitespace-nowrap text-[12px] tabular-nums font-fanum text-muted-foreground">
                  {metaOf(change)}
                </p>
              </div>
              <p className="whitespace-nowrap text-end leading-tight">
                <span
                  dir="ltr"
                  className={cn(
                    "inline-block text-[20px] font-extrabold tabular-nums font-fanum",
                    up ? "text-emerald" : "text-rose",
                  )}
                >
                  {figure}
                </span>{" "}
                <span className="text-[11px] text-muted-foreground">{unit}</span>
              </p>
            </li>
          );
        })}
        {rest > 0 && (
          <li
            className="border-t border-hairline pt-2 text-[14px] tabular-nums font-fanum text-muted-foreground"
            style={{ height: REST_LINE_HEIGHT }}
          >
            و {persianInteger(rest)} تغییر دیگر در ساپیو
          </li>
        )}
      </ul>

      <div className="flex items-baseline justify-between gap-3 text-[13px] text-muted-foreground">
        <span className="whitespace-nowrap">منبع: TSETMC · {MAJOR_SHAREHOLDERS_NOT_ADVICE}</span>
        <span dir="ltr" className="font-semibold text-foreground">
          {new URL(SAPIO_SITE_URL).host}
        </span>
      </div>
    </div>
  );
}

function Total({
  label,
  tone,
  icon: Icon,
  total,
}: {
  label: string;
  tone: "up" | "down";
  icon: LucideIcon;
  total: MajorShareholdersChangeSet["bought"];
}) {
  const parts =
    total.shares == null
      ? { figure: persianInteger(total.holders), unit: "سهامدار" }
      : shareParts(total.shares);
  return (
    <div
      className={cn(
        "rounded-xl px-4 py-2",
        tone === "up" ? "bg-emerald/10 text-emerald" : "bg-rose/10 text-rose",
      )}
    >
      <p className="flex items-center gap-1.5 whitespace-nowrap text-[15px]">
        <Icon className="size-4 rtl:-scale-x-100" aria-hidden />
        {label}
      </p>
      <p className="whitespace-nowrap text-[24px] font-extrabold leading-snug tabular-nums font-fanum">
        {parts.figure} <span className="text-[14px] font-medium">{parts.unit}</span>
      </p>
    </div>
  );
}
