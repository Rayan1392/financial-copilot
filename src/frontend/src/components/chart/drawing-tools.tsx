import { useEffect, useState, useSyncExternalStore } from "react";
import {
  Magnet,
  Square,
  Type,
  ArrowUpDown,
  CalendarDays,
  TrendingDown,
  ChartNoAxesCombined,
  MousePointer2,
  TrendingUp,
  MoveUpRight,
  Minus,
  SeparatorVertical,
  Equal,
  ChartNoAxesGantt,
  Undo2,
  Redo2,
  Eye,
  EyeOff,
  Trash2,
  Lock,
  LockOpen,
  PencilRuler,
  X,
  Check,
} from "lucide-react";
import { tools, type DrawingSession, type Tool } from "@/lib/chart/drawings";
import { toPersianDigits } from "@/lib/format/persian";

import { isAdvanced, validNote } from "@/lib/chart/advanced-drawings";
import { getChartStatus } from "@/lib/chart/chart.functions";
function NoteEditor({ initial, save }: { initial: string; save: (value: string) => void }) {
  const [value, setValue] = useState(initial);
  return (
    <div className="flex w-full flex-wrap gap-1">
      <textarea
        dir="auto"
        aria-label="متن یادداشت"
        placeholder="حداکثر ۲۰۰ نویسه در ۴ خط"
        className="min-w-0 flex-1 rounded border bg-background p-2 text-base"
        rows={3}
        value={value}
        onChange={(e) => setValue(e.target.value)}
      />
      <button
        type="button"
        className="px-2 text-primary disabled:opacity-40"
        disabled={!validNote(value.trim()) || value.trim() === initial}
        onClick={() => save(value)}
      >
        ثبت یادداشت
      </button>
    </div>
  );
}
const icons = {
  rectangle: Square,
  note: Type,
  priceRange: ArrowUpDown,
  dateRange: CalendarDays,
  longPosition: TrendingUp,
  shortPosition: TrendingDown,
  fibExtension: ChartNoAxesCombined,
  segment: TrendingUp,
  rayLine: MoveUpRight,
  horizontalStraightLine: Minus,
  verticalStraightLine: SeparatorVertical,
  parallelStraightLine: Equal,
  fibonacciLine: ChartNoAxesGantt,
};
const buttonStyle =
  "grid shrink-0 place-items-center rounded-lg hover:bg-muted focus-visible:ring-2 focus-visible:ring-primary disabled:opacity-30 aria-pressed:bg-primary/10 aria-pressed:text-primary";
const button = buttonStyle + " size-10";
const colors = ["#2785e8", "#0d9488", "#ef4444", "#d97706", "#9333ea"];
export function DrawingTools({ model, touch }: { model: DrawingSession; touch: boolean }) {
  const { items, selected, draft, hidden, notice, pending, step } = useSyncExternalStore(
    model.subscribe,
    model.snapshot,
    model.snapshot,
  );
  useEffect(() => {
    let active = true;
    void getChartStatus()
      .then((s) => {
        if (active) model.configure(s.enabled && s.advancedDrawings === true);
      })
      .catch(() => {
        if (active) model.configure(false);
      });
    return () => {
      active = false;
    };
  }, [model]);
  const item = items.find((d) => d.id === selected);
  const [open, setOpen] = useState(false);
  const [palette, setPalette] = useState(false);
  useEffect(() => {
    const key = (e: KeyboardEvent) => {
      if (
        e.defaultPrevented ||
        (e.target instanceof HTMLElement &&
          e.target.closest("input,textarea,select,[contenteditable=true]"))
      )
        return;
      if (e.key === "Escape") {
        model.cancel();
        setOpen(false);
        setPalette(false);
      } else if (e.key === "Delete" && model.snapshot().selected) model.remove();
      else if (
        (e.metaKey || e.ctrlKey) &&
        e.key.toLowerCase() === "z" &&
        (e.shiftKey ? model.canRedo : model.canUndo)
      ) {
        e.preventDefault();
        model.travel(e.shiftKey);
      }
    };
    window.addEventListener("keydown", key);
    return () => window.removeEventListener("keydown", key);
  }, [model]);
  const toolButton = touch
    ? buttonStyle + " min-h-11 min-w-0 w-full content-center gap-1 px-1 py-1"
    : button;
  const bar = (
    <>
      <button
        type="button"
        className={toolButton}
        title="نشانگر"
        aria-label="نشانگر"
        aria-pressed={!draft && !pending}
        onClick={() => {
          model.cancel();
          setOpen(false);
        }}
      >
        <MousePointer2 size={18} />
      </button>
      {model.advanced && (
        <button
          type="button"
          aria-label="آهنربا"
          title="آهنربا"
          aria-pressed={model.magnet}
          className={toolButton}
          onClick={() => model.toggleMagnet()}
        >
          <Magnet size={18} />
        </button>
      )}
      {(Object.keys(tools) as Tool[])
        .filter((t) => model.advanced || !isAdvanced(t))
        .map((tool) => {
          const Icon = icons[tool],
            label = tools[tool][0];
          return (
            <button
              type="button"
              className={toolButton}
              key={tool}
              title={label}
              aria-label={label}
              aria-pressed={draft?.tool === tool}
              onClick={() => {
                model.begin(tool);
                setOpen(false);
                setPalette(false);
              }}
            >
              <Icon size={20} />
              {touch && (
                <span className="text-xs leading-4 whitespace-normal text-center">
                  {
                    {
                      rectangle: "مستطیل",
                      note: "یادداشت",
                      priceRange: "قیمت",
                      dateRange: "زمان",
                      longPosition: "خرید",
                      shortPosition: "فروش فرضی",
                      fibExtension: "امتداد",
                      segment: "روند",
                      rayLine: "نیم‌خط",
                      horizontalStraightLine: "افقی",
                      verticalStraightLine: "عمودی",
                      parallelStraightLine: "کانال",
                      fibonacciLine: "فیبو",
                    }[tool]
                  }
                </span>
              )}
            </button>
          );
        })}
      <span className="shrink-0 border-b border-hairline" />
      <button
        type="button"
        className={toolButton}
        title="واگرد"
        aria-label="واگرد"
        disabled={!model.canUndo}
        onClick={() => model.travel(false)}
      >
        <Undo2 size={18} />
      </button>
      <button
        type="button"
        className={toolButton}
        title="بازانجام"
        aria-label="بازانجام"
        disabled={!model.canRedo}
        onClick={() => model.travel(true)}
      >
        <Redo2 size={18} />
      </button>
      <button
        type="button"
        className={toolButton}
        title="نمایش ترسیم‌ها"
        aria-label="نمایش ترسیم‌ها"
        aria-pressed={!hidden}
        onClick={() => model.toggle()}
      >
        {hidden ? <EyeOff size={18} /> : <Eye size={18} />}
      </button>
    </>
  );
  return (
    <div
      dir="rtl"
      role="group"
      aria-label="ابزار ترسیم"
      className={
        touch
          ? "flex shrink-0 items-center border-t border-hairline bg-background"
          : "flex w-12 shrink-0 flex-col items-center overflow-y-auto border-l border-hairline bg-background py-1"
      }
    >
      {touch ? (
        <>
          <button
            type="button"
            aria-expanded={open}
            aria-label="ابزار ترسیم"
            className={button}
            onClick={() => setOpen(!open)}
          >
            <PencilRuler size={19} />
          </button>
          {open ? (
            <div className="absolute inset-x-1 bottom-12 z-30 grid max-h-[60%] grid-cols-[repeat(auto-fit,minmax(4.5rem,1fr))] gap-2 overflow-y-auto rounded-xl border border-hairline bg-background p-2 shadow-md">
              {bar}
            </div>
          ) : (
            <span className="text-xs text-muted-foreground">
              {draft ? tools[draft.tool][0] : "ترسیم"} · {toPersianDigits(String(items.length))}
            </span>
          )}
        </>
      ) : (
        bar
      )}
      {(draft || pending || notice || item) && (
        <div
          className={
            "absolute z-20 flex max-w-[calc(100%-4rem)] flex-wrap items-center gap-1 rounded-xl border border-hairline bg-background p-1 text-xs shadow-md " +
            (touch ? "bottom-12 right-2" : "bottom-10 left-14")
          }
        >
          {draft && (
            <div role="status" className="px-2">
              <strong>
                {tools[draft.tool][0]}{" "}
                {draft.tool.endsWith("Position") && ["ورود", "حد ضرر", "هدف"][step - 1]} ·{" "}
                {toPersianDigits("نقطه " + step + " از " + tools[draft.tool][1])}
              </strong>
              <p className="text-muted-foreground">{notice}</p>
            </div>
          )}
          {pending?.tool === "note" && (
            <NoteEditor key={pending.id} initial="" save={(v) => model.saveNote(pending.id, v)} />
          )}
          {pending && pending.tool !== "note" && (
            <button
              type="button"
              className="flex items-center gap-1 rounded-lg bg-primary px-3 py-2 text-primary-foreground"
              onClick={() => model.finish()}
            >
              <Check size={16} />
              پایان
            </button>
          )}
          {!draft && notice && (
            <span role="status" className="px-2">
              {notice}
            </span>
          )}
          {item && !model.advanced && isAdvanced(item.tool) && <span>فقط خواندنی</span>}
          {item && (model.advanced || !isAdvanced(item.tool)) && (
            <>
              {item.tool === "note" && !item.locked && (
                <NoteEditor
                  key={item.id + item.text}
                  initial={item.text ?? ""}
                  save={(v) => model.saveNote(item.id, v)}
                />
              )}
              {item.tool === "rectangle" && (
                <select
                  aria-label="شفافیت رنگ زمینه"
                  disabled={item.locked}
                  value={item.opacity ?? 0.18}
                  onChange={(e) => model.edit(item.id, { opacity: Number(e.target.value) })}
                >
                  {[0, 0.1, 0.18, 0.3, 0.5, 1].map((n) => (
                    <option key={n} value={n}>
                      {toPersianDigits(Math.round(n * 100) + "٪")}
                    </option>
                  ))}
                </select>
              )}
              <button
                type="button"
                className={button}
                aria-label="رنگ خط"
                disabled={item.locked}
                onClick={() => setPalette(!palette)}
              >
                <span className="size-5 rounded-full" style={{ background: item.color }} />
              </button>
              {palette &&
                !item.locked &&
                colors.map((color, i) => (
                  <button
                    type="button"
                    key={color}
                    className={button}
                    aria-label={["آبی", "سبز", "قرمز", "نارنجی", "بنفش"][i]}
                    onClick={() => {
                      model.edit(item.id, { color });
                      setPalette(false);
                    }}
                  >
                    <span className="size-5 rounded-full" style={{ background: color }} />
                  </button>
                ))}
              <select
                aria-label="ضخامت خط"
                className="h-9 bg-background"
                disabled={item.locked}
                value={item.width}
                onChange={(e) => model.edit(item.id, { width: Number(e.target.value) })}
              >
                {[1, 2, 3, 4].map((n) => (
                  <option value={n} key={n}>
                    {toPersianDigits(String(n))} px
                  </option>
                ))}
              </select>
              <button
                type="button"
                disabled={item.locked}
                className={button}
                aria-label="خط‌چین"
                aria-pressed={item.dashed}
                onClick={() => model.edit(item.id, { dashed: !item.dashed })}
              >
                <span className={"w-6 border-t-2 " + (item.dashed ? "border-dashed" : "")} />
              </button>
              <button
                type="button"
                className={button}
                aria-label="قفل"
                aria-pressed={item.locked}
                onClick={() => model.edit(item.id, { locked: !item.locked })}
              >
                {item.locked ? <Lock size={16} /> : <LockOpen size={16} />}
              </button>
              <button
                type="button"
                className={button + " text-destructive"}
                aria-label="حذف ترسیم"
                disabled={item.locked}
                onClick={() => model.remove()}
              >
                <Trash2 size={16} />
              </button>
            </>
          )}
          <button
            type="button"
            className={button}
            aria-label={draft || pending ? "لغو" : "بستن"}
            onClick={() => model.cancel()}
          >
            <X size={16} />
          </button>
        </div>
      )}
    </div>
  );
}
