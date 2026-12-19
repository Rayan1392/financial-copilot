import { useEffect, useRef, useState } from "react";
import { getPatternStatus, scanPatterns } from "@/lib/chart/chart.functions";
import { category, kinds, states, type Pattern } from "@/lib/chart/patterns";
import type { ChartBarsPage } from "@/lib/chart/types";
import type { useDivergenceFocus } from "./use-divergence-focus";

const date = (v: string) => new Date(v).toLocaleDateString("fa-IR", { timeZone: "UTC" });
const num = (v: number) => v.toLocaleString("fa-IR", { maximumFractionDigits: 4 });
const tabs = { active: "تأییدشده", pending: "در حال تشکیل", history: "تاریخچه" };
const errors: Record<string, string> = {
  Stale: "داده تغییر کرده است. نمودار را تازه کنید.",
  MissingLast:
    "آخرین معامله برای بخشی از سابقه موجود نیست. برای بررسی، قیمت پایانی را انتخاب کنید.",
  Insufficient: "اعتبار کافی نیست.",
  InsufficientHistory: "سابقهٔ معتبر کافی نیست.",
  Unavailable: "این نماد در دسترس نیست.",
};

export function PatternPanel({
  page,
  viewer,
  onShow,
}: {
  page: ChartBarsPage;
  viewer: ReturnType<typeof useDivergenceFocus>;
  onShow?: () => void;
}) {
  const [price, setPrice] = useState<number>();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const [tab, setTab] = useState<keyof typeof tabs>("active");
  const alive = useRef(false);
  useEffect(() => {
    alive.current = true;
    void getPatternStatus()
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
    return <p className="p-2 text-xs">الگوهای دوقلو روی نمودار تعدیل‌شده در دسترس‌اند.</p>;
  async function run() {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const answer = await scanPatterns({
        data: {
          symbol: page.instrument.symbol,
          timeframe: page.timeframe,
          basis: "Adjusted",
          version: page.version,
          priceSource: page.priceSource,
        },
      });
      if (!alive.current) return;
      if (answer.data && answer.version === page.version) viewer.storePatterns(answer.data);
      else setError(errors[answer.status] ?? "بررسی الگوها انجام نشد.");
    } catch {
      if (alive.current) setError("دریافت الگوها انجام نشد. دوباره تلاش کنید.");
    } finally {
      if (alive.current) setBusy(false);
    }
  }
  const data = viewer.patterns;
  const rows = data?.events.filter((e) => category(e) === tab) ?? [];
  return (
    <section className="border-b border-hairline p-3 text-xs" aria-label="الگوهای دوقلو">
      {!data ? (
        <>
          <p>
            سقف مشترک تحلیل ساپیو برای هر نماد در روز {num(price)} اعتبار است، حتی اگر الگویی پیدا
            نشود.
          </p>
          <button
            type="button"
            className="mt-2 min-h-10 w-full rounded-lg border border-hairline"
            disabled={busy}
            onClick={run}
          >
            {busy ? "در حال بررسی…" : "بررسی سقف و کف دوقلو"}
          </button>
          {error && <p role="alert">{error}</p>}
        </>
      ) : (
        <>
          <strong>
            الگوهای دوقلو · {num(data.events.filter((e) => category(e) === "active").length)} فعال
          </strong>
          <p className="mt-1 text-muted-foreground">تا {date(data.asOf)}</p>
          <div className="my-2 flex flex-wrap gap-1">
            {(Object.keys(tabs) as (keyof typeof tabs)[]).map((t) => (
              <button
                type="button"
                key={t}
                aria-pressed={tab === t}
                className="min-h-9 rounded-md border px-2 aria-pressed:bg-primary/10 aria-pressed:text-primary"
                onClick={() => setTab(t)}
              >
                {tabs[t]}
              </button>
            ))}
          </div>
          {!rows.length && <p role="status">در این بخش الگویی پیدا نشد.</p>}
          <div className="max-h-56 overflow-y-auto">
            {rows.map((e) => (
              <button
                type="button"
                key={e.id}
                className="flex min-h-11 w-full flex-wrap items-center justify-between gap-1 border-b border-hairline"
                onClick={() => {
                  viewer.showPattern({ pattern: e, data });
                  onShow?.();
                }}
              >
                <strong>{kinds[e.kind]}</strong>
                <span>
                  {states[e.state]} · {date(e.changes.at(-1)!.date)}
                </span>
              </button>
            ))}
          </div>
        </>
      )}
    </section>
  );
}

export function PatternDetails({ pattern: p, onClose }: { pattern: Pattern; onClose: () => void }) {
  const ref = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    const el = ref.current;
    el?.showModal();
    return () => el?.close();
  }, []);
  return (
    <dialog
      ref={ref}
      dir="rtl"
      onCancel={onClose}
      aria-label="جزئیات الگو"
      className="fixed inset-0 m-auto max-h-[90dvh] w-[min(96vw,420px)] overflow-auto rounded-2xl bg-background p-4 text-sm text-foreground shadow-xl backdrop:bg-black/50 max-sm:mb-0 max-sm:pb-[max(1rem,env(safe-area-inset-bottom))]"
    >
      <div className="flex items-center justify-between">
        <strong>
          {kinds[p.kind]} · {states[p.state]}
        </strong>
        <button type="button" className="min-h-10 px-2" onClick={onClose}>
          بستن
        </button>
      </div>
      <table className="my-3 w-full text-center">
        <thead>
          <tr>
            <th>نقطه</th>
            <th>تاریخ</th>
            <th>قیمت</th>
          </tr>
        </thead>
        <tbody>
          {[p.first, p.neck, p.second, p.breakout].map(
            (v, i) =>
              v && (
                <tr key={i}>
                  <td>{["اول", "خط گردن", "دوم", "تأیید شکست"][i]}</td>
                  <td>{date(v.date)}</td>
                  <td>{num(v.price)}</td>
                </tr>
              ),
          )}
        </tbody>
      </table>
      <p>نخستین تاریخ تشخیص {date(p.available)}</p>
      <p>
        ابطال با بسته‌شدن در {num(p.invalidation)} یا {p.kind === "Top" ? "بالاتر" : "پایین‌تر"}
      </p>
      <ol className="mt-3 border-t">
        {p.changes.map((x) => (
          <li className="flex justify-between py-1" key={x.date}>
            <span>{states[x.state]}</span>
            {date(x.date)}
          </li>
        ))}
      </ol>
    </dialog>
  );
}
