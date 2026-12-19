import type { useDivergenceFocus } from "./use-divergence-focus";
import { useEffect, useRef, useState } from "react";
import { getDivergenceStatus, scanDivergences } from "@/lib/chart/chart.functions";
import type { ChartBarsPage } from "@/lib/chart/types";
import {
  filterEvents,
  focusWindow,
  parameters,
  statuses,
  type Divergence,
  type ScanResult,
} from "@/lib/chart/divergences";

const date = (v: string) => new Date(v).toLocaleDateString("fa-IR", { timeZone: "UTC" });
const num = (v: number) => v.toLocaleString("fa-IR", { maximumFractionDigits: 4 });
const messages: Record<string, string> = {
  Stale: "داده تغییر کرده است. نمودار را تازه کنید.",
  MissingLast:
    "آخرین معامله برای بخشی از سابقه موجود نیست. برای بررسی، قیمت پایانی را انتخاب کنید.",
  Insufficient: "اعتبار کافی نیست.",
  Unavailable: "این تحلیل در دسترس نیست.",
  InsufficientHistory: "دادهٔ معتبر کافی نیست.",
  Processing: "تحلیل هنوز آماده نیست.",
};
const names: Record<string, string> = {
  RD: "معمولی",
  HD: "مخفی",
  history: "پایان‌یافته",
  preview: "در حال شکل‌گیری",
};
export function Focus({
  result,
  event,
  onClose,
}: {
  result: ScanResult;
  event: Divergence;
  onClose: () => void;
}) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const el = ref.current;
    el?.showModal();
    return () => el?.close();
  }, []);
  const data = result.data!;
  const range = focusWindow(data.dates, event);
  const line = data.values[event.indicator];
  const positive = event.kind.endsWith("+");
  const color = positive ? "#059669" : "#dc2626";
  const [expanded, setExpanded] = useState(false);
  function chart() {
    if (!range || !line) return <p>دادهٔ این بازه کامل نیست.</p>;
    const { first, second, start, end } = range;
    const indexes = Array.from({ length: end - start }, (_, i) => start + i);
    const x = (i: number) => 20 + (600 * (i - start)) / (end - start - 1);
    function scale(lo: number, hi: number, base: number, height: number) {
      return (v: number) => base - (height * (v - lo)) / (hi - lo || 1);
    }
    const y = scale(
      Math.min(...result.low.slice(start, end)),
      Math.max(...result.high.slice(start, end)),
      202,
      180,
    );
    const values = line.slice(start, end).filter((v): v is number => v != null);
    const z = scale(Math.min(...values), Math.max(...values), 330, 88);
    return (
      <svg
        viewBox="0 0 640 350"
        className="w-full rounded-lg bg-muted/40"
        role="img"
        aria-label="قیمت و اندیکاتور با محور زمان مشترک"
      >
        {indexes.map((i) => {
          const ink = result.close[i] >= result.open[i] ? "#059669" : "#dc2626";
          const v = line[i],
            prev = line[i - 1];
          return (
            <g key={i}>
              <line x1={x(i)} x2={x(i)} y1={y(result.high[i])} y2={y(result.low[i])} stroke={ink} />
              <line
                x1={x(i)}
                x2={x(i)}
                y1={y(result.open[i])}
                y2={y(result.close[i]) + 0.1}
                stroke={ink}
                strokeWidth={Math.min(11, 340 / indexes.length)}
                strokeLinecap="round"
              />
              {i > start && v != null && prev != null && (
                <line
                  x1={x(i - 1)}
                  x2={x(i)}
                  y1={z(prev)}
                  y2={z(v)}
                  stroke="#548bea"
                  strokeWidth="2"
                />
              )}
            </g>
          );
        })}
        <path d="M0 222H640" stroke="currentColor" opacity=".25" />
        {[first, second].map((i) => (
          <line
            key={i}
            x1={x(i)}
            x2={x(i)}
            y1={10}
            y2={340}
            stroke="currentColor"
            opacity=".3"
            strokeDasharray="3 5"
          />
        ))}
        {[
          [y(event.first.price), y(event.second.price)],
          [z(event.first.value), z(event.second.value)],
        ].map(([a, b], i) => (
          <g key={i} onClick={() => setExpanded(true)} className="cursor-pointer">
            <line
              x1={x(first)}
              x2={x(second)}
              y1={a}
              y2={b}
              stroke={color}
              strokeWidth="4"
              strokeDasharray={event.kind.startsWith("HD") ? "9 6" : undefined}
            />
            <circle cx={x(first)} cy={a} r={5} fill={color} />
            <circle cx={x(second)} cy={b} r={5} fill={color} />
          </g>
        ))}
      </svg>
    );
  }
  return (
    <dialog
      ref={ref}
      dir="rtl"
      onCancel={onClose}
      aria-label="جزئیات واگرایی"
      className="fixed inset-0 m-auto max-h-[90dvh] w-[min(96vw,680px)] overflow-auto rounded-2xl bg-background p-4 text-sm text-foreground shadow-xl backdrop:bg-black/50 max-sm:mb-0 max-sm:pb-[max(1rem,env(safe-area-inset-bottom))]"
    >
      <div className="flex items-center justify-between">
        <strong dir="ltr">
          {parameters[event.indicator]} · {event.kind}
        </strong>
        <button type="button" className="min-h-10 px-2" onClick={onClose}>
          بستن
        </button>
      </div>
      <p>
        {statuses[event.status]} {event.confirmed && " · تأیید " + date(event.confirmed)}{" "}
        {event.ended && " · پایان " + date(event.ended)}
      </p>
      {chart()}
      <table className="w-full text-center">
        <thead>
          <tr>
            <th>تاریخ</th>
            <th>قیمت</th>
            <th>اندیکاتور</th>
          </tr>
        </thead>
        <tbody>
          {[event.first, event.second].map((p) => (
            <tr key={p.date}>
              <td>{date(p.date)}</td>
              <td>{num(p.price)}</td>
              <td dir="ltr">{num(p.value)}</td>
            </tr>
          ))}
        </tbody>
      </table>
      <p className="mt-3">
        ابطال با بسته‌شدن {positive ? "زیر" : "بالای"} {num(event.second.price)}
      </p>
      <button
        type="button"
        aria-expanded={expanded}
        className="min-h-10 text-primary"
        onClick={() => setExpanded(!expanded)}
      >
        توضیح واگرایی
      </button>
      {expanded && (
        <p>
          {positive ? "کف" : "سقف"} دوم قیمت{" "}
          {event.second.price > event.first.price ? "بالاتر" : "پایین‌تر"} و مقدار اندیکاتور{" "}
          {event.second.value > event.first.value ? "بیشتر" : "کمتر"} است. این اختلاف بازگشت روند را
          تضمین نمی‌کند.
        </p>
      )}
    </dialog>
  );
}

export function DivergencePanel({
  page,
  viewer,
  onShow,
}: {
  page: ChartBarsPage;
  viewer?: ReturnType<typeof useDivergenceFocus>;
  onShow?: () => void;
}) {
  const [price, setPrice] = useState<number>();
  const [pending, setPending] = useState(false);
  const [error, setError] = useState("");
  const [result, setResult] = useState<ScanResult | undefined>(viewer?.cache?.result);
  const [selected, select] = useState<Divergence>();
  const [filters, setFilters] = useState(viewer?.cache?.filters ?? ["RSI", "MACD", "RD", "HD"]);
  const alive = useRef(false);
  useEffect(() => {
    alive.current = true;
    void getDivergenceStatus()
      .then((x) => {
        if (alive.current && x.enabled) setPrice(x.credits);
      })
      .catch(() => {});
    return () => {
      alive.current = false;
    };
  }, []);
  if (price == null) return null;
  if (page.basis !== "Adjusted")
    return <p className="p-2 text-xs">برای بررسی واگرایی، نمودار تعدیل‌شده را انتخاب کنید.</p>;
  async function run() {
    if (pending) return;
    setPending(true);
    setError("");
    try {
      const answer = await scanDivergences({
        data: {
          symbol: page.instrument.symbol,
          version: page.version,
          priceSource: page.priceSource,
          timeframe: page.timeframe,
          basis: "Adjusted",
        },
      });
      if (!alive.current) return;
      if (answer.data && answer.version === page.version) {
        setResult(answer);
        viewer?.save(answer, filters);
      } else setError(messages[answer.status] ?? "تحلیل در دسترس نیست.");
    } catch {
      if (alive.current) setError("دریافت تحلیل انجام نشد. دوباره تلاش کنید.");
    } finally {
      if (alive.current) setPending(false);
    }
  }
  const data = result?.data;
  const rows = filterEvents(data?.events ?? [], filters);
  return (
    <section className="border-b border-hairline p-3 text-xs" aria-label="واگرایی‌ها">
      {!data ? (
        <>
          <p>
            سقف روزانهٔ مشترک با تحلیل ساپیو برای هر نماد {num(price)} اعتبار است، حتی اگر واگرایی
            پیدا نشود.
          </p>
          <button
            type="button"
            className="mt-2 min-h-10 w-full rounded-lg border border-hairline"
            disabled={pending}
            onClick={run}
          >
            {pending ? "در حال بررسی…" : "بررسی واگرایی‌ها"}
          </button>
          {error && <p role="alert">{error}</p>}
        </>
      ) : (
        <>
          <div className="flex justify-between">
            <strong>{num(rows.filter((e) => e.status === "Active").length)} واگرایی فعال</strong>
            <button
              type="button"
              onClick={() => {
                setResult(undefined);
                viewer?.save(undefined, filters);
              }}
            >
              بستن
            </button>
          </div>
          <p>تا {date(data.asOf)}</p>
          <div className="my-2 flex flex-wrap gap-1">
            {[...data.available, ...Object.keys(names)].map((k) => (
              <button
                type="button"
                key={k}
                className="min-h-9 rounded-md border px-2 aria-pressed:bg-primary/10 aria-pressed:text-primary"
                aria-pressed={filters.includes(k)}
                onClick={() =>
                  setFilters((old) => (old.includes(k) ? old.filter((x) => x !== k) : [...old, k]))
                }
              >
                {names[k] ?? k}
              </button>
            ))}
          </div>
          {!rows.length && (
            <p role="status">
              {data.events.length
                ? "با این فیلترها موردی یافت نشد."
                : "در این بازه واگرایی پیدا نشد."}
            </p>
          )}
          <div className="max-h-56 overflow-y-auto">
            {rows.map((e) => (
              <button
                type="button"
                key={e.id}
                className="flex min-h-11 w-full flex-wrap items-center justify-between gap-1 border-b border-hairline"
                onClick={() => {
                  if (viewer && result) {
                    if (viewer.show(e, result, filters)) onShow?.();
                  } else select(e);
                }}
              >
                <b dir="ltr" className={e.kind.endsWith("+") ? "text-emerald-600" : "text-red-500"}>
                  {e.indicator} {e.kind}
                </b>
                <span>
                  {statuses[e.status]} · {date(e.confirmed ?? e.second.date)}
                </span>
              </button>
            ))}
          </div>
          {selected && result && (
            <Focus event={selected} result={result} onClose={() => select(undefined)} />
          )}
        </>
      )}
    </section>
  );
}
