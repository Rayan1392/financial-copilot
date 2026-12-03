import { useCallback, useEffect, useState } from "react";
import { Database, RadioTower, RefreshCw, RotateCcw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type AdminStockMarketSyncStateResponse,
  getStockMarketSyncState,
  runStockMarketSync,
} from "@/integrations/financial-copilot/data-admin-client";
import { faNumber, type OpsTone } from "./data-ops-labels";
import {
  ActionButton,
  DateTimeText,
  LoadingBlocks,
  Notice,
  OpsHead,
  PageHeader,
  SectionCard,
  ToneBadge,
  opsCell,
} from "./data-ops-ui";

// Change 055 data-operations-redesign: the transitional StockMarketDB bridge, in Persian. Calls are unchanged.

const DATASETS = [
  "Instruments",
  "IntradayTrades",
  "DailyTrades",
  "IntradayIndices",
  "HistoricalDailyIndices",
] as const;

const datasetLabels: Record<(typeof DATASETS)[number], string> = {
  Instruments: "فهرست نمادها",
  IntradayTrades: "معاملات حین بازار",
  DailyTrades: "معاملات روزانه",
  IntradayIndices: "شاخص‌های حین بازار",
  HistoricalDailyIndices: "سابقهٔ روزانهٔ شاخص‌ها",
};

function freshness(iso: string | null): { label: React.ReactNode; tone: OpsTone } {
  if (!iso) return { label: "هرگز همگام نشده", tone: "danger" };
  const ageMin = (Date.now() - new Date(iso).getTime()) / 60_000;
  if (ageMin < 5) return { label: "تازه", tone: "success" };
  if (ageMin < 30) return { label: `${faNumber(Math.round(ageMin))} دقیقه پیش`, tone: "warning" };
  return { label: <DateTimeText value={iso} />, tone: "neutral" };
}

export function StockMarketDbPage() {
  const [states, setStates] = useState<AdminStockMarketSyncStateResponse[]>([]);
  const [loading, setLoading] = useState(true);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [lastMsg, setLastMsg] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  const reload = useCallback(async () => {
    setLoading(true);
    setError(null);
    try {
      setStates(await getStockMarketSyncState());
    } catch (e) {
      setError(e instanceof Error ? e.message : "وضعیت StockMarketDB خوانده نشد.");
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    reload();
  }, [reload]);

  async function doSync(dataset: (typeof DATASETS)[number], fullReload: boolean) {
    const key = `${dataset}-${fullReload}`;
    setBusy(key);
    setActionError(null);
    setLastMsg(null);
    try {
      const result = await runStockMarketSync(dataset, fullReload);
      setLastMsg(
        `${datasetLabels[dataset]}: ${faNumber(result.rowsRead)} ردیف خوانده و ${faNumber(result.rowsPersisted)} ردیف ذخیره شد.`,
      );
      await reload();
    } catch (e) {
      setActionError(e instanceof Error ? e.message : "همگام‌سازی ناموفق بود.");
    } finally {
      setBusy(null);
    }
  }

  if (loading) return <LoadingBlocks />;

  const stateByDataset = new Map(states.map((s) => [s.dataset, s]));
  const firstWithProv = states.find((s) => s.logicalVendor);

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={Database}
        title="پل StockMarketDB"
        description="داده‌های معاملات بورس تهران (TSETMC) از راه پایگاه SQL Server فقط‌خواندنی StockMarketDB."
        actions={
          <Button
            type="button"
            variant="outline"
            size="sm"
            className="h-9 rounded-lg border-slate-200 bg-white"
            onClick={reload}
            disabled={loading}
          >
            <RefreshCw aria-hidden="true" className="size-4" />
            بازخوانی
          </Button>
        }
      />

      <Notice tone="warning">
        <p className="font-semibold">منبع موقت</p>
        <p className="mt-1">
          StockMarketDB پلی موقت است که سرویس جداگانه‌ای آن را از رابط TSETMC پر می‌کند. پس از آماده
          شدن رابط مستقیم TSETMC (فاز ۲ مشخصهٔ ۰۵۴) این منبع کنار می‌رود؛ آن را زیرساخت دائمی
          ندانید.
        </p>
        {firstWithProv && (
          <p className="mt-2 text-xs" title="Provenance">
            منشأ داده: ارائه‌دهنده <bdi className="font-mono">{firstWithProv.logicalVendor}</bdi> ·
            منبع <bdi className="font-mono">{firstWithProv.physicalSource}</bdi> · حالت{" "}
            <bdi className="font-mono">{firstWithProv.sourceMode}</bdi>
          </p>
        )}
      </Notice>

      {error && <Notice tone="error">{error}</Notice>}
      {actionError && <Notice tone="error">{actionError}</Notice>}
      {lastMsg && <Notice tone="success">{lastMsg}</Notice>}

      <SectionCard
        title="مجموعه‌داده‌ها"
        description="«همگام‌سازی» فقط داده‌های تازه را می‌گیرد؛ «بارگذاری کامل» همه‌چیز را دوباره می‌خواند."
        flush
      >
        <Table>
          <TableHeader>
            <TableRow className="hover:bg-transparent">
              <OpsHead>مجموعه‌داده</OpsHead>
              <OpsHead>نقطهٔ پیشرفت</OpsHead>
              <OpsHead>شروع آخرین اجرا</OpsHead>
              <OpsHead>پایان آخرین اجرا</OpsHead>
              <OpsHead>تازگی</OpsHead>
              <OpsHead className="text-end">عملیات</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {DATASETS.map((dataset) => {
              const row = stateByDataset.get(dataset);
              const fresh = freshness(row?.lastRunCompletedAt ?? null);
              return (
                <TableRow key={dataset}>
                  <TableCell className={opsCell} title={dataset}>
                    <p className="font-medium text-slate-900">{datasetLabels[dataset]}</p>
                    <p dir="ltr" className="text-end font-mono text-[11px] text-slate-400">
                      {dataset}
                    </p>
                  </TableCell>
                  <TableCell className={opsCell}>
                    <DateTimeText value={row?.watermark ?? null} />
                  </TableCell>
                  <TableCell className={opsCell}>
                    <DateTimeText value={row?.lastRunStartedAt ?? null} />
                  </TableCell>
                  <TableCell className={opsCell}>
                    <DateTimeText value={row?.lastRunCompletedAt ?? null} />
                  </TableCell>
                  <TableCell className={opsCell}>
                    <ToneBadge tone={fresh.tone}>{fresh.label}</ToneBadge>
                  </TableCell>
                  <TableCell className={`${opsCell} text-end`}>
                    <div className="flex justify-end gap-1.5">
                      <ActionButton
                        icon={RefreshCw}
                        busy={busy === `${dataset}-false`}
                        disabled={busy !== null}
                        onRun={() => doSync(dataset, false)}
                      >
                        همگام‌سازی
                      </ActionButton>
                      <ActionButton
                        icon={RotateCcw}
                        variant="ghost"
                        tone="danger"
                        busy={busy === `${dataset}-true`}
                        disabled={busy !== null}
                        confirm={{
                          title: `بارگذاری کامل «${datasetLabels[dataset]}»؟`,
                          description: "همهٔ داده‌های این مجموعه از ابتدا دوباره خوانده می‌شود.",
                          confirmLabel: "بله، بارگذاری کامل",
                        }}
                        onRun={() => doSync(dataset, true)}
                      >
                        بارگذاری کامل
                      </ActionButton>
                    </div>
                  </TableCell>
                </TableRow>
              );
            })}
          </TableBody>
        </Table>
      </SectionCard>

      <div className="flex items-start gap-3 rounded-2xl border border-dashed border-slate-300 bg-white/60 p-4">
        <RadioTower aria-hidden="true" className="mt-0.5 size-5 shrink-0 text-slate-400" />
        <div>
          <h2 className="text-sm font-bold text-slate-700">رابط مستقیم TSETMC</h2>
          <p className="mt-1 text-xs leading-6 text-slate-500">
            هنوز راه‌اندازی نشده است. فاز ۲ مشخصهٔ ۰۵۴ ارائه‌دهندهٔ مستقیم TSETMC را بدون
            StockMarketDB اضافه می‌کند؛ پس از استقرار، وضعیتش این‌جا نشان داده می‌شود.
          </p>
        </div>
      </div>
    </div>
  );
}
