import { useCallback, useEffect, useState } from "react";
import { Link } from "@tanstack/react-router";
import { Link2, Link2Off, RotateCcw, Search, Unlink } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type FundMappingFundRow,
  type FundMappingFundsPage,
  type FundMappingStatus,
  type FundSecuritiesPage,
  type FundSecurityDecisionKind,
  type FundSecurityDetail,
  type FundSecurityPreview,
  type FundSecuritySource,
  applySecurityDecision,
  getMappingSecurity,
  listMappingFunds,
  listMappingSecurities,
  previewSecurityDecision,
  unlinkFund,
} from "@/integrations/financial-copilot/fund-mapping-client";
import {
  fundPortfolioAdminApi,
  type FundInstrumentRef,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import {
  DECISION_LABEL,
  FUND_STATUS,
  SECURITY_SOURCE,
  describeMappingError,
  previewSentence,
} from "@/lib/fund-portfolio/fund-mapping";
import { FundInstrumentPicker } from "./fund-instrument-picker";
import { type OpsTone, faDigits, faNumber } from "./data-ops-labels";
import {
  ActionButton,
  DateTimeText,
  DetailList,
  DetailSheet,
  EmptyState,
  ErrorText,
  LoadingBlocks,
  Notice,
  OpsHead,
  PageHeader,
  SectionCard,
  ToneBadge,
  opsCell,
  opsNumericCell,
  opsTabsList,
  opsTabsTrigger,
} from "./data-ops-ui";

// Feature 206: «نگاشت صندوق‌ها» — tab «صندوق‌ها» shows each fund's own symbol; tab «اقلام پرتفوی صندوق‌ها» shows every
// security name inside stored fund portfolios with its symbol and where it came from. Automatic matches are listed
// too; an admin changes a symbol, takes a mapping off (it then stays off) or gives the name back to the rules.

const PAGE_SIZE = 50;

function badge(map: Record<string, { label: string; tone: OpsTone }>, code: string) {
  const known = map[code];
  return (
    <ToneBadge tone={known?.tone ?? "neutral"} title={code}>
      {known?.label ?? code}
    </ToneBadge>
  );
}

function withCount(label: string, count: number | undefined) {
  return count == null ? label : `${label} (${faNumber(count)})`;
}

export function FundMappingPage() {
  return (
    <div className="space-y-5">
      <PageHeader
        icon={Link2}
        title="نگاشت صندوق‌ها"
        description="نماد هر صندوق و نماد هر قلم داخل پرتفوی صندوق‌ها، با منبع آن (خودکار یا دستی). نگاشت خودکار را می‌توان دید، عوض کرد یا برداشت؛ تغییر روی همهٔ گزارش‌های ذخیره‌شده هم اعمال می‌شود."
      />
      <Tabs defaultValue="funds" dir="rtl">
        <TabsList className={opsTabsList}>
          <TabsTrigger value="funds" className={opsTabsTrigger}>
            صندوق‌ها
          </TabsTrigger>
          <TabsTrigger value="securities" className={opsTabsTrigger}>
            اقلام پرتفوی صندوق‌ها
          </TabsTrigger>
        </TabsList>
        <TabsContent value="funds" className="mt-4">
          <FundsTab />
        </TabsContent>
        <TabsContent value="securities" className="mt-4">
          <SecuritiesTab />
        </TabsContent>
      </Tabs>
    </div>
  );
}

function useDebounced(value: string, onChange: () => void) {
  const [applied, setApplied] = useState("");
  useEffect(() => {
    const timer = setTimeout(() => {
      setApplied(value);
      onChange();
    }, 350);
    return () => clearTimeout(timer);
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [value]);
  return applied;
}

function SearchBox({
  label,
  placeholder,
  value,
  onChange,
}: {
  label: string;
  placeholder: string;
  value: string;
  onChange: (value: string) => void;
}) {
  return (
    <div className="relative">
      <Search
        aria-hidden="true"
        className="pointer-events-none absolute end-2 top-2 size-4 text-slate-400"
      />
      <Input
        aria-label={label}
        placeholder={placeholder}
        value={value}
        onChange={(event) => onChange(event.target.value)}
        className="h-8 w-52 pe-8"
      />
    </div>
  );
}

function Pager({
  total,
  page,
  pageSize,
  noun,
  onPage,
}: {
  total: number;
  page: number;
  pageSize: number;
  noun: string;
  onPage: (page: number) => void;
}) {
  const pages = Math.max(1, Math.ceil(total / pageSize));
  return (
    <div className="flex items-center justify-between gap-3 border-t border-slate-100 px-4 py-3 text-xs text-slate-500">
      <span>
        {faNumber(total)} {noun} · صفحهٔ {faNumber(page)} از {faNumber(pages)}
      </span>
      <div className="flex gap-2">
        <Button
          size="sm"
          variant="outline"
          className="h-8"
          disabled={page <= 1}
          onClick={() => onPage(page - 1)}
        >
          قبلی
        </Button>
        <Button
          size="sm"
          variant="outline"
          className="h-8"
          disabled={page >= pages}
          onClick={() => onPage(page + 1)}
        >
          بعدی
        </Button>
      </div>
    </div>
  );
}

const selectClass = "h-8 rounded-md border border-slate-200 bg-white px-2 text-sm";

// ---------------------------------------------------------------- securities

function SecuritiesTab() {
  const [source, setSource] = useState<FundSecuritySource | "all">("all");
  const [multiple, setMultiple] = useState(false);
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<FundSecuritiesPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [openName, setOpenName] = useState<string | null>(null);
  const appliedSearch = useDebounced(search, () => setPage(1));

  const load = useCallback(async () => {
    setError(null);
    try {
      setData(
        await listMappingSecurities({
          source: source === "all" ? undefined : source,
          multiple,
          search: appliedSearch,
          page,
          pageSize: PAGE_SIZE,
        }),
      );
    } catch (caught) {
      setError(describeMappingError(caught));
    }
  }, [source, multiple, appliedSearch, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const counts = data?.sourceCounts ?? {};
  const all = Object.entries(counts)
    .filter(([key]) => key !== "Multiple")
    .reduce((sum, [, value]) => sum + value, 0);

  return (
    <>
      <SectionCard
        title="اقلام پرتفوی صندوق‌ها"
        description="هر نام یک بار، از گزارش‌های فعال؛ به ترتیب شمار صندوق‌ها. «حذف‌شده» یعنی نگاشت را مدیر برداشته و تطبیق خودکار دیگر آن را نگاشت نمی‌کند."
        flush
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <select
              aria-label="منبع نگاشت"
              value={source}
              onChange={(event) => {
                setSource(event.target.value as FundSecuritySource | "all");
                setPage(1);
              }}
              className={selectClass}
            >
              <option value="all">{withCount("همه", data ? all : undefined)}</option>
              {Object.entries(SECURITY_SOURCE).map(([key, { label }]) => (
                <option key={key} value={key}>
                  {withCount(label, counts[key] ?? (data ? 0 : undefined))}
                </option>
              ))}
            </select>
            <label className="flex h-8 items-center gap-1.5 rounded-md border border-slate-200 bg-white px-2 text-sm">
              <input
                type="checkbox"
                checked={multiple}
                onChange={(event) => {
                  setMultiple(event.target.checked);
                  setPage(1);
                }}
              />
              {withCount("فقط چند نماد", counts.Multiple)}
            </label>
            <SearchBox
              label="جست‌وجوی قلم"
              placeholder="نام در گزارش یا نماد"
              value={search}
              onChange={setSearch}
            />
          </div>
        }
      >
        {error && (
          <div className="p-4">
            <ErrorText>{error}</ErrorText>
          </div>
        )}
        {data === null && !error && (
          <div className="p-4">
            <LoadingBlocks count={2} />
          </div>
        )}
        {data && data.items.length === 0 && (
          <EmptyState icon={Link2} title="قلمی پیدا نشد">
            فیلتر یا جست‌وجو را عوض کنید.
          </EmptyState>
        )}
        {data && data.items.length > 0 && (
          <>
            <Table>
              <TableHeader>
                <TableRow>
                  <OpsHead>نام در گزارش</OpsHead>
                  <OpsHead>نماد</OpsHead>
                  <OpsHead>منبع</OpsHead>
                  <OpsHead numeric>صندوق</OpsHead>
                  <OpsHead numeric>ردیف</OpsHead>
                  <OpsHead>آخرین ماه</OpsHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.items.map((item) => (
                  <TableRow
                    key={item.normalizedName}
                    className="cursor-pointer hover:bg-slate-50"
                    onClick={() => setOpenName(item.normalizedName)}
                  >
                    <TableCell className={opsCell}>
                      <button
                        type="button"
                        title={item.rawSample}
                        className="text-start font-medium text-slate-900 hover:underline"
                        onClick={(event) => {
                          event.stopPropagation();
                          setOpenName(item.normalizedName);
                        }}
                      >
                        {item.normalizedName}
                      </button>
                      {item.instrumentCount > 1 && (
                        <span
                          className="ms-2 text-[11px] text-amber-700"
                          title="در گزارش‌های مختلف به نمادهای مختلف نگاشت شده است"
                        >
                          ⚠ {faNumber(item.instrumentCount)} نماد
                        </span>
                      )}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {item.symbol ? (
                        <span>
                          <strong>{item.symbol}</strong>
                          <span className="ms-1 text-[11px] text-slate-400">
                            {item.instrumentName}
                          </span>
                        </span>
                      ) : (
                        "—"
                      )}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {badge(SECURITY_SOURCE, item.source)}
                      {item.inheritedDecision && (
                        <span className="ms-1 text-[11px] text-slate-400">از نام پایه</span>
                      )}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(item.funds)}</TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(item.lines)}</TableCell>
                    <TableCell className={opsCell}>
                      {item.latestPeriodEndJalali ? faDigits(item.latestPeriodEndJalali) : "—"}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            <Pager
              total={data.total}
              page={data.page}
              pageSize={data.pageSize}
              noun="نام"
              onPage={setPage}
            />
          </>
        )}
      </SectionCard>
      <SecuritySheet
        name={openName}
        onClose={() => setOpenName(null)}
        onChanged={() => void load()}
      />
    </>
  );
}

function SecuritySheet({
  name,
  onClose,
  onChanged,
}: {
  name: string | null;
  onClose: () => void;
  onChanged: () => void;
}) {
  const [detail, setDetail] = useState<FundSecurityDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [instrument, setInstrument] = useState<FundInstrumentRef | null>(null);
  const [pending, setPending] = useState<{
    kind: FundSecurityDecisionKind;
    preview: FundSecurityPreview;
  } | null>(null);

  const load = useCallback(async (value: string) => {
    setError(null);
    try {
      setDetail(await getMappingSecurity(value));
    } catch (caught) {
      setError(describeMappingError(caught));
    }
  }, []);

  useEffect(() => {
    setDetail(null);
    setNotice(null);
    setInstrument(null);
    setPending(null);
    if (name) void load(name);
  }, [name, load]);

  const decision = (kind: FundSecurityDecisionKind) => ({
    name: name!,
    kind,
    tradingInstrumentId: kind === "Instrument" ? (instrument?.tradingInstrumentId ?? null) : null,
    expectedVersion: detail?.row.version ?? 0,
  });

  const preview = async (kind: FundSecurityDecisionKind) => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      setPending({ kind, preview: await previewSecurityDecision(decision(kind)) });
    } catch (caught) {
      setError(describeMappingError(caught));
    } finally {
      setBusy(false);
    }
  };

  const apply = async () => {
    if (!pending || !name) return;
    setBusy(true);
    setError(null);
    try {
      const result = await applySecurityDecision(decision(pending.kind));
      setNotice(`${DECISION_LABEL[pending.kind]} ثبت شد. ${previewSentence(result)}`);
      setPending(null);
      setInstrument(null);
      await load(name);
      onChanged();
    } catch (caught) {
      setError(describeMappingError(caught));
    } finally {
      setBusy(false);
    }
  };

  const row = detail?.row;
  const decided =
    row && row.source !== "Automatic" && row.source !== "None" && !row.inheritedDecision;

  return (
    <DetailSheet
      open={name !== null}
      onOpenChange={(open) => !open && onClose()}
      title={name ?? "قلم"}
      description={row?.rawSample}
    >
      {notice && <Notice tone="success">{notice}</Notice>}
      {error && <ErrorText>{error}</ErrorText>}
      {!detail && !error && <LoadingBlocks count={2} />}
      {detail && row && (
        <>
          <DetailList
            rows={[
              ["نماد", row.symbol ? `${row.symbol} · ${row.instrumentName ?? ""}` : "—"],
              [
                "منبع",
                <span key="source">
                  {badge(SECURITY_SOURCE, row.source)}
                  {row.inheritedDecision && (
                    <span className="ms-1 text-xs text-slate-500">تصمیم نام پایه</span>
                  )}
                </span>,
              ],
              ["ثبت‌کننده", detail.decidedBy ?? "—"],
              [
                "زمان ثبت",
                detail.decidedAtUtc ? <DateTimeText key="at" value={detail.decidedAtUtc} /> : "—",
              ],
              ["صندوق / ردیف", `${faNumber(row.funds)} / ${faNumber(row.lines)}`],
              ...(detail.variants.length > 0
                ? [["نام‌های وابسته", detail.variants.join("، ")] as const]
                : []),
            ]}
          />

          <div className="space-y-2">
            <p className="text-sm font-semibold text-slate-900">تغییر نگاشت</p>
            <div className="flex flex-wrap items-center gap-2">
              <FundInstrumentPicker
                kind="security"
                value={instrument}
                onChange={setInstrument}
                placeholder="جست‌وجوی نماد یا نام"
              />
              <ActionButton
                icon={Link2}
                busy={busy}
                disabled={!instrument}
                onRun={() => void preview("Instrument")}
              >
                تغییر نماد
              </ActionButton>
            </div>
            <div className="flex flex-wrap gap-2">
              <ActionButton
                icon={Link2Off}
                tone="danger"
                busy={busy}
                disabled={row.source === "Unmapped"}
                onRun={() => void preview("Unmapped")}
              >
                حذف نگاشت
              </ActionButton>
              <ActionButton
                busy={busy}
                disabled={row.source === "NoListedSymbol"}
                onRun={() => void preview("NoListedSymbol")}
              >
                نماد بورسی ندارد
              </ActionButton>
              <ActionButton
                icon={RotateCcw}
                busy={busy}
                disabled={!decided}
                onRun={() => void preview("Automatic")}
              >
                بازگشت به تطبیق خودکار
              </ActionButton>
            </div>
            {pending && (
              <div className="space-y-2 rounded-xl border border-amber-200 bg-amber-50/60 p-3">
                <p className="text-sm font-semibold text-amber-900">
                  {DECISION_LABEL[pending.kind]}
                </p>
                <p className="text-xs leading-6 text-amber-900">
                  {previewSentence(pending.preview)}
                </p>
                {pending.kind === "Unmapped" && (
                  <p className="text-xs leading-6 text-amber-800">
                    این نام بی‌نماد می‌ماند و تطبیق خودکار، ورود گزارش‌های بعدی و «تطبیق اقلام
                    بی‌نماد» دوباره نگاشتش نمی‌کنند تا مدیر نمادی برایش انتخاب کند.
                  </p>
                )}
                <div className="flex gap-2">
                  <ActionButton
                    variant="default"
                    tone={pending.kind === "Unmapped" ? "danger" : "default"}
                    busy={busy}
                    onRun={() => void apply()}
                  >
                    تأیید و اعمال
                  </ActionButton>
                  <Button
                    size="sm"
                    variant="ghost"
                    className="h-9"
                    onClick={() => setPending(null)}
                  >
                    انصراف
                  </Button>
                </div>
              </div>
            )}
          </div>

          <div className="space-y-2">
            <p className="text-sm font-semibold text-slate-900">صندوق‌هایی که این نام را دارند</p>
            <ul className="divide-y divide-slate-100 rounded-xl border border-slate-200 text-sm">
              {detail.holders.map((holder) => (
                <li
                  key={`${holder.reportId}-${holder.tradingInstrumentId ?? "none"}`}
                  className="flex items-center justify-between gap-3 px-3 py-2"
                >
                  <Link
                    to="/admin/fund-portfolio/$fundId"
                    params={{ fundId: holder.fundId }}
                    className="min-w-0 truncate text-slate-800 hover:underline"
                  >
                    {holder.fundSymbol ?? holder.fundName}
                  </Link>
                  <span className="shrink-0 text-xs text-slate-500">
                    {holder.periodEndJalali ? faDigits(holder.periodEndJalali) : "—"}
                    {!holder.reportIsActive && " · نسخهٔ کنار گذاشته"} ·{" "}
                    {holder.symbol ?? "بی‌نماد"} · {faNumber(holder.lines)} ردیف
                  </span>
                </li>
              ))}
            </ul>
          </div>
        </>
      )}
    </DetailSheet>
  );
}

// ---------------------------------------------------------------- funds

function FundsTab() {
  const [status, setStatus] = useState<FundMappingStatus | "all">("all");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<FundMappingFundsPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [open, setOpen] = useState<FundMappingFundRow | null>(null);
  const appliedSearch = useDebounced(search, () => setPage(1));

  const load = useCallback(async () => {
    setError(null);
    try {
      setData(
        await listMappingFunds({
          status: status === "all" ? undefined : status,
          search: appliedSearch,
          page,
          pageSize: PAGE_SIZE,
        }),
      );
    } catch (caught) {
      setError(describeMappingError(caught));
    }
  }, [status, appliedSearch, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const counts = data?.statusCounts ?? {};
  const all = Object.values(counts).reduce((sum, value) => sum + value, 0);

  return (
    <>
      <SectionCard
        title="صندوق‌ها"
        description="نماد معاملاتی هر صندوق. «نام متفاوت» یعنی نام صندوق و نام نماد واژهٔ مشترکی ندارند؛ بررسی کنید."
        flush
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <select
              aria-label="وضعیت صندوق"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as FundMappingStatus | "all");
                setPage(1);
              }}
              className={selectClass}
            >
              <option value="all">{withCount("همه", data ? all : undefined)}</option>
              {Object.entries(FUND_STATUS).map(([key, { label }]) => (
                <option key={key} value={key}>
                  {withCount(label, counts[key] ?? (data ? 0 : undefined))}
                </option>
              ))}
            </select>
            <SearchBox
              label="جست‌وجوی صندوق"
              placeholder="نام، نماد یا نماد کدال"
              value={search}
              onChange={setSearch}
            />
          </div>
        }
      >
        {error && (
          <div className="p-4">
            <ErrorText>{error}</ErrorText>
          </div>
        )}
        {data === null && !error && (
          <div className="p-4">
            <LoadingBlocks count={2} />
          </div>
        )}
        {data && data.items.length === 0 && <EmptyState icon={Link2} title="صندوقی پیدا نشد" />}
        {data && data.items.length > 0 && (
          <>
            <Table>
              <TableHeader>
                <TableRow>
                  <OpsHead>صندوق</OpsHead>
                  <OpsHead>نماد</OpsHead>
                  <OpsHead>کدال</OpsHead>
                  <OpsHead>وضعیت</OpsHead>
                  <OpsHead>آخرین گزارش</OpsHead>
                  <OpsHead numeric>ماه‌ها</OpsHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.items.map((item) => (
                  <TableRow
                    key={item.fundId}
                    className="cursor-pointer hover:bg-slate-50"
                    onClick={() => setOpen(item)}
                  >
                    <TableCell className={opsCell}>
                      <span className="font-medium text-slate-900">{item.nameInReports}</span>
                      {item.officialName && item.officialName !== item.nameInReports && (
                        <span className="block text-[11px] text-slate-400">
                          {item.officialName}
                        </span>
                      )}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {item.symbol ? (
                        <span>
                          <strong>{item.symbol}</strong>
                          <span className="ms-1 text-[11px] text-slate-400">
                            {item.instrumentName}
                          </span>
                        </span>
                      ) : (
                        "—"
                      )}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {item.codalSymbol && item.codalSymbol !== item.symbol
                        ? item.codalSymbol
                        : "—"}
                    </TableCell>
                    <TableCell className={opsCell}>{badge(FUND_STATUS, item.status)}</TableCell>
                    <TableCell className={opsCell}>
                      {item.lastPeriodEndJalali ? faDigits(item.lastPeriodEndJalali) : "—"}
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(item.monthsOnFile)}</TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            <Pager
              total={data.total}
              page={data.page}
              pageSize={data.pageSize}
              noun="صندوق"
              onPage={setPage}
            />
          </>
        )}
      </SectionCard>
      <FundSheet
        fund={open}
        onClose={() => setOpen(null)}
        onChanged={(row) => {
          setOpen(row);
          void load();
        }}
      />
    </>
  );
}

function FundSheet({
  fund,
  onClose,
  onChanged,
}: {
  fund: FundMappingFundRow | null;
  onClose: () => void;
  onChanged: (row: FundMappingFundRow) => void;
}) {
  const [instrument, setInstrument] = useState<FundInstrumentRef | null>(null);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);

  useEffect(() => {
    setInstrument(null);
    setError(null);
    setNotice(null);
  }, [fund?.fundId]);

  const run = async (action: () => Promise<FundMappingFundRow>, done: string) => {
    setBusy(true);
    setError(null);
    try {
      const row = await action();
      setNotice(done);
      setInstrument(null);
      onChanged(row);
    } catch (caught) {
      setError(describeMappingError(caught));
    } finally {
      setBusy(false);
    }
  };

  const relink = async (): Promise<FundMappingFundRow> => {
    const identity = await fundPortfolioAdminApi.updateFund(fund!.fundId, {
      tradingInstrumentId: instrument!.tradingInstrumentId,
      officialName: fund!.officialName,
      aliases: fund!.aliases,
    });
    return {
      ...fund!,
      symbol: identity.symbol,
      tradingInstrumentId: identity.tradingInstrumentId,
      instrumentName: instrument!.name,
      isin: instrument!.isin,
      aliases: identity.aliases,
      status: "Mapped",
    };
  };

  return (
    <DetailSheet
      open={fund !== null}
      onOpenChange={(open) => !open && onClose()}
      title={fund?.nameInReports ?? "صندوق"}
      description={fund?.officialName ?? undefined}
    >
      {notice && <Notice tone="success">{notice}</Notice>}
      {error && <ErrorText>{error}</ErrorText>}
      {fund && (
        <>
          <DetailList
            rows={[
              ["وضعیت", badge(FUND_STATUS, fund.status)],
              ["نماد", fund.symbol ? `${fund.symbol} · ${fund.instrumentName ?? ""}` : "—"],
              [
                "شناسه (ISIN)",
                fund.isin ? (
                  <span key="isin" dir="ltr">
                    {fund.isin}
                  </span>
                ) : (
                  "—"
                ),
              ],
              ["نماد کدال", fund.codalSymbol ?? "—"],
              ["نام‌های دیگر", fund.aliases.length > 0 ? fund.aliases.join("، ") : "—"],
              [
                "گزارش‌ها",
                `${faNumber(fund.monthsOnFile)} ماه، آخرین ${fund.lastPeriodEndJalali ? faDigits(fund.lastPeriodEndJalali) : "—"}`,
              ],
            ]}
          />
          <div className="space-y-2">
            <p className="text-sm font-semibold text-slate-900">نماد صندوق</p>
            <div className="flex flex-wrap items-center gap-2">
              <FundInstrumentPicker
                kind="fund"
                value={instrument}
                onChange={setInstrument}
                placeholder="جست‌وجوی نماد صندوق"
              />
              <ActionButton
                icon={Link2}
                busy={busy}
                disabled={!instrument}
                onRun={() => void run(relink, "نماد صندوق ثبت شد.")}
              >
                ذخیره
              </ActionButton>
            </div>
            <ActionButton
              icon={Unlink}
              tone="danger"
              busy={busy}
              disabled={!fund.tradingInstrumentId}
              confirm={{
                title: "حذف نگاشت صندوق",
                description:
                  "این صندوق بی‌نماد می‌شود؛ نماد فعلی به‌عنوان نماد کدال یا نام دیگر می‌ماند تا گزارش‌های کدال و پرسش با نام صندوق همچنان کار کنند.",
                confirmLabel: "حذف نگاشت",
              }}
              onRun={() => void run(() => unlinkFund(fund.fundId), "نگاشت صندوق برداشته شد.")}
            >
              حذف نگاشت
            </ActionButton>
          </div>
          <Link
            to="/admin/fund-portfolio/$fundId"
            params={{ fundId: fund.fundId }}
            className="text-sm text-primary hover:underline"
          >
            صفحهٔ صندوق و گزارش‌هایش
          </Link>
        </>
      )}
    </DetailSheet>
  );
}
