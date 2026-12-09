import { useMemo, useState } from "react";
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from "recharts";
import { Loading, Message } from "@/components/admin/admin-ui";
import {
  helpReviewApi,
  helpReviewResults,
  type HelpReviewResult,
  type HelpReviewSummary,
} from "@/integrations/financial-copilot/help-assistant-review-client";
import { formatDisclosureDateOnly } from "@/lib/format/disclosure";
import { toPersianDigits } from "@/lib/format/persian";
import { Chip, EmptyState } from "./help-review-badges";
import {
  formatCount,
  formatSeconds,
  formatShare,
  channelLabels,
  formatTokens,
  lastDaysUtc,
  rangeChoices,
  resultColors,
  resultLabels,
} from "./help-review-format";
import { useHelpReviewLoad } from "./use-help-review-load";
import { dailyRows } from "./help-review-model";

export function HelpReviewOverview() {
  const [days, setDays] = useState<number>(7);
  const range = useMemo(() => lastDaysUtc(days), [days]);
  const { data, loading, error } = useHelpReviewLoad(
    (signal) => helpReviewApi.summary(range.fromUtc, range.toUtc, signal),
    [range.fromUtc, range.toUtc],
  );

  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center gap-1.5" role="group" aria-label="بازهٔ زمانی">
        {rangeChoices.map((choice) => (
          <Chip
            key={choice.days}
            active={days === choice.days}
            onClick={() => setDays(choice.days)}
          >
            {choice.label}
          </Chip>
        ))}
      </div>
      <Message error={error} />
      <Loading active={loading && !data} />
      {data && data.questions === 0 && (
        <EmptyState>در این بازه پرسشی از دستیار راهنما ثبت نشده است.</EmptyState>
      )}
      {data && data.questions > 0 && (
        <div className={`space-y-3 ${loading ? "opacity-60" : ""}`}>
          <Kpis summary={data} />
          <div className="grid gap-3 xl:grid-cols-[minmax(0,1.6fr)_minmax(0,1fr)]">
            <Card title="پرسش‌ها در هر روز، به تفکیک نتیجه">
              <DailyChart summary={data} from={range.from} to={range.to} />
            </Card>
            <Card title="صفحه‌هایی که بیشتر به آن‌ها ارجاع شد">
              <Bars
                rows={data.pages.map((page) => ({
                  label: page.label ?? page.key,
                  count: page.count,
                }))}
              />
            </Card>
          </div>
          <div className="grid gap-3 lg:grid-cols-2">
            <Card title="نتیجه‌ها">
              <List
                rows={data.results.map((row) => ({
                  label: resultLabels[row.key as HelpReviewResult] ?? row.key,
                  value: formatCount(row.count),
                  color: resultColors[row.key as HelpReviewResult],
                }))}
              />
            </Card>
            <Card title="مدل‌ها">
              <List
                rows={[
                  ...data.models.map((model) => ({
                    label: model.key,
                    value: formatCount(model.count),
                    ltr: true,
                  })),
                  { label: "پاسخ با مدل جایگزین (fallback)", value: formatCount(data.fallbacks) },
                  {
                    label: "پرسش‌هایی که دوباره فرستاده شد (مثل ۴۰۳ منطقه)",
                    value: formatCount(data.retried),
                  },
                ]}
              />
            </Card>
            {(data.channels?.length ?? 0) > 0 && (
              <Card title="کانال‌ها (پرسش · توکن)">
                <List
                  rows={(data.channels ?? []).map((channel) => ({
                    label: channelLabels[channel.channel] ?? channel.channel,
                    value: `${formatCount(channel.questions)} · ${formatCount(
                      channel.inputTokens + channel.outputTokens,
                    )}`,
                  }))}
                />
              </Card>
            )}
          </div>
        </div>
      )}
    </div>
  );
}

function Kpis({ summary }: { summary: HelpReviewSummary }) {
  const rated = summary.up + summary.down;
  const change =
    summary.previousPeriodQuestions > 0
      ? Math.round(
          ((summary.questions - summary.previousPeriodQuestions) /
            summary.previousPeriodQuestions) *
            100,
        )
      : null;
  const cards = [
    {
      label: "پرسش‌ها",
      value: formatCount(summary.questions),
      note:
        change === null
          ? ""
          : `${change > 0 ? "+" : ""}${toPersianDigits(change)}٪ نسبت به دورهٔ قبل`,
    },
    { label: "کاربران", value: formatCount(summary.users), note: "" },
    {
      label: "پاسخ داده‌شده",
      value: formatShare(summary.answered, summary.questions),
      note: `${formatCount(summary.answered)} پرسش`,
    },
    {
      label: "رضایت (👍)",
      value: formatShare(summary.up, rated),
      note: rated ? `${formatCount(summary.up)} از ${formatCount(rated)} بازخورد` : "بازخوردی نیست",
    },
    {
      label: "زمان پاسخ میانه",
      value: formatSeconds(summary.medianLatencyMilliseconds),
      note: `p95: ${formatSeconds(summary.p95LatencyMilliseconds)}`,
    },
    {
      label: "توکن مصرفی",
      value: formatTokens(summary.inputTokens + summary.outputTokens),
      note: `کش: ${formatTokens(summary.cachedInputTokens)}`,
    },
  ];
  return (
    <div className="grid grid-cols-2 gap-2.5 sm:grid-cols-3 xl:grid-cols-6">
      {cards.map((card) => (
        <div key={card.label} className="rounded-xl border border-slate-200 bg-white p-3">
          <p className="text-xs text-slate-500">{card.label}</p>
          <p className="mt-1 text-xl font-bold text-slate-900">{card.value}</p>
          <p className="mt-0.5 min-h-4 text-[11px] text-slate-500">{card.note}</p>
        </div>
      ))}
    </div>
  );
}

function DailyChart({
  summary,
  from,
  to,
}: {
  summary: HelpReviewSummary;
  from: string;
  to: string;
}) {
  const rows = dailyRows(summary, from, to);
  const present = helpReviewResults.filter((result) =>
    summary.daily.some((day) => day.result === result),
  );
  return (
    <div>
      <div className="h-[220px]" dir="ltr">
        <ResponsiveContainer width="100%" height="100%">
          <BarChart data={rows} margin={{ top: 4, right: 4, bottom: 0, left: -18 }}>
            <CartesianGrid vertical={false} stroke="#f1f5f9" />
            <XAxis
              dataKey="day"
              reversed
              tickLine={false}
              axisLine={false}
              tick={{ fontSize: 11, fill: "#64748b" }}
              tickFormatter={(day: string) => formatDisclosureDateOnly(day).replace(/\s*\S+$/, "")}
              minTickGap={8}
            />
            <YAxis
              orientation="right"
              allowDecimals={false}
              tickLine={false}
              axisLine={false}
              tick={{ fontSize: 11, fill: "#64748b" }}
              tickFormatter={(value: number) => toPersianDigits(value)}
            />
            <Tooltip
              cursor={{ fill: "#f8fafc" }}
              labelFormatter={(day: string) => formatDisclosureDateOnly(day)}
              formatter={(value: number, name: string) => [
                toPersianDigits(value),
                resultLabels[name as HelpReviewResult],
              ]}
              contentStyle={{ direction: "rtl", borderRadius: 10, fontSize: 12 }}
            />
            {present.map((result, index) => (
              <Bar
                key={result}
                dataKey={result}
                stackId="results"
                fill={resultColors[result]}
                radius={index === present.length - 1 ? [4, 4, 0, 0] : 0}
                maxBarSize={44}
              />
            ))}
          </BarChart>
        </ResponsiveContainer>
      </div>
      <div className="mt-2 flex flex-wrap gap-x-3 gap-y-1 text-[11px] text-slate-500">
        {present.map((result) => (
          <span key={result} className="inline-flex items-center gap-1">
            <span className="size-2.5 rounded-sm" style={{ background: resultColors[result] }} />
            {resultLabels[result]}
          </span>
        ))}
      </div>
    </div>
  );
}

function Card({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <section className="min-w-0 rounded-2xl border border-slate-200 bg-white p-4">
      <h3 className="mb-3 text-sm font-semibold text-slate-800">{title}</h3>
      {children}
    </section>
  );
}

function Bars({ rows }: { rows: { label: string; count: number }[] }) {
  if (rows.length === 0)
    return <p className="text-xs text-slate-400">هنوز صفحه‌ای ارجاع نشده است.</p>;
  const max = Math.max(...rows.map((row) => row.count));
  return (
    <ul className="space-y-2.5">
      {rows.map((row) => (
        <li key={row.label}>
          <div className="flex justify-between gap-2 text-sm">
            <span className="truncate">{row.label}</span>
            <span className="text-slate-500">{formatCount(row.count)}</span>
          </div>
          <div className="mt-1 h-1.5 rounded-full bg-slate-100">
            <div
              className="h-1.5 rounded-full bg-emerald-500"
              style={{ width: `${(row.count / max) * 100}%` }}
            />
          </div>
        </li>
      ))}
    </ul>
  );
}

function List({
  rows,
}: {
  rows: { label: string; value: string; color?: string; ltr?: boolean }[];
}) {
  return (
    <ul className="divide-y divide-slate-100 text-sm">
      {rows.map((row) => (
        <li key={row.label} className="flex items-center justify-between gap-2 py-2">
          <span className="inline-flex min-w-0 items-center gap-2">
            {row.color && (
              <span className="size-2.5 shrink-0 rounded-sm" style={{ background: row.color }} />
            )}
            <span className="truncate" dir={row.ltr ? "ltr" : undefined}>
              {row.label}
            </span>
          </span>
          <span className="text-slate-600">{row.value}</span>
        </li>
      ))}
    </ul>
  );
}
