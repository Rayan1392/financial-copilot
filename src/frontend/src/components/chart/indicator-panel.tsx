import { useMemo, useState } from "react";
import { Eye, EyeOff, Plus, X } from "lucide-react";
import type { ActiveIndicator } from "@/lib/chart/adapter";
import {
  availableIndicators,
  defaultParams,
  indicatorSpec,
  normalizeParams,
  type IndicatorSpec,
} from "@/lib/chart/indicators/catalog";
import { newIndicatorUid, paneCount } from "@/lib/chart/indicator-memory";
import { toPersianDigits } from "@/lib/format/persian";
import { cn } from "@/lib/utils";

interface IndicatorPanelProps {
  showLimits: boolean;
  setShowLimits: (visible: boolean) => void;
  indicators: ActiveIndicator[];
  onChange: (next: ActiveIndicator[]) => void;
  hasVolume: boolean;
  maxPanes: number;
  className?: string;
}

const GROUPS: { title: string; test: (spec: IndicatorSpec) => boolean }[] = [
  { title: "میانگین‌ها", test: (s) => ["sma", "ema", "wma", "hma", "vwma"].includes(s.id) },
  {
    title: "روی قیمت",
    test: (s) => s.placement === "overlay" && !["sma", "ema", "wma", "hma", "vwma"].includes(s.id),
  },
  {
    title: "نوسان‌نماها (پنل جدا)",
    test: (s) => s.placement === "pane" && !s.needsVolume && s.id !== "volume",
  },
  {
    title: "حجم",
    test: (s) => s.placement === "pane" && (s.needsVolume === true || s.id === "volume"),
  },
];

const paramText = (item: ActiveIndicator) => toPersianDigits(Object.values(item.params).join("، "));

/**
 * Feature 215 C1: the indicator list. Active indicators on top (parameters, show/hide, remove); the catalog below,
 * grouped, with search. Moving averages can be added more than once; others once.
 */
export function IndicatorPanel({
  showLimits,
  setShowLimits,
  indicators,
  onChange,
  hasVolume,
  maxPanes,
  className,
}: IndicatorPanelProps) {
  const [query, setQuery] = useState("");
  const [editing, setEditing] = useState<string | null>(null);
  const specs = useMemo(() => availableIndicators(hasVolume), [hasVolume]);
  const panes = paneCount(indicators);
  const visibleActive = indicators.filter(
    (item) => hasVolume || !indicatorSpec(item.id).needsVolume,
  );

  const matches = (spec: IndicatorSpec) => {
    const q = query.trim().toLowerCase();
    return !q || spec.nameFa.includes(q) || spec.nameEn.toLowerCase().includes(q);
  };

  const add = (spec: IndicatorSpec) => {
    if (spec.placement === "pane" && panes >= maxPanes) return;
    const item: ActiveIndicator = {
      uid: newIndicatorUid(),
      id: spec.id,
      params: defaultParams(spec),
      visible: true,
    };
    onChange([...indicators, item]);
  };
  const update = (uid: string, patch: Partial<ActiveIndicator>) =>
    onChange(indicators.map((item) => (item.uid === uid ? { ...item, ...patch } : item)));
  const remove = (uid: string) => onChange(indicators.filter((item) => item.uid !== uid));

  return (
    <div dir="rtl" className={cn("flex min-h-0 flex-col text-sm", className)}>
      <div className="p-3 pb-2">
        <label className="mb-2 flex min-h-10 cursor-pointer items-center justify-between gap-2">
          نمایش نشانگر حد نوسان
          <input
            type="checkbox"
            role="switch"
            className="size-4 accent-emerald"
            checked={showLimits}
            onChange={(event) => setShowLimits(event.currentTarget.checked)}
          />
        </label>
        <input
          type="search"
          value={query}
          onChange={(event) => setQuery(event.target.value)}
          placeholder="جست‌وجوی اندیکاتور…"
          aria-label="جست‌وجوی اندیکاتور"
          className="h-9 w-full rounded-md border border-hairline bg-background px-3 text-sm outline-none focus-visible:ring-2 focus-visible:ring-primary/40"
        />
      </div>
      <div className="min-h-0 flex-1 overflow-y-auto px-3 pb-3 scrollbar-thin">
        {visibleActive.length > 0 && (
          <section aria-label="اندیکاتورهای فعال" className="mb-3">
            <h3 className="mb-1 text-xs text-muted-foreground">
              فعال · پنل‌ها {toPersianDigits(panes)} از {toPersianDigits(maxPanes)}
            </h3>
            <ul className="space-y-1">
              {visibleActive.map((item) => {
                const spec = indicatorSpec(item.id);
                return (
                  <li key={item.uid} className="rounded-md border border-hairline">
                    <div className="flex h-9 items-center gap-1 px-2">
                      <span
                        aria-hidden
                        className="size-2.5 shrink-0 rounded-full"
                        style={{ background: spec.lines[0]?.color }}
                      />
                      <button
                        type="button"
                        className={cn(
                          "min-w-0 flex-1 truncate text-start",
                          !item.visible && "text-muted-foreground",
                        )}
                        onClick={() => setEditing(editing === item.uid ? null : item.uid)}
                        aria-expanded={editing === item.uid}
                        disabled={spec.params.length === 0}
                      >
                        {spec.nameFa}
                        {spec.params.length > 0 && (
                          <span className="ms-2 text-xs text-muted-foreground font-fanum">
                            {paramText(item)}
                          </span>
                        )}
                      </button>
                      <button
                        type="button"
                        aria-label={
                          item.visible ? `پنهان کردن ${spec.nameFa}` : `نمایش ${spec.nameFa}`
                        }
                        className="grid size-8 place-items-center rounded hover:bg-muted"
                        onClick={() => update(item.uid, { visible: !item.visible })}
                      >
                        {item.visible ? <Eye className="size-4" /> : <EyeOff className="size-4" />}
                      </button>
                      <button
                        type="button"
                        aria-label={`حذف ${spec.nameFa}`}
                        className="grid size-8 place-items-center rounded hover:bg-muted"
                        onClick={() => remove(item.uid)}
                      >
                        <X className="size-4" />
                      </button>
                    </div>
                    {editing === item.uid && spec.params.length > 0 && (
                      <div className="grid grid-cols-2 gap-2 border-t border-hairline p-2">
                        {spec.params.map((param) => (
                          <label
                            key={param.key}
                            className="flex flex-col gap-1 text-xs text-muted-foreground"
                          >
                            {param.labelFa}
                            <input
                              type="number"
                              inputMode="decimal"
                              min={param.min}
                              max={param.max}
                              step={param.step ?? 1}
                              defaultValue={item.params[param.key]}
                              onBlur={(event) => {
                                const value = Number(event.target.value);
                                const params = normalizeParams(spec, {
                                  ...item.params,
                                  [param.key]: value,
                                });
                                event.target.value = String(params[param.key]);
                                update(item.uid, { params });
                              }}
                              className="h-8 rounded border border-hairline bg-background px-2 text-sm text-foreground font-fanum"
                            />
                          </label>
                        ))}
                      </div>
                    )}
                  </li>
                );
              })}
            </ul>
          </section>
        )}
        {GROUPS.map((group) => {
          const list = specs.filter((spec) => group.test(spec) && matches(spec));
          if (list.length === 0) return null;
          return (
            <section key={group.title} aria-label={group.title} className="mb-3">
              <h3 className="mb-1 text-xs text-muted-foreground">{group.title}</h3>
              <ul>
                {list.map((spec) => {
                  const repeatable = ["sma", "ema", "wma", "hma", "vwma"].includes(spec.id);
                  const already = indicators.some((item) => item.id === spec.id);
                  const paneFull = spec.placement === "pane" && panes >= maxPanes;
                  const disabled = (!repeatable && already) || paneFull;
                  return (
                    <li key={spec.id}>
                      <button
                        type="button"
                        disabled={disabled}
                        onClick={() => add(spec)}
                        className="flex h-9 w-full items-center gap-2 rounded px-2 text-start hover:bg-muted disabled:opacity-50 disabled:hover:bg-transparent"
                        title={paneFull ? "حداکثر تعداد پنل پر شده است" : undefined}
                      >
                        <span
                          aria-hidden
                          className="size-2.5 shrink-0 rounded-full"
                          style={{ background: spec.lines[0]?.color }}
                        />
                        <span className="flex-1 truncate">{spec.nameFa}</span>
                        <span className="text-xs text-muted-foreground" dir="ltr">
                          {spec.nameEn}
                        </span>
                        <Plus className="size-4 text-muted-foreground" aria-hidden />
                      </button>
                    </li>
                  );
                })}
              </ul>
            </section>
          );
        })}
        <p className="mt-2 text-xs leading-5 text-muted-foreground">
          عددها با همان موتوری حساب می‌شوند که کارت تحلیل تکنیکال ساپیو را می‌سازد.
        </p>
      </div>
    </div>
  );
}
