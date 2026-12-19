import { useEffect, useState } from "react";
import { getStructureStatus, openStructure } from "@/lib/chart/chart.functions";
import type { ChartBarsPage } from "@/lib/chart/types";
import type { LayerKind, StructureLayer } from "@/lib/chart/structure";
import { toPersianDigits } from "@/lib/format/persian";

const labels = { Zone: "حمایت و مقاومت", Line: "خط روند", Channel: "کانال" };
const messages = {
  Processing: "تحلیل این تاریخ هنوز آماده نیست.",
  Empty: "در این بازه ساختاری شناسایی نشد.",
  Unavailable: "دادهٔ تحلیل در دسترس نیست.",
  Stale: "داده تغییر کرده است. نمودار را دوباره بارگذاری کنید.",
  MissingLast:
    "آخرین معامله برای بخشی از سابقه موجود نیست. برای بررسی، قیمت پایانی را انتخاب کنید.",
  Insufficient: "اعتبار کافی نیست.",
};
const kinds = Object.keys(labels) as LayerKind[];
const empty: StructureLayer[] = [];

export function useStructure(page: ChartBarsPage | null) {
  const [price, setPrice] = useState<number | null>(null);
  const [hidden, setHidden] = useState<LayerKind[]>([]);
  const [pending, setPending] = useState(false);
  const [answer, setAnswer] = useState<{
    key: string;
    page: ChartBarsPage;
    layers: StructureLayer[];
    message: string;
  }>();
  const key = page?.version;
  useEffect(() => setAnswer(undefined), [page]);
  const supported = page?.basis === "Adjusted" && page.timeframe === "Daily";
  const current = supported && answer?.page === page && answer?.key === key ? answer : undefined;
  useEffect(() => {
    let active = true;
    getStructureStatus()
      .then((result) => {
        if (active && result.enabled) setPrice(result.creditsPerSymbolPerDay);
      })
      .catch(() => setPrice(null));
    return () => {
      active = false;
    };
  }, []);

  async function activate() {
    if (!page || !key || !supported || pending) return;
    setPending(true);
    try {
      const result = await openStructure({
        data: { symbol: page.instrument.symbol, version: key, priceSource: page.priceSource },
      });
      if (result.status !== "Ready" || !result.data) {
        setAnswer({
          page,
          key,
          layers: empty,
          message: result.status === "Ready" ? messages.Empty : messages[result.status],
        });
        return;
      }
      const available = result.data.layers;
      const zones = available
        .filter((x) => x.distancePercent !== null)
        .sort((a, b) => Number(a.distancePercent) - Number(b.distancePercent))
        .slice(0, 4);
      const lines = available
        .filter((x) => x.geometry.kind === "Line" && !x.geometry.events.length)
        .slice(-2);
      const channels = available
        .filter((x) => x.geometry.kind === "Channel" && !x.geometry.events.length)
        .slice(-1);
      if (!zones.length && !lines.length && !channels.length) {
        setAnswer({ page, key, layers: empty, message: messages.Empty });
        return;
      }
      const date = new Intl.DateTimeFormat("fa-IR", {
        dateStyle: "medium",
        timeZone: "UTC",
      }).format(new Date(result.data.revision.tradingDate));
      setAnswer({ page, key, layers: [...zones, ...lines, ...channels], message: "تا " + date });
    } catch {
      setAnswer({ page, key, layers: empty, message: "دریافت تحلیل انجام نشد. دوباره تلاش کنید." });
    } finally {
      setPending(false);
    }
  }

  return {
    price,
    pending,
    supported,
    current,
    activate,
    hidden,
    setHidden,
    layers: current?.layers.filter((x) => !hidden.includes(x.geometry.kind)) ?? empty,
  };
}

export function StructurePanel({ model }: { model: ReturnType<typeof useStructure> }) {
  const { price, supported, current, activate, pending, hidden, setHidden } = model;
  if (price === null) return null;
  return (
    <section dir="rtl" className="shrink-0 border-b border-hairline p-3 text-sm">
      {!supported ? (
        <p>تحلیل ساپیو در نمای روزانهٔ تعدیل‌شده فعال است.</p>
      ) : current?.layers.length ? (
        <>
          <p className="mb-2 font-medium">تحلیل ساپیو · {current.message}</p>
          {kinds.map((kind) => {
            const items = current.layers.filter((x) => x.geometry.kind === kind);
            if (!items.length) return null;
            return (
              <div key={kind} className="mb-1">
                <label className="flex min-h-9 items-center justify-between">
                  {labels[kind]}
                  <input
                    type="checkbox"
                    checked={!hidden.includes(kind)}
                    onChange={() =>
                      setHidden((old) =>
                        old.includes(kind) ? old.filter((x) => x !== kind) : [...old, kind],
                      )
                    }
                  />
                </label>
                {!hidden.includes(kind) &&
                  items.map(({ geometry: g, resistance }, i) => (
                    <div className="text-xs text-muted-foreground" key={i}>
                      {g.kind === "Zone" && (
                        <>
                          {resistance ? "مقاومت" : "حمایت"}{" "}
                          {Math.round(g.lower).toLocaleString("fa-IR")} تا{" "}
                          {Math.round(g.upper).toLocaleString("fa-IR")} ·{" "}
                        </>
                      )}
                      {toPersianDigits(String(g.touches.length))} برخورد
                    </div>
                  ))}
              </div>
            );
          })}
        </>
      ) : (
        <>
          <button
            type="button"
            className="min-h-10 w-full rounded-lg border border-hairline"
            disabled={pending}
            onClick={activate}
          >
            {pending
              ? "در حال دریافت…"
              : "تحلیل ساپیو · " + toPersianDigits(String(price)) + " اعتبار برای هر نماد در روز"}
          </button>
          {current && (
            <p role="status" className="mt-1 text-xs">
              {current.message}
            </p>
          )}
        </>
      )}
    </section>
  );
}
