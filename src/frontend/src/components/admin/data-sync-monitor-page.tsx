import { useState } from "react";
import { Activity, Clock, Inbox, Radio, RefreshCw, Search } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import type { DataSyncActivityItem } from "@/integrations/financial-copilot/data-admin-client";
import {
  useDataSyncActivityStream,
  type StreamStatus,
} from "@/hooks/use-data-sync-activity-stream";
import {
  faNumber,
  opsDuration,
  runStatusLabel,
  triggerLabel,
  type OpsTone,
} from "./data-ops-labels";
import {
  DateTimeText,
  DetailList,
  DetailSheet,
  EmptyState,
  ErrorText,
  Notice,
  OpsHead,
  PageHeader,
  RunStatusBadge,
  SectionCard,
  StatTile,
  ToneBadge,
  opsCell,
  opsNumericCell,
} from "./data-ops-ui";

// Change 055 data-operations-redesign: live view of data sync runs, in Persian. The stream hook is unchanged.

const streamStates: Record<StreamStatus, { label: string; tone: OpsTone }> = {
  connecting: { label: "در حال اتصال…", tone: "neutral" },
  live: { label: "زنده", tone: "success" },
  reconnecting: { label: "اتصال دوباره…", tone: "warning" },
  polling: { label: "بازخوانی دوره‌ای", tone: "info" },
  error: { label: "قطع", tone: "danger" },
};

export function DataSyncMonitorPage() {
  const { status, snapshot, lastUpdatedAt, error, refresh } = useDataSyncActivityStream();
  const [filter, setFilter] = useState("");
  const [selected, setSelected] = useState<DataSyncActivityItem | null>(null);

  const filterItem = (item: DataSyncActivityItem) => {
    if (!filter) return true;
    const q = filter.trim().toLowerCase();
    return (
      item.provider.toLowerCase().includes(q) ||
      item.dataset.toLowerCase().includes(q) ||
      item.status.toLowerCase().includes(q) ||
      runStatusLabel(item.status).label.includes(q) ||
      (item.requestedShamsiMonth ?? "").includes(q)
    );
  };

  const activeRuns = (snapshot?.activeRuns ?? []).filter(filterItem);
  const recentRuns = (snapshot?.recentRuns ?? []).filter(filterItem);
  const stream = streamStates[status];
  const ready = status !== "connecting" || snapshot != null;

  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={Activity}
        title="پایش زنده"
        description="اجراهای همگام‌سازی همهٔ منابع داده، همان لحظه که شروع یا تمام می‌شوند."
        actions={
          <>
            <ToneBadge tone={stream.tone} title={status}>
              {status === "live" && <Radio aria-hidden="true" className="size-3" />}
              {stream.label}
            </ToneBadge>
            {lastUpdatedAt && (
              <span className="flex items-center gap-1 text-xs text-slate-500">
                <Clock aria-hidden="true" className="size-3.5" />
                <DateTimeText value={lastUpdatedAt.toISOString()} />
              </span>
            )}
            <Button
              type="button"
              variant="outline"
              size="sm"
              className="h-9 rounded-lg border-slate-200 bg-white"
              onClick={refresh}
            >
              <RefreshCw aria-hidden="true" className="size-4" />
              بازخوانی
            </Button>
          </>
        }
      />

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatTile
          label="در حال اجرا"
          tone="running"
          value={faNumber(snapshot?.activeRuns.length ?? 0)}
        />
        <StatTile label="اجراهای اخیر" value={faNumber(snapshot?.recentRuns.length ?? 0)} />
        <StatTile
          label="اجرای فعال با خطا"
          tone="danger"
          value={faNumber((snapshot?.activeRuns ?? []).filter((r) => r.errorCount > 0).length)}
        />
        <StatTile label="اتصال" tone={stream.tone} value={stream.label} />
      </div>

      {error && <Notice tone="error">{error}</Notice>}

      <div className="relative max-w-md">
        <Search
          aria-hidden="true"
          className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-slate-400"
        />
        <input
          type="search"
          aria-label="فیلتر اجراها"
          placeholder="فیلتر با منبع، مجموعه‌داده، وضعیت یا ماه"
          value={filter}
          onChange={(e) => setFilter(e.target.value)}
          className="h-10 w-full rounded-lg border border-slate-200 bg-white pe-3 ps-9 text-sm text-slate-900 placeholder:text-slate-400 focus-visible:border-emerald-500 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/20"
        />
      </div>

      {!ready && <Notice tone="running">در حال اتصال به جریان رویدادها…</Notice>}

      {ready && (
        <SectionCard title="در حال اجرا" description={`${faNumber(activeRuns.length)} مورد`} flush>
          {activeRuns.length === 0 ? (
            <EmptyState icon={Activity} title="اکنون اجرایی فعال نیست." />
          ) : (
            <ActivityTable items={activeRuns} onSelect={setSelected} />
          )}
        </SectionCard>
      )}

      {ready && (
        <SectionCard title="اجراهای اخیر" description={`${faNumber(recentRuns.length)} مورد`} flush>
          {recentRuns.length === 0 ? (
            <EmptyState icon={Inbox} title="اجرای اخیری نیست." />
          ) : (
            <ActivityTable items={recentRuns} onSelect={setSelected} />
          )}
        </SectionCard>
      )}

      <DetailSheet
        open={selected !== null}
        onOpenChange={(open) => !open && setSelected(null)}
        title={selected ? `${selected.provider} · ${selected.dataset}` : "جزئیات اجرا"}
        description={selected ? `شناسهٔ اجرا: ${selected.runId}` : undefined}
      >
        {selected && (
          <>
            <DetailList
              rows={[
                ["وضعیت", <RunStatusBadge key="s" status={selected.status} />],
                ["منشأ", triggerLabel(selected.triggerSource)],
                ["ماه شمسی درخواستی", selected.requestedShamsiMonth ?? "—"],
                ["شروع", <DateTimeText key="b" value={selected.startedAt} />],
                ["پایان", <DateTimeText key="e" value={selected.completedAt} />],
                ["مدت", opsDuration(selected.durationMs)],
                ["رکوردهای پردازش‌شده", faNumber(selected.processedRecords)],
                ["تعداد خطا", faNumber(selected.errorCount)],
                ["ارائه‌دهندهٔ منطقی", <Code key="v" value={selected.logicalVendor} />],
                ["منبع فیزیکی", <Code key="p" value={selected.physicalSource} />],
                ["حالت منبع", <Code key="m" value={selected.sourceMode} />],
              ]}
            />
            <div>
              <p className="mb-2 text-xs font-bold text-slate-700">متن خطا</p>
              {selected.errorMessage ? (
                <ErrorText>{selected.errorMessage}</ErrorText>
              ) : (
                <p className="text-xs text-slate-500">خطایی ثبت نشده است.</p>
              )}
            </div>
          </>
        )}
      </DetailSheet>
    </div>
  );
}

function Code({ value }: { value: string | null }) {
  return value ? (
    <span dir="ltr" className="font-mono text-xs">
      {value}
    </span>
  ) : (
    <>—</>
  );
}

function ActivityTable({
  items,
  onSelect,
}: {
  items: DataSyncActivityItem[];
  onSelect: (item: DataSyncActivityItem) => void;
}) {
  return (
    <Table>
      <TableHeader>
        <TableRow className="hover:bg-transparent">
          <OpsHead>منبع</OpsHead>
          <OpsHead>مجموعه‌داده</OpsHead>
          <OpsHead>وضعیت</OpsHead>
          <OpsHead>شروع</OpsHead>
          <OpsHead>مدت</OpsHead>
          <OpsHead numeric>رکوردها</OpsHead>
          <OpsHead numeric>خطا</OpsHead>
          <OpsHead>
            <span className="sr-only">جزئیات</span>
          </OpsHead>
        </TableRow>
      </TableHeader>
      <TableBody>
        {items.map((item) => (
          <TableRow key={item.runId}>
            <TableCell className={`${opsCell} font-medium text-slate-900`}>
              <span dir="ltr">{item.provider}</span>
            </TableCell>
            <TableCell className={opsCell}>
              <span dir="ltr" className="font-mono text-xs">
                {item.dataset}
              </span>
            </TableCell>
            <TableCell className={opsCell}>
              <RunStatusBadge status={item.status} />
            </TableCell>
            <TableCell className={opsCell}>
              <DateTimeText value={item.startedAt} />
            </TableCell>
            <TableCell className={`${opsCell} whitespace-nowrap`}>
              {opsDuration(item.durationMs)}
            </TableCell>
            <TableCell className={opsNumericCell}>{faNumber(item.processedRecords)}</TableCell>
            <TableCell
              className={`${opsNumericCell} ${item.errorCount > 0 ? "font-semibold text-rose-700" : ""}`}
            >
              {faNumber(item.errorCount)}
            </TableCell>
            <TableCell className={`${opsCell} text-end`}>
              <Button
                type="button"
                variant="ghost"
                size="sm"
                aria-label={`جزئیات اجرای ${item.provider} ${item.dataset}`}
                className={`h-8 rounded-lg px-2.5 text-xs ${item.errorMessage ? "text-rose-700 hover:bg-rose-50 hover:text-rose-800" : "text-slate-600"}`}
                onClick={() => onSelect(item)}
              >
                {item.errorMessage ? "خطا" : "جزئیات"}
              </Button>
            </TableCell>
          </TableRow>
        ))}
      </TableBody>
    </Table>
  );
}
