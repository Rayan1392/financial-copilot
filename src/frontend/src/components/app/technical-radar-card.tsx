import { Radar, TriangleAlert } from "lucide-react";
import { LABEL_FA, shamsiDate, type TechnicalLabel } from "@/lib/chat/technical-overview";
import type { TechnicalRadarCard as CardData } from "@/lib/chat/technical-radar";
import { toPersianDigits } from "@/lib/format/persian";

/*
 * Feature 199 phase 1 H2: «رادار تکنیکال بازار» in chat. One tile per signal family with today's count; a tap asks the
 * family's question, which answers with its list (2 credits). An unusual day carries the server's note. Two tiles per row
 * at 360 px, nothing scrolls sideways.
 */
export function TechnicalRadarCard({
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
      aria-label="رادار تکنیکال بازار"
    >
      <header className="space-y-1">
        <div className="flex items-center gap-2 font-semibold">
          <Radar className="size-4 text-emerald" aria-hidden />
          <span>رادار تکنیکال بازار</span>
        </div>
        <div className="text-xs text-muted-foreground">
          پس از معاملات {shamsiDate(data.asOf)} · از {toPersianDigits(String(data.eligible))} نماد
          پرمعامله
        </div>
      </header>
      <div className="grid grid-cols-2 gap-2">
        {data.families.map((family) => {
          const body = (
            <>
              <span className="text-lg font-semibold">{toPersianDigits(String(family.count))}</span>
              <span className="text-xs text-muted-foreground">{family.titleFa}</span>
              {family.anomalyFa && (
                <span className="flex items-start gap-1 text-[11px] text-amber-700 dark:text-amber-300">
                  <TriangleAlert className="mt-0.5 size-3 shrink-0" aria-hidden />
                  {family.anomalyFa}
                </span>
              )}
            </>
          );
          return onAsk ? (
            <button
              key={family.code}
              type="button"
              className="flex flex-col items-start gap-0.5 rounded-xl border border-border p-2 text-start hover:bg-muted"
              onClick={() => onAsk(family.questionFa)}
            >
              {body}
            </button>
          ) : (
            <div
              key={family.code}
              className="flex flex-col items-start gap-0.5 rounded-xl border border-border p-2"
            >
              {body}
            </div>
          );
        })}
      </div>
      {data.totalIndex && <IndexLine line={data.totalIndex} asOf={data.asOf} onAsk={onAsk} />}
      <p className="text-xs text-muted-foreground">
        {data.disclaimer}{" "}
        <a href="/technical-guide" className="text-emerald underline-offset-2 hover:underline">
          روش محاسبه و محدودیت‌ها
        </a>
      </p>
    </section>
  );
}

const labelFa = (label: string | null) =>
  label && label in LABEL_FA ? LABEL_FA[label as TechnicalLabel] : "نامشخص";

/* Change "index gauges": one line on the total index; a tap opens its card (1 credit). */
function IndexLine({
  line,
  asOf,
  onAsk,
}: {
  line: NonNullable<CardData["totalIndex"]>;
  asOf: string;
  onAsk?: (question: string) => void;
}) {
  const text = (
    <>
      <span className="font-semibold">{line.nameFa}:</span> خلاصه {labelFa(line.summary)}، میانگین‌ها{" "}
      {labelFa(line.movingAverages)}، نوسان‌نماها {labelFa(line.oscillators)}
      {line.tradingDate !== asOf && ` (${shamsiDate(line.tradingDate)})`}
    </>
  );
  return onAsk ? (
    <button
      type="button"
      className="w-full rounded-xl border border-border p-2 text-start text-xs hover:bg-muted"
      onClick={() => onAsk(line.questionFa)}
    >
      {text}
    </button>
  ) : (
    <div className="rounded-xl border border-border p-2 text-xs">{text}</div>
  );
}
