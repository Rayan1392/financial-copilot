import { ListFilter } from "lucide-react";
import { LABEL_FA, shamsiDate } from "@/lib/chat/technical-overview";
import type { TechnicalScreenCard as CardData } from "@/lib/chat/technical-screen";
import { toPersianDigits } from "@/lib/format/persian";

/*
 * Feature 199 phase 1 G2: the technical screen list in chat. Header with the screen date and the conditions, one row per
 * symbol (summary label chip and the explain-why line of each condition; a tap asks for the symbol's technical
 * overview), the count of thinly traded symbols left out, the disclaimer and the guide link. Nothing scrolls sideways at
 * 360 px.
 */

const LABEL_TONE: Record<string, string> = {
  StrongPositive: "bg-emerald-600/15 text-emerald-700 dark:text-emerald-300",
  Positive: "bg-emerald-500/10 text-emerald-700 dark:text-emerald-300",
  Neutral: "bg-slate-500/10 text-slate-600 dark:text-slate-300",
  Negative: "bg-rose-500/10 text-rose-700 dark:text-rose-300",
  StrongNegative: "bg-rose-600/15 text-rose-700 dark:text-rose-300",
};

export function TechnicalScreenCard({
  data,
  onAsk,
}: {
  data: CardData;
  onAsk?: (question: string) => void;
}) {
  return (
    <section
      dir="rtl"
      className="w-full max-w-xl space-y-3 rounded-2xl border border-border bg-card p-3 text-sm"
      aria-label={data.titleFa}
    >
      <header className="space-y-1">
        <div className="flex items-center gap-2 font-semibold">
          <ListFilter className="size-4 text-emerald" aria-hidden />
          <span>{data.titleFa}</span>
        </div>
        <div className="text-xs text-muted-foreground">
          پس از معاملات {shamsiDate(data.asOf)} · {toPersianDigits(String(data.total))} نماد
        </div>
        {data.fundamentalConditions.length > 0 && (
          <div
            className="flex flex-wrap items-center gap-1"
            data-testid="technical-screen-fundamental"
          >
            {data.conditions.length > 0 && (
              <span className="text-xs text-muted-foreground">بنیادی:</span>
            )}
            {data.fundamentalConditions.map((condition) => (
              <span key={condition} className="rounded-full bg-emerald/10 px-2 py-0.5 text-xs">
                {condition}
              </span>
            ))}
          </div>
        )}
        {data.conditions.length > 0 && (
          <div className="flex flex-wrap items-center gap-1">
            {data.fundamentalConditions.length > 0 && (
              <span className="text-xs text-muted-foreground">تکنیکال:</span>
            )}
            {data.conditions.map((condition) => (
              <span key={condition} className="rounded-full bg-muted px-2 py-0.5 text-xs">
                {condition}
              </span>
            ))}
          </div>
        )}
      </header>

      {data.rows.length === 0 ? (
        <p className="text-muted-foreground">هیچ نمادی همهٔ شرط‌ها را ندارد.</p>
      ) : (
        <ol className="divide-y divide-border">
          {data.rows.map((row, index) => (
            <li key={`${row.symbol}-${index}`} className="py-2">
              <div className="flex items-center justify-between gap-2">
                <div className="min-w-0">
                  <span className="me-1 text-xs text-muted-foreground">
                    {toPersianDigits(String(index + 1))}.
                  </span>
                  {onAsk ? (
                    <button
                      type="button"
                      className="font-semibold text-emerald underline-offset-2 hover:underline"
                      onClick={() => onAsk(`وضعیت تکنیکال ${row.symbol}`)}
                    >
                      {row.symbol}
                    </button>
                  ) : (
                    <span className="font-semibold">{row.symbol}</span>
                  )}
                  <span className="ms-1 truncate text-xs text-muted-foreground">{row.name}</span>
                </div>
                {row.summaryLabel && (
                  <span
                    className={`shrink-0 rounded-full px-2 py-0.5 text-xs ${LABEL_TONE[row.summaryLabel] ?? ""}`}
                  >
                    خلاصه: {LABEL_FA[row.summaryLabel]}
                  </span>
                )}
              </div>
              <ul className="mt-1 space-y-0.5 text-xs text-muted-foreground">
                {row.explanations.map((reason) => (
                  <li key={reason}>• {reason}</li>
                ))}
              </ul>
            </li>
          ))}
        </ol>
      )}

      {data.total > data.rows.length && (
        <p className="text-xs text-muted-foreground">
          {toPersianDigits(String(data.rows.length))} نماد اول از{" "}
          {toPersianDigits(String(data.total))} نماد نشان داده شده است.
        </p>
      )}
      {data.ineligible > 0 && (
        <p className="text-xs text-muted-foreground">
          {toPersianDigits(String(data.ineligible))} نماد کم‌معامله یا متوقف هم شرط‌ها را داشتند و
          کنار گذاشته شدند.
        </p>
      )}
      <p className="text-xs text-muted-foreground">
        {data.disclaimer}{" "}
        <a href="/technical-guide" className="text-emerald underline-offset-2 hover:underline">
          روش محاسبه و محدودیت‌ها
        </a>
      </p>
    </section>
  );
}
