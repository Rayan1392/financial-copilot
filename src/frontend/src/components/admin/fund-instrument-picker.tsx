import { useEffect, useId, useState } from "react";
import {
  fundPortfolioAdminApi,
  type FundInstrumentRef,
  type FundInstrumentSearchKind,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";

type Props = {
  kind: FundInstrumentSearchKind;
  value: FundInstrumentRef | null;
  onChange: (value: FundInstrumentRef | null) => void;
  placeholder?: string;
  initialQuery?: string;
};

/** Feature 179: search the market catalog for a fund («fund», ISIN IRT…) or a held security («security»). */
export function FundInstrumentPicker({
  kind,
  value,
  onChange,
  placeholder,
  initialQuery = "",
}: Props) {
  const [query, setQuery] = useState(initialQuery);
  const [results, setResults] = useState<FundInstrumentRef[]>([]);
  const [open, setOpen] = useState(false);
  const [failed, setFailed] = useState(false);
  const listId = useId();

  useEffect(() => {
    if (value || query.trim().length < 2) {
      setResults([]);
      return;
    }
    let cancelled = false;
    const timer = window.setTimeout(() => {
      fundPortfolioAdminApi
        .searchInstruments(query.trim(), kind, 8)
        .then((items) => {
          if (!cancelled) {
            setResults(items);
            setFailed(false);
          }
        })
        .catch(() => {
          if (!cancelled) setFailed(true);
        });
    }, 250);
    return () => {
      cancelled = true;
      window.clearTimeout(timer);
    };
  }, [query, kind, value]);

  if (value) {
    return (
      <span className="inline-flex items-center gap-2 rounded-lg border border-emerald/40 bg-emerald/10 px-2 py-1 text-xs">
        <strong>{value.symbol}</strong>
        <span className="text-muted-foreground truncate max-w-[14rem]">{value.name}</span>
        <button
          type="button"
          onClick={() => {
            onChange(null);
            setQuery("");
          }}
          className="text-muted-foreground hover:text-foreground"
          aria-label="حذف نماد انتخاب‌شده"
        >
          ×
        </button>
      </span>
    );
  }

  return (
    <div className="relative">
      <input
        value={query}
        onChange={(event) => {
          setQuery(event.target.value);
          setOpen(true);
        }}
        onFocus={() => setOpen(true)}
        onBlur={() => window.setTimeout(() => setOpen(false), 150)}
        placeholder={placeholder ?? (kind === "fund" ? "جست‌وجوی نماد صندوق" : "جست‌وجوی نماد")}
        aria-controls={listId}
        aria-autocomplete="list"
        className="w-full min-w-[11rem] rounded-lg border border-border bg-background px-2 py-1 text-xs"
      />
      {open && (results.length > 0 || failed) && (
        <ul
          id={listId}
          role="listbox"
          className="absolute z-20 mt-1 max-h-56 w-72 overflow-auto rounded-lg border border-border bg-popover p-1 shadow-lg"
        >
          {failed && <li className="px-2 py-1 text-xs text-destructive">جست‌وجو انجام نشد.</li>}
          {results.map((item) => (
            <li key={item.tradingInstrumentId}>
              <button
                type="button"
                role="option"
                aria-selected={false}
                onMouseDown={(event) => event.preventDefault()}
                onClick={() => {
                  onChange(item);
                  setOpen(false);
                }}
                className="flex w-full items-center justify-between gap-3 rounded px-2 py-1.5 text-right text-xs hover:bg-muted"
              >
                <strong>{item.symbol}</strong>
                <span className="truncate text-muted-foreground">{item.name}</span>
              </button>
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
