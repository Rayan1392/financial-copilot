import { useEffect, useRef, useState } from "react";
import {
  getTriangleStatus,
  scanTriangles,
  getFlagStatus,
  scanFlags,
  getRectangleStatus,
  getShoulderStatus,
  getWedgeStatus,
  scanWedges,
  scanShoulders,
  scanRectangles,
} from "@/lib/chart/chart.functions";
import {
  triangleNames,
  wedgeLevels,
  shoulderLabels,
  rangeHistory,
  rangeMetrics,
  rangeStates,
  visibleStructures,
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
type PanelProps = {
  page: ChartBarsPage;
  viewer: ReturnType<typeof useDivergenceFocus>;
  onShow?: () => void;
};

const families = {
  triangles: {
    title: "الگوهای مثلث",
    status: getTriangleStatus,
    scan: scanTriangles,
    store: "storeTriangles",
  },
  flags: {
    title: "پرچم و پرچم سه‌گوش",
    status: getFlagStatus,
    scan: scanFlags,
    store: "storeFlags",
  },
  rectangles: {
    title: "مستطیل و محدودهٔ رِنج",
    status: getRectangleStatus,
    scan: scanRectangles,
    store: "storeRectangles",
  },
  shoulders: {
    title: "سر و شانه",
    status: getShoulderStatus,
    scan: scanShoulders,
    store: "storeShoulders",
  },
  wedges: {
    title: "کنج صعودی و نزولی",
    status: getWedgeStatus,
    scan: scanWedges,
    store: "storeWedges",
  },
} as const;
type Family = keyof typeof families;
export function TrianglePanel(props: PanelProps) {
  return (
    <>
      {(Object.keys(families) as Family[]).map((family) => (
        <StructureList key={family} {...props} family={family} />
      ))}
    </>
  );
}

function StructureList({ family, page, viewer, onShow }: PanelProps & { family: Family }) {
  const flags = family === "flags",
    rectangle = family === "rectangles",
    wedges = family === "wedges";
  const { title, status, scan, store } = families[family];
  const [midpoint, setMidpoint] = useState(true);
  const [direction, setDirection] = useState("");
  const [access, setAccess] = useState<{ credits: number; kinds: TriangleKind[] }>();
  const [tab, setTab] = useState<keyof typeof tabs>("active");
  const [kind, setKind] = useState("");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  const active = useRef(false);
  useEffect(() => {
    active.current = true;
    status()
      .then((x) => {
        if (active.current && x.enabled) setAccess(x);
      })
      .catch(() => {});
    return () => {
      active.current = false;
    };
  }, [status]);
  if (!access) return null;
  if (page.basis !== "Adjusted")
    return <p className="p-2 text-xs">بررسی {title} به نمودار تعدیل‌شده نیاز دارد.</p>;
  const data =
    family === "triangles" || flags
      ? visibleStructures(flags, viewer.triangles, viewer.flags)
      : viewer[family];
  const category = (t: Triangle) =>
    t.range && rangeStates.some((state) => state === t.state) ? "active" : triangleTab(t.state);
  const matches = (t: Triangle) =>
    rectangle
      ? !direction || direction === t.state || direction === t.direction
      : (!kind || kind === t.kind) && (!direction || direction === t.direction);
  const rows = data?.events.filter((t) => category(t) === tab && matches(t)).reverse() ?? [];
  async function run() {
    if (busy) return;
    setBusy(true);
    setError("");
    try {
      const result = await scan({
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
        viewer[store](result.data);
      else setError(messages[result.status] ?? "بررسی الگوها در دسترس نیست.");
    } catch {
      if (active.current) setError("دریافت الگوها ناموفق بود.");
    } finally {
      if (active.current) setBusy(false);
    }
  }
  return (
    <section aria-label={title} className="border-b border-hairline p-3 text-xs">
      <strong>{title}</strong>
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
            {busy ? "در حال بررسی…" : "بررسی " + title}
          </button>
          {error && <p role="alert">{error}</p>}
        </>
      ) : (
        <>
          {(flags || rectangle || wedges) && (
            <>
              <p className="my-2">
                {page.instrument.symbol} ·{" "}
                {{ Daily: "روزانه", Weekly: "هفتگی", Monthly: "ماهانه" }[page.timeframe]} ·{" "}
                {page.priceSource === "Last" ? "آخرین معامله" : "پایانی"}
              </p>
              {(!wedges || tab !== "pending") && (
                <select
                  aria-label={wedges ? "جهت شکست" : rectangle ? "وضعیت محدوده" : "جهت میله"}
                  className="w-full rounded-md border bg-background p-2"
                  value={direction}
                  onChange={(e) => setDirection(e.target.value)}
                >
                  <option value="">{rectangle ? "همهٔ وضعیت‌ها" : "هر دو جهت"}</option>
                  {rectangle &&
                    tab === "active" &&
                    rangeStates.map((state) => (
                      <option key={state} value={state}>
                        {phaseNames[state]}
                      </option>
                    ))}
                  {rectangle &&
                    tab === "history" &&
                    (["Target", "Invalidated", "Expired", "Interrupted"] as const).map((k) => (
                      <option key={k} value={k}>
                        {phaseNames[k]}
                      </option>
                    ))}
                  <option value="Up">{rectangle || wedges ? "شکست صعودی" : "صعودی"}</option>
                  <option value="Down">{rectangle || wedges ? "شکست نزولی" : "نزولی"}</option>
                </select>
              )}
            </>
          )}
          {family === "triangles" &&
            !rectangle &&
            !flags &&
            viewer.triangles &&
            data.events.length < viewer.triangles.events.length && (
              <p>موارد مشترک در بخش پرچم سه‌گوش نمایش داده می‌شوند.</p>
            )}
          {rectangle ? (
            <label className="flex items-center gap-2 py-2">
              <input
                type="checkbox"
                checked={midpoint}
                onChange={(e) => setMidpoint(e.target.checked)}
              />
              نمایش خط میانی هنگام انتخاب محدوده
            </label>
          ) : (
            <select
              aria-label={"نوع " + title}
              className="my-2 w-full rounded-md border bg-background p-2"
              value={kind}
              onChange={(e) => setKind(e.target.value)}
            >
              <option value="">همهٔ انواع</option>
              {access.kinds.map((k) => (
                <option key={k} value={k}>
                  {triangleNames[k]}
                </option>
              ))}
            </select>
          )}
          <div className="flex flex-wrap gap-1">
            {(Object.keys(tabs) as (keyof typeof tabs)[])
              .filter((k) => !rectangle || k !== "pending")
              .map((k) => (
                <button
                  type="button"
                  key={k}
                  aria-pressed={tab === k}
                  onClick={() => {
                    setTab(k);
                    if (rectangle || wedges) setDirection("");
                  }}
                  className="min-h-9 rounded-md border px-2 aria-pressed:bg-primary/10 aria-pressed:text-primary"
                >
                  {rectangle && k === "active" ? "جاری" : tabs[k]} (
                  {num(data.events.filter((x) => category(x) === k && matches(x)).length)})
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
                  viewer.showPattern({
                    triangle: rectangle
                      ? {
                          ...t,
                          midpoint,
                          relatedRanges: rangeHistory(t, viewer.triangles, viewer.flags),
                        }
                      : t,
                    data,
                  });
                  onShow?.();
                }}
              >
                {triangleNames[t.kind]} · {phaseNames[t.state]}{" "}
                {t.direction === "Up" ? "صعودی" : t.direction === "Down" ? "نزولی" : ""}
                <div className="mt-1 text-muted-foreground">
                  {date(t.breakout?.date ?? t.available)} ·{" "}
                  {num(t.contacts.length + (t.range?.laterTouches.length ?? 0))} برخورد{" "}
                  {t.wedge && <p>فشردگی تا آخرین برخورد {num(t.wedge.contraction * 100)}٪</p>}
                  {t.range && (
                    <p>
                      کف {num(t.lower.start)} · سقف {num(t.upper.start)} · موقعیت{" "}
                      {num(rangeMetrics(t)!.position)}٪
                    </p>
                  )}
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
  const metrics = rangeMetrics(t);
  const levels = wedgeLevels(t);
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
      {t.range && metrics && (
        <>
          <p>
            کف {num(metrics.floor)} · سقف {num(metrics.ceiling)} · ارتفاع {num(metrics.width)}
          </p>
          <p>
            عمر {num(t.range.age)} فاصلهٔ کندلی · برخورد با کف {num(metrics.lows)} و سقف{" "}
            {num(metrics.highs)}
          </p>
          <p>
            قیمت بررسی‌شده {num(t.range.lastClose)} · موقعیت {num(metrics.position)}٪
          </p>
          <p>
            فاصله تا کف {num(metrics.toFloor)} · تا سقف {num(metrics.toCeiling)}
          </p>
          {!t.breakout && (
            <p>
              شکست با بسته‌شدن بالاتر از {num(metrics.ceiling + t.range.margin)} یا پایین‌تر از{" "}
              {num(metrics.floor - t.range.margin)}
            </p>
          )}
          {t.relatedRanges?.map((x) => (
            <details key={x.id}>
              <summary>سابقهٔ {triangleNames[x.kind]}</summary>
              {x.changes.map((c) => (
                <p key={c.date + c.state}>
                  {date(c.date)} · {phaseNames[c.state]}
                </p>
              ))}
            </details>
          ))}
        </>
      )}
      {t.pole && (
        <>
          <p>
            میلهٔ {t.direction === "Up" ? "صعودی" : "نزولی"} از {date(t.pole.start.date)} ·{" "}
            {num(t.pole.start.price)} تا {num(t.contacts[0].price)}
          </p>
          <p>
            ارتفاع میله {num(Math.abs(t.contacts[0].price - t.pole.start.price))} · اصلاح{" "}
            {num(100 * t.pole.retracement)}٪
          </p>
          <p>
            حجم اصلاح نسبت به میله{" "}
            {t.pole.consolidationVolumeRatio == null
              ? "نامشخص"
              : num(t.pole.consolidationVolumeRatio) + " برابر"}
          </p>
        </>
      )}
      {t.relatedTriangle && (
        <details>
          <summary>سابقهٔ مثلث متقارن</summary>
          {t.relatedTriangle.changes.map((x) => (
            <p key={x.date + x.state}>
              {date(x.date)} · {phaseNames[x.state]}
            </p>
          ))}
        </details>
      )}
      {t.wedge && levels && (
        <>
          <p>فشردگی تا آخرین برخورد {num(t.wedge.contraction * 100)}٪</p>
          <p>
            {t.breakout ? "در زمان شکست" : "آخرین مرزهای معتبر"} · سقف {num(levels.upper)} · کف{" "}
            {num(levels.lower)}
          </p>
          {levels.above != null && levels.below != null && (
            <p>
              تأیید با بسته‌شدن بالاتر از {num(levels.above)} یا پایین‌تر از {num(levels.below)}
            </p>
          )}
        </>
      )}
      {t.shoulders && (
        <>
          <p>
            شانهٔ راست {date(t.contacts[4].date)} · تأیید نقطه {date(t.contacts[4].confirmed)}
          </p>
          <p>
            ارتفاع سر از خط گردن {num(t.shoulders.height)} · حاشیهٔ شکست {num(t.shoulders.margin)}
          </p>
          {t.shoulders.trigger != null && (
            <p>
              تأیید با بسته‌شدن {t.kind === "HeadShoulders" ? "پایین‌تر" : "بالاتر"} از{" "}
              {num(t.shoulders.trigger)}
            </p>
          )}
        </>
      )}
      {!t.shoulders && !t.range && t.kind !== "Flag" && (
        <p>رأس نظری، {num(t.apexOffset)} کندل پس از شروع</p>
      )}
      {[...t.contacts, ...(t.range?.laterTouches ?? [])].map((c, index) => (
        <div key={c.date} className="flex justify-between">
          <span>
            {t.shoulders ? shoulderLabels[index] : c.high ? "سقف" : "کف"} · {date(c.date)}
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
                (t.pole ? " برابر میانگین دورهٔ اصلاح" : " برابر میانگین ۲۰ کندل قبلی") +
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
