import type { ReactNode } from "react";
import { ChartLineUp, Funnel, Info } from "@phosphor-icons/react";
import { FollowSymbolButton } from "@/components/app/follow-symbol-button";
import type {
  ScreenerHeadline,
  ScreenerTableModel,
  ScreenerValue,
} from "@/lib/chat/screener-table-model";
import { toPersianDigits } from "@/lib/format/persian";

/*
 * Feature 210: one shell for every screener answer table in chat (F116 sales growth, P/E-P/S scanner, F204 expression
 * screen, symbol lookups). Owner's Gate A condition: nothing scrolls sideways. Container queries choose the layout: a
 * fixed-layout table from 576 px of answer width with ≤ 2 data columns and from 768 px with 3–4, a stacked row list
 * below that. Long names truncate; values that do not fit go to a muted second line.
 */

const LAYOUT = {
  narrow: {
    table: "hidden w-full table-fixed @xl:table",
    list: "divide-y divide-hairline @xl:hidden",
  },
  wide: {
    table: "hidden w-full table-fixed @3xl:table",
    list: "divide-y divide-hairline @3xl:hidden",
  },
} as const;

export function ScreenerTable({
  model,
  rankFrom = 1,
  followedSymbols,
  showFollow = true,
  onAskSymbol,
  footer,
}: {
  model: ScreenerTableModel;
  rankFrom?: number;
  followedSymbols?: ReadonlySet<string>;
  showFollow?: boolean;
  onAskSymbol?: (symbol: string) => void;
  /** Paging controls, under the unit note. */
  footer?: ReactNode;
}) {
  const layout = model.columns.length <= 2 ? LAYOUT.narrow : LAYOUT.wide;
  const hasHeader = Boolean(model.title || model.chips.length > 0);

  return (
    <section
      dir="rtl"
      className="@container w-full min-w-0 overflow-hidden rounded-2xl border border-hairline bg-card text-sm"
      aria-label={model.title ?? "جدول نتایج"}
      data-testid="screener-table"
    >
      {hasHeader && (
        <header className="space-y-2 border-b border-hairline px-4 py-3">
          {model.title && (
            <div className="flex items-start justify-between gap-3">
              <div className="flex min-w-0 items-start gap-2">
                <span className="mt-0.5 grid size-7 shrink-0 place-items-center rounded-lg bg-emerald-soft text-emerald">
                  {model.isSalesGrowth ? (
                    <ChartLineUp weight="bold" className="size-4" aria-hidden />
                  ) : (
                    <Funnel weight="bold" className="size-4" aria-hidden />
                  )}
                </span>
                <div className="min-w-0">
                  <h3 className="font-semibold leading-6 text-foreground">{model.title}</h3>
                  {model.subtitle && (
                    <p className="text-xs text-muted-foreground">{model.subtitle}</p>
                  )}
                </div>
              </div>
              <CountBadge total={model.total} />
            </div>
          )}
          {model.chips.length > 0 && (
            <div className="flex flex-wrap items-center gap-1.5">
              {model.chips.map((chip) => (
                <span
                  key={chip.label}
                  className={`inline-flex max-w-full items-center gap-1.5 rounded-full px-2 py-0.5 text-[11px] ${
                    chip.tone === "filter"
                      ? "bg-emerald-soft text-emerald ring-1 ring-emerald/20"
                      : chip.tone === "warn"
                        ? "bg-amber-500/10 text-amber-600 dark:text-amber-400"
                        : "bg-surface-2 text-muted-foreground"
                  }`}
                  role={chip.tone === "warn" ? "status" : undefined}
                >
                  <span className="truncate">{chip.label}</span>
                  {chip.coverage && <Coverage have={chip.coverage.have} of={chip.coverage.of} />}
                </span>
              ))}
              {!model.title && <CountBadge total={model.total} />}
            </div>
          )}
        </header>
      )}

      {model.rows.length > 0 && (
        <>
          <table className={layout.table}>
            <thead>
              <tr className="text-[11px] text-muted-foreground">
                <th scope="col" className="w-10 py-2 ps-4 text-start font-normal">
                  #
                </th>
                <th scope="col" className="py-2 text-start font-normal">
                  نماد
                </th>
                {model.columns.map((column) => (
                  <th key={column.key} scope="col" className="w-28 px-3 py-2 text-end font-normal">
                    {column.label}
                  </th>
                ))}
                {model.headlineLabel && (
                  <th scope="col" className="w-28 px-3 py-2 text-end font-normal">
                    {model.headlineLabel}
                  </th>
                )}
                {showFollow && (
                  <th scope="col" className="w-12 py-2 pe-3">
                    <span className="sr-only">دیده‌بان</span>
                  </th>
                )}
              </tr>
            </thead>
            <tbody className="divide-y divide-hairline">
              {model.rows.map((row, index) => (
                <tr key={row.key} className="transition-colors hover:bg-surface/60">
                  <td className="py-2 ps-4 font-fanum text-xs text-muted-foreground">
                    {toPersianDigits(rankFrom + index)}
                  </td>
                  <td className="min-w-0 py-2">
                    <SymbolName symbol={row.symbol} company={row.company} onAsk={onAskSymbol} />
                    {row.extra && <Extra text={row.extra} wrap={model.wrapExtra} />}
                  </td>
                  {model.columns.map((column) => (
                    <td
                      key={column.key}
                      className="truncate px-3 py-2 text-end font-fanum tabular-nums"
                    >
                      <Value value={row.values[column.key]} strong={column.emphasis === "strong"} />
                    </td>
                  ))}
                  {model.headlineLabel && (
                    <td className="px-3 py-2 text-end">
                      <Headline headline={row.headline} warning={row.warning} withBar />
                    </td>
                  )}
                  {showFollow && (
                    <td className="py-2 pe-3">
                      <div className="flex justify-end">
                        <FollowSymbolButton
                          symbol={row.symbol}
                          icon
                          followed={followedSymbols?.has(row.symbol) ?? false}
                        />
                      </div>
                    </td>
                  )}
                </tr>
              ))}
            </tbody>
          </table>

          <ol className={layout.list}>
            {model.rows.map((row, index) => (
              <li key={row.key} className="flex items-center gap-3 px-4 py-2.5">
                <span className="w-5 shrink-0 font-fanum text-xs text-muted-foreground">
                  {toPersianDigits(rankFrom + index)}
                </span>
                <div className="min-w-0 flex-1">
                  <SymbolName
                    symbol={row.symbol}
                    company={row.company}
                    onAsk={onAskSymbol}
                    inline
                  />
                  <PhoneDetail model={model} values={row.values} />
                  {row.extra && <Extra text={row.extra} wrap={model.wrapExtra} />}
                </div>
                {model.headlineLabel && (
                  <div className="shrink-0">
                    <Headline headline={row.headline} warning={row.warning} />
                  </div>
                )}
                {showFollow && (
                  <FollowSymbolButton
                    symbol={row.symbol}
                    icon
                    followed={followedSymbols?.has(row.symbol) ?? false}
                  />
                )}
              </li>
            ))}
          </ol>
        </>
      )}

      {(model.notes.length > 0 || model.unitNote || footer) && (
        <footer className="space-y-2 border-t border-hairline px-4 py-2 text-[11px] text-muted-foreground">
          {model.notes.map((note) => (
            <p key={note} role="status" className="text-amber-600 dark:text-amber-400">
              {note}
            </p>
          ))}
          {model.unitNote && (
            <p className="flex items-center gap-1" data-testid="table-metadata">
              <Info className="size-3.5 shrink-0" aria-hidden />
              {model.unitNote}
            </p>
          )}
          {footer && <div>{footer}</div>}
        </footer>
      )}
    </section>
  );
}

function CountBadge({ total }: { total: number }) {
  return (
    <span className="shrink-0 rounded-full bg-surface-2 px-2.5 py-0.5 font-fanum text-xs text-muted-foreground">
      {toPersianDigits(total)} نماد
    </span>
  );
}

function SymbolName({
  symbol,
  company,
  onAsk,
  inline,
}: {
  symbol: string;
  company?: string;
  onAsk?: (symbol: string) => void;
  inline?: boolean;
}) {
  const name = onAsk ? (
    <button
      type="button"
      className="shrink-0 font-semibold text-foreground underline-offset-4 hover:text-emerald hover:underline"
      onClick={() => onAsk(symbol)}
    >
      {symbol}
    </button>
  ) : (
    <span className="shrink-0 font-semibold text-foreground">{symbol}</span>
  );
  return (
    <div className={inline ? "flex min-w-0 items-baseline gap-1.5" : "min-w-0"}>
      {name}
      {/* BUG-165: copied text reads «شاراک — پتروشیمی شازند»; the separator is not shown. */}
      {company && <span className="sr-only"> — </span>}
      {company && (
        <span
          className={`truncate text-xs text-muted-foreground ${inline ? "min-w-0" : "block"}`}
          title={company}
        >
          {company}
        </span>
      )}
    </div>
  );
}

function Extra({ text, wrap }: { text: string; wrap?: boolean }) {
  return (
    <span
      className={`mt-0.5 block text-[11px] text-muted-foreground ${wrap ? "break-words" : "truncate"}`}
      data-testid="expression-values"
      title={text}
    >
      {text}
    </span>
  );
}

function PhoneDetail({
  model,
  values,
}: {
  model: ScreenerTableModel;
  values: Record<string, ScreenerValue | undefined>;
}) {
  const parts = model.columns
    .map((column) => ({ column, value: values[column.key] }))
    .filter((part) => part.value);
  if (parts.length === 0) return null;
  return (
    <div className="mt-0.5 flex min-w-0 flex-wrap gap-x-1.5 font-fanum text-xs text-muted-foreground tabular-nums">
      {parts.map(({ column, value }, index) => (
        <span key={column.key} className="whitespace-nowrap">
          {index > 0 && <span aria-hidden>· </span>}
          {column.shortLabel ?? column.label}{" "}
          <Value value={value} strong={column.emphasis === "strong"} />
        </span>
      ))}
    </div>
  );
}

function Value({ value, strong }: { value?: ScreenerValue; strong?: boolean }) {
  if (!value) return <span className="text-muted-foreground">—</span>;
  const tone =
    value.tone === "up"
      ? "text-emerald"
      : value.tone === "down"
        ? "text-rose"
        : value.muted
          ? "text-muted-foreground"
          : strong
            ? "font-medium text-foreground"
            : "text-foreground/90";
  return (
    <span className={tone} dir={value.ltr ? "ltr" : undefined}>
      {value.text}
    </span>
  );
}

function Headline({
  headline,
  warning,
  withBar,
}: {
  headline?: ScreenerHeadline;
  warning?: string;
  withBar?: boolean;
}) {
  if (!headline) return <span className="text-xs text-muted-foreground">{warning ?? "—"}</span>;
  const up = headline.tone !== "down";
  return (
    <span className="inline-flex flex-col items-end gap-1">
      <span
        dir="ltr"
        className={`inline-flex items-center gap-0.5 whitespace-nowrap rounded-md px-1.5 py-0.5 font-fanum text-[13px] font-semibold tabular-nums ${
          up ? "bg-emerald-soft text-emerald" : "bg-rose/10 text-rose"
        }`}
      >
        <span aria-hidden>{up ? "▲" : "▼"}</span>
        <span className="sr-only">{up ? "افزایش" : "کاهش"}</span>
        {headline.text}
      </span>
      {withBar && headline.bar !== undefined && (
        <span className="block h-1 w-20 overflow-hidden rounded-full bg-surface-2" aria-hidden>
          <span
            className={`block h-full rounded-full ${up ? "bg-emerald" : "bg-rose"}`}
            style={{ width: `${Math.max(6, Math.round(headline.bar * 100))}%` }}
          />
        </span>
      )}
    </span>
  );
}

function Coverage({ have, of }: { have: number; of: number }) {
  const percent = of > 0 ? Math.round((have / of) * 100) : 0;
  return (
    <span
      className="inline-flex items-center gap-1.5"
      title="شرکت‌هایی که گزارش این ماه و ماه مبنا را داده‌اند"
    >
      <span className="h-1.5 w-10 overflow-hidden rounded-full bg-hairline" aria-hidden>
        <span className="block h-full bg-muted-foreground/60" style={{ width: `${percent}%` }} />
      </span>
      <span className="font-fanum">
        {toPersianDigits(have)} از {toPersianDigits(of)}
      </span>
    </span>
  );
}
