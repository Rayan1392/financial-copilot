import { useEffect, useRef, useState } from "react";
import { getTriangleStatus, scanTriangles } from "@/lib/chart/chart.functions";
import {
  triangleNames,
  phaseNames,
  triangleTab,
  type TriangleKind,
  type Triangle,
} from "@/lib/chart/triangles";
import type { ChartBarsPage } from "@/lib/chart/types";
import type { useDivergenceFocus } from "./use-divergence-focus";

const date = (v: string) => new Date(v).toLocaleDateString("fa-IR", { timeZone: "UTC" });
const num = (v: number) => v.toLocaleString("fa-IR", { maximumFractionDigits: 4 });
const tabs = { active: "تأییدشده", pending: "در حال تشکیل", history: "تاریخچه" };
const messages: Record<string, string> = {
  Stale: "داده تغییر کرده است. نمودار را تازه کنید.",
  Insufficient: "اعتبار کافی نیست.",
  InsufficientHistory: "سابقهٔ معتبر کافی نیست.",
  MissingLast: "آخرین معامله ناقص است. قیمت پایانی را انتخاب کنید.",
};
export function TrianglePanel({
  page,
  viewer,
  onShow,
}: {
  page: ChartBarsPage;
  viewer: ReturnType<typeof useDivergenceFocus>;
  onShow?: () => void;
}) {
  const [access, setAccess] = useState<{ credits: number; kinds: TriangleKind[] }>();
  const [tab, setTab] = useState<keyof typeof tabs>("active");
  const [kind, setKind] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const active = useRef(false);
  useEffect(() => {
    active.current = true;
    getTriangleStatus()
      .then((x) => {
        if (active.current && x.enabled) setAccess(x);
      })
      .catch(() => {});
    return () => {
      active.current = false;
    };
  }, []);
  if (!access) return null;
  if (page.basis !== "Adjusted")
    return <p className="p-2 text-xs">بررسی مثلث‌ها به نمودار تعدیل‌شده نیاز دارد.</p>;
  const data = viewer.triangles;
  const rows =
    data?.events
      .filter((t) => triangleTab(t.state) === tab && (!kind || kind === t.kind))
      .reverse() ?? [];
  async function run() {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const result = await scanTriangles({
        data: {
          symbol: page.instrument.symbol,
          version: page.version,
          timeframe: page.timeframe,
          basis: "Adjusted",
          priceSource: page.priceSource,
        },
      });
      if (!active.current) return;
      if (
        result.data &&
        result.version === page.version &&
        result.timeframe === page.timeframe &&
        result.priceSource === (page.priceSource ?? "Close")
      )
        viewer.storeTriangles(result.data);
      else setError(messages[result.status] ?? "بررسی مثلث‌ها در دسترس نیست.");
    } catch {
      if (active.current) setError("دریافت الگوها ناموفق بود.");
    } finally {
      if (active.current) setBusy(false);
    }
  }
  return (
    <section aria-label="الگوهای مثلث" className="border-b border-hairline p-3 text-xs">
      <strong>الگوهای مثلث</strong>
      {!data ? (
        <>
          <p className="my-2">
            سقف مشترک تحلیل نمودار هر نماد در روز {num(access.credits)} اعتبار است، حتی اگر الگویی
            پیدا نشود.
          </p>
          <button
            type="button"
            className="min-h-10 w-full rounded-lg border"
            disabled={busy}
            onClick={run}
          >
            {busy ? "در حال بررسی…" : "بررسی مثلث‌ها"}
          </button>
          {error && <p role="alert">{error}</p>}
        </>
      ) : (
        <>
          <select
            aria-label="نوع مثلث"
            className="my-2 w-full rounded-md border bg-background p-2"
            value={kind}
            onChange={(e) => setKind(e.target.value)}
          >
            <option value="">همهٔ مثلث‌ها</option>
            {access.kinds.map((k) => (
              <option key={k} value={k}>
                {triangleNames[k]}
              </option>
            ))}
          </select>
          <div className="flex flex-wrap gap-1">
            {(Object.keys(tabs) as (keyof typeof tabs)[]).map((k) => (
              <button
                type="button"
                key={k}
                aria-pressed={tab === k}
                onClick={() => setTab(k)}
                className="min-h-9 rounded-md border px-2 aria-pressed:bg-primary/10 aria-pressed:text-primary"
              >
                {tabs[k]} (
                {num(
                  data.events.filter(
                    (x) => triangleTab(x.state) === k && (!kind || x.kind === kind),
                  ).length,
                )}
                )
              </button>
            ))}
          </div>
          {!rows.length && (
            <p role="status" className="py-2">
              در این بخش الگویی پیدا نشد.
            </p>
          )}
          <div className="max-h-64 overflow-y-auto">
            {rows.map((t) => (
              <button
                key={t.id}
                type="button"
                className="block w-full border-b py-3 text-right"
                onClick={() => {
                  viewer.showPattern({ triangle: t, data });
                  onShow?.();
                }}
              >
                {triangleNames[t.kind]} · {phaseNames[t.state]}{" "}
                {t.direction === "Up" ? "صعودی" : t.direction === "Down" ? "نزولی" : ""}
                <div className="mt-1 text-muted-foreground">
                  {date(t.breakout?.date ?? t.available)} · {num(t.contacts.length)} برخورد{" "}
                  {t.retest ? "· پولبک" : ""}
                </div>
              </button>
            ))}
          </div>
        </>
      )}
    </section>
  );
}

export function TriangleDetails({ item: t, close }: { item: Triangle; close: () => void }) {
  const dialog = useRef<HTMLDialogElement>(null);
  useEffect(() => {
    dialog.current?.showModal();
  }, []);
  return (
    <dialog
      ref={dialog}
      onClose={close}
      dir="rtl"
      className="fixed inset-0 m-auto max-h-[80vh] w-80 max-w-[94vw] overflow-auto rounded-xl bg-background p-4 text-sm leading-7 text-foreground backdrop:bg-black/40"
    >
      <button className="float-left px-2" type="button" onClick={close}>
        بستن
      </button>
      <strong>
        {triangleNames[t.kind]} · {phaseNames[t.state]}
      </strong>
      <p>نخستین تشخیص {date(t.available)}</p>
      <p>رأس نظری، {num(t.apexOffset)} کندل پس از شروع</p>
      {t.contacts.map((c) => (
        <div key={c.date} className="flex justify-between">
          <span>
            {c.high ? "سقف" : "کف"} · {date(c.date)}
          </span>
          {num(c.price)}
        </div>
      ))}
      {t.breakout && (
        <>
          <p>
            شکست {t.direction === "Up" ? "صعودی" : "نزولی"} در {date(t.breakout.date)} با قیمت{" "}
            {num(t.breakout.price)}
          </p>
          <p>سطح شکست {num(t.boundary!)}</p>
          <p>
            حجم شکست{" "}
            {t.volumeRatio == null
              ? "نامشخص"
              : num(t.volumeRatio) +
                " برابر میانگین ۲۰ کندل قبلی" +
                (t.volumeRatio >= 1.5 ? " · بالا" : "")}
          </p>
          <p>سطح ابطال {num(t.invalidation!)}</p>
          {t.target != null && <p>هدف هندسی {num(t.target)} (برآورد هندسی، بدون تضمین تحقق)</p>}
        </>
      )}
      <ol className="mt-2 border-t">
        {t.changes.map((x) => (
          <li key={x.date}>
            {date(x.date)} · {phaseNames[x.state]}
          </li>
        ))}
      </ol>
    </dialog>
  );
}
