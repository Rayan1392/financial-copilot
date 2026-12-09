import { useEffect, useRef, useState } from "react";
import { ChevronLeft, ChevronRight, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import { Loading, Message, Panel } from "@/components/admin/admin-ui";
import { showError } from "@/components/admin/admin-errors";
import { formatTehranDateTime } from "@/components/admin/ai-conversation-log-format";
import { opsTabsList, opsTabsTrigger } from "@/components/admin/data-ops-ui";
import {
  SEMANTIC_INTENT_ENTRIES,
  SEMANTIC_INTENT_OUTCOMES,
  SEMANTIC_INTENT_PATHS,
  semanticIntentTotals,
} from "@/components/admin/semantic-intent-format";
import {
  adminApi,
  type AdminSemanticIntentSummary,
  type AdminSemanticIntentTurnsPage,
} from "@/integrations/financial-copilot/admin-client";
import { toPersianNumerals } from "@/lib/format/persian";

/*
 * Feature 196 task 10.1 (design §11, C5, C7): «درک پرسش اختیار» — the option question layer per day, split by entry
 * (detector / handover / follow-up) and single vs chunked model reads, and its recent turns. Codes and numbers only;
 * the question text lives in «تاریخچه پرسش و پاسخ کاربران» (filter «درک پرسش اختیار» there).
 */

const RANGES = [7, 14, 30, 90] as const;
const PAGE_SIZE = 50;

const n = (value: number | null | undefined, digits = 0) =>
  value === null || value === undefined
    ? "—"
    : toPersianNumerals(
        value.toLocaleString("en-US", { maximumFractionDigits: digits, minimumFractionDigits: 0 }),
      );
const usd = (value: number | null | undefined) =>
  value === null || value === undefined ? "—" : `$${n(value, 4)}`;
const pct = (part: number, whole: number) => (whole > 0 ? `${n((part / whole) * 100, 1)}٪` : "—");

function isoDay(date: Date) {
  return date.toISOString().slice(0, 10);
}

export function SemanticIntentPanel() {
  return (
    <Panel title="درک پرسش اختیار">
      <Tabs defaultValue="summary" dir="rtl">
        <TabsList className={opsTabsList}>
          <TabsTrigger value="summary" className={opsTabsTrigger}>
            خلاصهٔ روزانه
          </TabsTrigger>
          <TabsTrigger value="turns" className={opsTabsTrigger}>
            نوبت‌ها
          </TabsTrigger>
        </TabsList>
        <TabsContent value="summary" className="mt-4">
          <SummaryTab />
        </TabsContent>
        <TabsContent value="turns" className="mt-4">
          <TurnsTab />
        </TabsContent>
      </Tabs>
    </Panel>
  );
}

function FilterSelect({
  label,
  value,
  onChange,
  options,
}: {
  label: string;
  value: string;
  onChange: (value: string) => void;
  options: Record<string, string>;
}) {
  return (
    <label className="space-y-1 text-xs text-muted-foreground">
      <span className="block">{label}</span>
      <select
        aria-label={label}
        className="h-9 w-full rounded-xl border border-slate-200 bg-white px-2 text-sm text-slate-900"
        value={value}
        onChange={(event) => onChange(event.target.value)}
      >
        <option value="">همه</option>
        {Object.entries(options).map(([code, text]) => (
          <option key={code} value={code}>
            {text}
          </option>
        ))}
      </select>
    </label>
  );
}

const SHADOW_OPTIONS = { live: "اثرگذار بر پاسخ", shadow: "سایه" };
const shadowValue = (value: string) =>
  value === "shadow" ? true : value === "live" ? false : undefined;

function SummaryTab() {
  const [days, setDays] = useState<(typeof RANGES)[number]>(14);
  const [entry, setEntry] = useState("");
  const [shadow, setShadow] = useState("");
  const [refresh, setRefresh] = useState(0);
  const [data, setData] = useState<AdminSemanticIntentSummary | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const requestId = useRef(0);

  useEffect(() => {
    const id = ++requestId.current;
    const controller = new AbortController();
    const to = new Date();
    const from = new Date(to.getTime() - (days - 1) * 86_400_000);
    setLoading(true);
    setError(null);
    adminApi
      .semanticIntentSummary(
        {
          fromDay: isoDay(from),
          toDay: isoDay(to),
          entry: entry || undefined,
          shadow: shadowValue(shadow),
        },
        controller.signal,
      )
      .then((next) => id === requestId.current && setData(next))
      .catch(
        (reason: unknown) =>
          id === requestId.current && !controller.signal.aborted && setError(showError(reason)),
      )
      .finally(() => id === requestId.current && setLoading(false));
    return () => controller.abort();
  }, [days, entry, shadow, refresh]);

  const totals = semanticIntentTotals(data?.days ?? []);
  return (
    <div className="space-y-4" data-testid="semantic-intent-summary">
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-[repeat(3,minmax(0,1fr))_auto]">
        <label className="space-y-1 text-xs text-muted-foreground">
          <span className="block">بازه</span>
          <select
            aria-label="بازه"
            className="h-9 w-full rounded-xl border border-slate-200 bg-white px-2 text-sm text-slate-900"
            value={days}
            onChange={(event) => setDays(Number(event.target.value) as (typeof RANGES)[number])}
          >
            {RANGES.map((range) => (
              <option key={range} value={range}>
                {n(range)} روز اخیر
              </option>
            ))}
          </select>
        </label>
        <FilterSelect
          label="ورودی"
          value={entry}
          onChange={setEntry}
          options={SEMANTIC_INTENT_ENTRIES}
        />
        <FilterSelect label="اثر" value={shadow} onChange={setShadow} options={SHADOW_OPTIONS} />
        <div className="flex items-end">
          <Button
            type="button"
            variant="outline"
            size="sm"
            onClick={() => setRefresh((value) => value + 1)}
          >
            <RefreshCw className="size-4" aria-hidden /> تازه‌سازی
          </Button>
        </div>
      </div>
      {data && (
        <p className="text-xs text-slate-500">
          حالت فعلی لایه: <bdi dir="ltr">{data.mode}</bdi>
          {data.mode === "Canary" && ` (${n(data.canaryPercent)}٪ کاربران)`} · روزها به وقت UTC
        </p>
      )}
      <Message error={error} />
      <Loading active={loading} />
      {data && (
        <div className="grid gap-2 sm:grid-cols-3 lg:grid-cols-6">
          {[
            ["نوبت‌ها", n(totals.turns)],
            ["فراخوانی مدل", n(totals.llmCalls)],
            ["خطای فراخوانی", pct(totals.failedCalls, totals.llmCalls)],
            ["بازگشت به قطعی", pct(totals.fallbacks, totals.turns)],
            ["چندتکه", pct(totals.chunkedTurns, totals.turns)],
            ["هزینهٔ برآوردی", usd(totals.costUsd)],
          ].map(([label, value]) => (
            <div key={label} className="rounded-xl border border-slate-200 p-3">
              <p className="text-[11px] text-slate-500">{label}</p>
              <p className="mt-1 text-sm font-semibold tabular-nums">{value}</p>
            </div>
          ))}
        </div>
      )}
      {data && data.days.length === 0 && !loading && (
        <p className="text-sm text-slate-500">در این بازه نوبتی ثبت نشده است.</p>
      )}
      {data && data.days.length > 0 && (
        <div className="max-w-full overflow-x-auto">
          <Table className="admin-table text-xs">
            <TableHeader>
              <TableRow>
                <TableHead>روز</TableHead>
                <TableHead>ورودی</TableHead>
                <TableHead>خوانش</TableHead>
                <TableHead>نوبت</TableHead>
                <TableHead>فراخوانی مدل</TableHead>
                <TableHead>p50 / p95 (ms)</TableHead>
                <TableHead>خطا</TableHead>
                <TableHead>بازگشت</TableHead>
                <TableHead>توکن ورودی / خروجی</TableHead>
                <TableHead>هزینه</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.days.map((row) => (
                <TableRow
                  key={`${row.day}-${row.entry}-${row.chunked}-${row.shadow}`}
                  data-testid="semantic-intent-day"
                >
                  <TableCell dir="ltr" className="text-start tabular-nums">
                    {row.day}
                  </TableCell>
                  <TableCell>
                    {SEMANTIC_INTENT_ENTRIES[row.entry] ?? row.entry}
                    {row.shadow && <span className="ms-1 text-slate-500">(سایه)</span>}
                  </TableCell>
                  <TableCell>{row.chunked ? "چندتکه" : "یک‌جا"}</TableCell>
                  <TableCell className="tabular-nums">
                    {n(row.turns)}
                    {row.fastPaths > 0 && (
                      <span className="text-slate-500"> ({n(row.fastPaths)} سریع)</span>
                    )}
                  </TableCell>
                  <TableCell className="tabular-nums">{n(row.llmCalls)}</TableCell>
                  <TableCell className="tabular-nums">
                    {n(row.latencyP50Milliseconds)} / {n(row.latencyP95Milliseconds)}
                  </TableCell>
                  <TableCell className="tabular-nums">
                    {pct(row.failedCalls, row.llmCalls)}
                  </TableCell>
                  <TableCell className="tabular-nums">{pct(row.fallbacks, row.turns)}</TableCell>
                  <TableCell className="tabular-nums">
                    {n(row.inputTokens)} / {n(row.outputTokens)}
                  </TableCell>
                  <TableCell className="tabular-nums">
                    {usd(row.costUsd)}
                    {row.turnsWithoutCost > 0 && (
                      <span className="block text-[10px] text-amber-700">
                        {n(row.turnsWithoutCost)} نوبت بی‌قیمت
                      </span>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
    </div>
  );
}

function TurnsTab() {
  const [entry, setEntry] = useState("");
  const [path, setPath] = useState("");
  const [outcome, setOutcome] = useState("");
  const [fallback, setFallback] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<AdminSemanticIntentTurnsPage | null>(null);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const requestId = useRef(0);

  useEffect(() => {
    const id = ++requestId.current;
    const controller = new AbortController();
    setLoading(true);
    setError(null);
    adminApi
      .semanticIntentTurns(
        {
          page,
          pageSize: PAGE_SIZE,
          entry: entry || undefined,
          path: path || undefined,
          outcome: outcome || undefined,
          fallback: fallback === "yes" ? true : fallback === "no" ? false : undefined,
        },
        controller.signal,
      )
      .then((next) => id === requestId.current && setData(next))
      .catch(
        (reason: unknown) =>
          id === requestId.current && !controller.signal.aborted && setError(showError(reason)),
      )
      .finally(() => id === requestId.current && setLoading(false));
    return () => controller.abort();
  }, [entry, path, outcome, fallback, page]);

  const filter = (set: (value: string) => void) => (value: string) => {
    set(value);
    setPage(1);
  };
  const pages = data ? Math.max(1, Math.ceil(data.totalCount / data.pageSize)) : 1;

  return (
    <div className="space-y-4" data-testid="semantic-intent-turns">
      <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
        <FilterSelect
          label="ورودی"
          value={entry}
          onChange={filter(setEntry)}
          options={SEMANTIC_INTENT_ENTRIES}
        />
        <FilterSelect
          label="مسیر خوانش"
          value={path}
          onChange={filter(setPath)}
          options={SEMANTIC_INTENT_PATHS}
        />
        <FilterSelect
          label="نتیجه"
          value={outcome}
          onChange={filter(setOutcome)}
          options={SEMANTIC_INTENT_OUTCOMES}
        />
        <FilterSelect
          label="بازگشت به قطعی"
          value={fallback}
          onChange={filter(setFallback)}
          options={{ yes: "دارد", no: "ندارد" }}
        />
      </div>
      <Message error={error} />
      <Loading active={loading} />
      {data && data.items.length === 0 && !loading && (
        <p className="text-sm text-slate-500">نوبتی با این فیلترها نیست.</p>
      )}
      {data && data.items.length > 0 && (
        <div className="max-w-full overflow-x-auto">
          <Table className="admin-table text-xs">
            <TableHeader>
              <TableRow>
                <TableHead>زمان</TableHead>
                <TableHead>ورودی</TableHead>
                <TableHead>نتیجه / مسیر</TableHead>
                <TableHead>قصد اصلی</TableHead>
                <TableHead>مدل (تکه)</TableHead>
                <TableHead>تأخیر</TableHead>
                <TableHead>هزینه</TableHead>
                <TableHead>بازگشت</TableHead>
                <TableHead>شناسهٔ پیگیری</TableHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.items.map((turn) => (
                <TableRow key={turn.id} data-testid="semantic-intent-turn">
                  <TableCell>{formatTehranDateTime(turn.turnStartedAt)}</TableCell>
                  <TableCell>
                    {SEMANTIC_INTENT_ENTRIES[turn.entry] ?? turn.entry}
                    {turn.shadow && <span className="ms-1 text-slate-500">(سایه)</span>}
                  </TableCell>
                  <TableCell>
                    {SEMANTIC_INTENT_OUTCOMES[turn.outcome] ?? turn.outcome}
                    <span className="block text-slate-500">
                      {SEMANTIC_INTENT_PATHS[turn.path] ?? turn.path}
                    </span>
                  </TableCell>
                  <TableCell dir="ltr" className="text-start">
                    {turn.primaryIntent ?? "—"}
                    {turn.intentsAsked > 1 && (
                      <span className="block text-slate-500">
                        {turn.intentsExecuted}/{turn.intentsAsked} run
                      </span>
                    )}
                  </TableCell>
                  <TableCell className="tabular-nums">
                    {n(turn.llmCalls)} ({n(turn.chunks)})
                    {turn.failedCalls > 0 && (
                      <span className="block text-rose-700">{n(turn.failedCalls)} خطا</span>
                    )}
                  </TableCell>
                  <TableCell className="tabular-nums">{n(turn.latencyMilliseconds)} ms</TableCell>
                  <TableCell className="tabular-nums">{usd(turn.estimatedCostUsd)}</TableCell>
                  <TableCell dir="ltr" className="text-start">
                    {turn.fallbackReason ?? "—"}
                  </TableCell>
                  <TableCell
                    dir="ltr"
                    className="max-w-40 truncate text-start font-mono text-[10px]"
                  >
                    <bdi title={turn.correlationId}>{turn.correlationId}</bdi>
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
      )}
      {data && data.totalCount > data.pageSize && (
        <div className="flex items-center justify-between text-xs text-slate-500">
          <span>
            صفحهٔ {n(page)} از {n(pages)} ({n(data.totalCount)} نوبت)
          </span>
          <div className="flex gap-2">
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={page <= 1}
              onClick={() => setPage(page - 1)}
            >
              <ChevronRight className="size-4" aria-hidden /> قبلی
            </Button>
            <Button
              type="button"
              variant="outline"
              size="sm"
              disabled={page >= pages}
              onClick={() => setPage(page + 1)}
            >
              بعدی <ChevronLeft className="size-4" aria-hidden />
            </Button>
          </div>
        </div>
      )}
    </div>
  );
}
