import { useEffect, useState } from "react";
import {
  getStoredAuthenticatedUser,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import type { PriceSource, ChartBarsPage } from "@/lib/chart/types";
import { ChartSegment } from "./chart-segment";

function accountKey() {
  const user = getStoredAuthenticatedUser();
  return user ? ["sapio.chart.price.v1", user.tenantId, user.userId].join(":") : null;
}

function readSource(): PriceSource {
  try {
    const key = accountKey();
    if (key && localStorage.getItem(key) === "Last") return "Last";
  } catch {
    /* Storage is optional in embedded browsers. */
  }
  return "Close";
}

export function usePriceSource() {
  const [priceSource, update] = useState<PriceSource>("Close");
  useEffect(() => {
    update(readSource());
    return subscribeToAuthChanges(({ identityChanged }) => {
      if (identityChanged) update(readSource());
    });
  }, []);
  const setPriceSource = (source: PriceSource) => {
    update(source);
    try {
      const key = accountKey();
      if (key) localStorage.setItem(key, source);
    } catch {
      /* Keep the in-memory selection. */
    }
  };
  return { priceSource, setPriceSource };
}

export function PriceSelector({
  value,
  onChange,
}: {
  value: PriceSource;
  onChange: (value: PriceSource) => void;
}) {
  return (
    <ChartSegment<PriceSource>
      className="shrink-0 whitespace-nowrap"
      label="مبنای قیمت"
      value={value}
      options={[
        { value: "Close", label: "پایانی" },
        { value: "Last", label: "آخرین معامله" },
      ]}
      onChange={onChange}
    />
  );
}

export function PriceNotice({
  page,
  olderDates = [],
}: {
  page: ChartBarsPage | null;
  olderDates?: string[];
}) {
  if (page?.priceSource !== "Last") return null;
  const dates = [...olderDates, ...page.bars.flatMap((b) => b.fallbackDates ?? [])];
  if (!dates.length) return null;
  return (
    <details className="shrink-0 border-b border-hairline bg-muted/50 px-3 py-1 text-xs">
      <summary className="cursor-pointer" aria-live="polite">
        {page.lastUnavailable
          ? "آخرین معامله در این سابقه موجود نیست. نمودار با قیمت پایانی نمایش داده شده است."
          : "برای " +
            dates.length.toLocaleString("fa-IR") +
            " روز معاملاتی، قیمت پایانی جایگزین آخرین معامله شده است."}
      </summary>
      <div className="max-h-20 overflow-y-auto py-1" dir="rtl">
        {dates.join("، ").replace(/[0-9]/g, (n) => Number(n).toLocaleString("fa-IR"))}
      </div>
    </details>
  );
}
