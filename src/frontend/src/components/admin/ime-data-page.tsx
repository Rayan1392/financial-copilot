import { useCallback, useEffect, useState } from "react";
import {
  Ban,
  CheckCheck,
  Download,
  Warehouse,
  Link2,
  Play,
  RefreshCw,
  Search,
  Square,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  IME_BULK_MAPPING_LIMIT,
  type ImeBulkSuggestion,
  type ImeCompanyCandidate,
  type ImeCoverage,
  type ImeProducerDetail,
  type ImeProducerListPage,
  type ImeMarket,
  type ImeProducerStatus,
  bulkMapImeProducers,
  cancelImeBackfill,
  disableImeMapping,
  getImeCoverage,
  getImeProducer,
  importImeTrades,
  listImeBulkSuggestions,
  listImeProducers,
  mapImeProducer,
  reviewImeConflict,
  searchImeCompanies,
  startImeBackfill,
} from "@/integrations/financial-copilot/ime-admin-client";
import { type OpsTone, faDigits, faNumber } from "./data-ops-labels";
import { describeTechnicalDataError, faDate } from "./technical-data-format";
import {
  BACKFILL_MONTH_STATUS,
  BACKFILL_RUN_STATUS,
  PRODUCER_STATUS,
  MARKET_LABEL,
  REQUEST_KIND,
  REQUEST_STATUS,
  faBillionToman,
  yearMonthLabel,
} from "./ime-data-format";
import {
  ActionButton,
  DateTimeText,
  DetailList,
  DetailSheet,
  EmptyState,
  ErrorText,
  FlagValue,
  LoadingBlocks,
  Notice,
  OpsHead,
  PageHeader,
  SectionCard,
  StatTile,
  ToneBadge,
  opsCell,
  opsNumericCell,
  opsTabsList,
  opsTabsTrigger,
} from "./data-ops-ui";
import { ImeSalesPreviewTab } from "./ime-sales-preview-tab";
import { ImeProductPricesTab } from "./ime-product-prices-tab";

// Feature 205 Slice A (FR-13, FR-14): «بورس کالا» — IME physical trades. Tab «تولیدکنندگان» maps each IME producer to
// a company row by hand (suggestions are only hints); tab «پوشش داده» shows what was read, the schedule and the
// monthly backfill. Money values arrive in thousand rial and are shown in billion toman.

function statusBadge(map: Record<string, { label: string; tone: OpsTone }>, code: string) {
  const known = map[code];
  return (
    <ToneBadge tone={known?.tone ?? "neutral"} title={code}>
      {known?.label ?? code}
    </ToneBadge>
  );
}

export function ImeDataPage() {
  return (
    <div className="space-y-5">
      <PageHeader
        icon={Warehouse}
        title="بورس کالا"
        description="معاملات فیزیکی بورس کالا (عرضه، تقاضا، قیمت و ارزش هر ردیف) برای پیش‌نمایش فروش ماهانهٔ شرکت‌ها پیش از گزارش کدال. هر تولیدکننده باید یک بار به ردیف شرکت نگاشت شود؛ پیشنهادها فقط راهنما هستند."
      />
      <Tabs defaultValue="producers" dir="rtl">
        <TabsList className={opsTabsList}>
          <TabsTrigger value="producers" className={opsTabsTrigger}>
            تولیدکنندگان
          </TabsTrigger>
          <TabsTrigger value="bulk" className={opsTabsTrigger}>
            تأیید گروهی
          </TabsTrigger>
          <TabsTrigger value="preview" className={opsTabsTrigger}>
            پیش‌نمایش فروش
          </TabsTrigger>
          <TabsTrigger value="prices" className={opsTabsTrigger}>
            قیمت محصولات
          </TabsTrigger>
          <TabsTrigger value="coverage" className={opsTabsTrigger}>
            پوشش داده
          </TabsTrigger>
        </TabsList>
        <TabsContent value="producers" className="mt-4">
          <ProducersTab />
        </TabsContent>
        <TabsContent value="bulk" className="mt-4">
          <BulkTab />
        </TabsContent>
        <TabsContent value="preview" className="mt-4">
          <ImeSalesPreviewTab />
        </TabsContent>
        <TabsContent value="prices" className="mt-4">
          <ImeProductPricesTab />
        </TabsContent>
        <TabsContent value="coverage" className="mt-4">
          <CoverageTab />
        </TabsContent>
      </Tabs>
    </div>
  );
}

const PAGE_SIZE = 50;

function ProducersTab() {
  const [status, setStatus] = useState<ImeProducerStatus | "all">("all");
  const [search, setSearch] = useState("");
  const [appliedSearch, setAppliedSearch] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<ImeProducerListPage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [openId, setOpenId] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setData(
        await listImeProducers({
          status: status === "all" ? undefined : status,
          search: appliedSearch,
          page,
          pageSize: PAGE_SIZE,
        }),
      );
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, [status, appliedSearch, page]);

  useEffect(() => {
    void load();
  }, [load]);

  // Debounce the search box so typing does not send a request per key.
  useEffect(() => {
    const timer = setTimeout(() => {
      setAppliedSearch(search);
      setPage(1);
    }, 350);
    return () => clearTimeout(timer);
  }, [search]);

  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;

  return (
    <>
      <SectionCard
        title="تولیدکنندگان"
        description="به ترتیب ارزش فروش ۹۰ روز اخیر. معاملهٔ تولیدکنندهٔ بدون نگاشت یا با نام متفاوت ذخیره می‌شود ولی به هیچ شرکتی نسبت داده نمی‌شود تا بررسی شود."
        flush
        actions={
          <div className="flex flex-wrap items-center gap-2">
            <select
              aria-label="وضعیت نگاشت"
              value={status}
              onChange={(event) => {
                setStatus(event.target.value as ImeProducerStatus | "all");
                setPage(1);
              }}
              className="h-8 rounded-md border border-slate-200 bg-white px-2 text-sm"
            >
              <option value="all">همه</option>
              <option value="Unmapped">بدون نگاشت</option>
              <option value="Conflict">نام متفاوت</option>
              <option value="Mapped">نگاشت‌شده</option>
            </select>
            <div className="relative">
              <Search
                aria-hidden="true"
                className="pointer-events-none absolute end-2 top-2 size-4 text-slate-400"
              />
              <Input
                aria-label="جست‌وجوی تولیدکننده"
                placeholder="نام، کد یا نماد کالا"
                value={search}
                onChange={(event) => setSearch(event.target.value)}
                className="h-8 w-52 pe-8"
              />
            </div>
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
          <EmptyState icon={Warehouse} title="تولیدکننده‌ای پیدا نشد">
            تولیدکننده‌ها با اولین خواندن داده از بورس کالا ساخته می‌شوند (تب «پوشش داده»).
          </EmptyState>
        )}
        {data && data.items.length > 0 && (
          <>
            <Table>
              <TableHeader>
                <TableRow>
                  <OpsHead>تولیدکننده</OpsHead>
                  <OpsHead>کد</OpsHead>
                  <OpsHead>وضعیت</OpsHead>
                  <OpsHead>شرکت</OpsHead>
                  <OpsHead numeric>فروش ۹۰ روز</OpsHead>
                  <OpsHead numeric>معامله</OpsHead>
                  <OpsHead>آخرین دیده‌شدن</OpsHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {data.items.map((item) => (
                  <TableRow
                    key={item.id}
                    className="cursor-pointer hover:bg-slate-50"
                    onClick={() => setOpenId(item.id)}
                  >
                    <TableCell className={opsCell}>
                      <button
                        type="button"
                        className="text-start font-medium text-slate-900 hover:underline"
                        onClick={(event) => {
                          event.stopPropagation();
                          setOpenId(item.id);
                        }}
                      >
                        {item.displayName}
                      </button>
                      {item.suggestionCount > 0 && !item.company && (
                        <span className="ms-2 text-[11px] text-emerald-700">
                          {faNumber(item.suggestionCount)} پیشنهاد
                        </span>
                      )}
                    </TableCell>
                    <TableCell className={`${opsCell} font-mono text-xs`} dir="ltr">
                      {item.code}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {statusBadge(PRODUCER_STATUS, item.status)}
                    </TableCell>
                    <TableCell className={opsCell}>
                      {item.company
                        ? `${item.company.companySymbol ?? ""} ${item.company.name}`.trim()
                        : "—"}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faBillionToman(item.soldValueLast90DaysThousandRial)}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(item.tradesLast90Days)}
                    </TableCell>
                    <TableCell className={opsCell}>
                      <DateTimeText value={item.lastSeenAt} />
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
            <div className="flex items-center justify-between gap-3 border-t border-slate-100 px-4 py-3 text-xs text-slate-500">
              <span>
                {faNumber(data.total)} تولیدکننده · صفحهٔ {faNumber(data.page)} از {faNumber(pages)}
              </span>
              <div className="flex gap-2">
                <Button
                  size="sm"
                  variant="outline"
                  className="h-8"
                  disabled={page <= 1}
                  onClick={() => setPage((value) => value - 1)}
                >
                  قبلی
                </Button>
                <Button
                  size="sm"
                  variant="outline"
                  className="h-8"
                  disabled={page >= pages}
                  onClick={() => setPage((value) => value + 1)}
                >
                  بعدی
                </Button>
              </div>
            </div>
          </>
        )}
      </SectionCard>
      <ProducerSheet id={openId} onClose={() => setOpenId(null)} onChanged={() => void load()} />
    </>
  );
}

function ProducerSheet({
  id,
  onClose,
  onChanged,
}: {
  id: string | null;
  onClose: () => void;
  onChanged: () => void;
}) {
  const [detail, setDetail] = useState<ImeProducerDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [query, setQuery] = useState("");
  const [candidates, setCandidates] = useState<ImeCompanyCandidate[] | null>(null);
  const [note, setNote] = useState("");

  const load = useCallback(async (producerId: string) => {
    setError(null);
    try {
      setDetail(await getImeProducer(producerId));
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    setDetail(null);
    setNotice(null);
    setCandidates(null);
    setQuery("");
    setNote("");
    if (id) void load(id);
  }, [id, load]);

  const run = async (action: () => Promise<unknown>, done: string) => {
    if (!id) return;
    setBusy(true);
    setError(null);
    try {
      const result = (await action()) as { reResolvedTrades?: number } | undefined;
      setNotice(
        result?.reResolvedTrades != null
          ? `${done} ${faNumber(result.reResolvedTrades)} معامله دوباره نسبت داده شد.`
          : done,
      );
      await load(id);
      onChanged();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusy(false);
    }
  };

  const findCompanies = async () => {
    if (query.trim().length < 2) return;
    setError(null);
    try {
      setCandidates(await searchImeCompanies(query));
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  };

  const producer = detail?.producer;
  const active = detail?.mappings.find((mapping) => mapping.isActive);
  const isConflict = producer?.status === "Conflict";

  const candidateRows = (rows: ImeCompanyCandidate[]) => (
    <ul className="divide-y divide-slate-100 rounded-xl border border-slate-200">
      {rows.map((row) => (
        <li key={row.companyId} className="flex items-center justify-between gap-3 px-3 py-2">
          <div className="min-w-0">
            <p className="truncate font-medium text-slate-800">
              {row.companySymbol ?? row.tseSymbol ?? "—"} · {row.name}
            </p>
            <p className="truncate text-[11px] text-slate-400" dir="ltr">
              {row.providerName} · {row.externalCompanyId}
            </p>
          </div>
          <ActionButton
            icon={Link2}
            busy={busy}
            disabled={isConflict || active?.company.companyId === row.companyId}
            onRun={() => void run(() => mapImeProducer(id!, row.companyId), "نگاشت ثبت شد.")}
          >
            نگاشت
          </ActionButton>
        </li>
      ))}
    </ul>
  );

  return (
    <DetailSheet
      open={id !== null}
      onOpenChange={(open) => !open && onClose()}
      title={producer?.displayName ?? "تولیدکننده"}
      description={producer ? `کد ${producer.code}` : undefined}
    >
      {notice && <Notice tone="success">{notice}</Notice>}
      {error && <ErrorText>{error}</ErrorText>}
      {!detail && !error && <LoadingBlocks count={2} />}
      {detail && producer && (
        <>
          <DetailList
            rows={[
              ["وضعیت", statusBadge(PRODUCER_STATUS, producer.status)],
              [
                "شرکت",
                active ? (
                  <span>
                    {active.company.companySymbol ?? ""} {active.company.name}
                    <span className="block text-[11px] text-slate-400" dir="ltr">
                      {active.company.providerName} · {active.company.externalCompanyId}
                    </span>
                  </span>
                ) : (
                  "—"
                ),
              ],
              ["فروش ۹۰ روز", faBillionToman(producer.soldValueLast90DaysThousandRial)],
              ["اولین دیده‌شدن", <DateTimeText key="first" value={producer.firstSeenAt} />],
              ["آخرین دیده‌شدن", <DateTimeText key="last" value={producer.lastSeenAt} />],
            ]}
          />

          {isConflict && (
            <div className="space-y-2 rounded-xl border border-rose-200 bg-rose-50/60 p-3">
              <p className="text-sm font-semibold text-rose-900">نام تازه برای این کد</p>
              <p className="text-xs leading-6 text-rose-800">
                بورس کالا این کد را با نام دیگری هم آورده است. تا بررسی نشود، معاملات این کد به هیچ
                شرکتی نسبت داده نمی‌شود. «همان تولیدکننده» نام تازه را می‌پذیرد؛ «تولیدکنندهٔ دیگر»
                نگاشت فعلی را غیرفعال می‌کند (یادداشت لازم است).
              </p>
              <Textarea
                aria-label="یادداشت بررسی"
                placeholder="یادداشت (برای «تولیدکنندهٔ دیگر» لازم است)"
                value={note}
                onChange={(event) => setNote(event.target.value)}
                className="min-h-16 bg-white"
              />
              <div className="flex flex-wrap gap-2">
                <ActionButton
                  busy={busy}
                  onRun={() =>
                    void run(
                      () => reviewImeConflict(id!, "SameProducer", note),
                      "نام تازه پذیرفته شد.",
                    )
                  }
                >
                  همان تولیدکننده
                </ActionButton>
                <ActionButton
                  tone="danger"
                  busy={busy}
                  disabled={!note.trim()}
                  onRun={() =>
                    void run(
                      () => reviewImeConflict(id!, "DifferentProducer", note),
                      "ثبت شد؛ نگاشت غیرفعال شد.",
                    )
                  }
                >
                  تولیدکنندهٔ دیگر
                </ActionButton>
              </div>
            </div>
          )}

          <div className="space-y-2">
            <p className="text-sm font-semibold text-slate-900">نگاشت به شرکت</p>
            {detail.suggestions.length > 0 && (
              <>
                <p className="text-xs text-slate-500">پیشنهاد از روی نام (بررسی کنید):</p>
                {candidateRows(detail.suggestions)}
              </>
            )}
            <form
              className="flex gap-2"
              onSubmit={(event) => {
                event.preventDefault();
                void findCompanies();
              }}
            >
              <Input
                aria-label="جست‌وجوی شرکت"
                placeholder="نام یا نماد شرکت"
                value={query}
                onChange={(event) => setQuery(event.target.value)}
                className="h-9"
              />
              <Button type="submit" size="sm" variant="outline" className="h-9">
                <Search aria-hidden="true" className="size-4" />
                جست‌وجو
              </Button>
            </form>
            {candidates && candidates.length === 0 && (
              <p className="text-xs text-slate-500">شرکتی پیدا نشد.</p>
            )}
            {candidates && candidates.length > 0 && candidateRows(candidates)}
            {active && (
              <ActionButton
                icon={Ban}
                tone="danger"
                busy={busy}
                onRun={() => void run(() => disableImeMapping(id!), "نگاشت غیرفعال شد.")}
                confirm={{
                  title: "غیرفعال کردن نگاشت",
                  description:
                    "معاملات این تولیدکننده دیگر به این شرکت نسبت داده نمی‌شوند تا نگاشت تازه‌ای ثبت شود. سابقهٔ نگاشت می‌ماند.",
                  confirmLabel: "غیرفعال کن",
                }}
              >
                غیرفعال کردن نگاشت
              </ActionButton>
            )}
          </div>

          {detail.products.length > 0 && (
            <div className="space-y-2">
              <p className="text-sm font-semibold text-slate-900">کالاها (۹۰ روز اخیر)</p>
              <Table>
                <TableHeader>
                  <TableRow>
                    <OpsHead>نماد</OpsHead>
                    <OpsHead>کالا</OpsHead>
                    <OpsHead numeric>ارزش فروش</OpsHead>
                    <OpsHead>آخرین معامله</OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {detail.products.map((product) => (
                    <TableRow key={product.symbol}>
                      <TableCell className={`${opsCell} font-mono text-xs`} dir="ltr">
                        {product.symbol}
                      </TableCell>
                      <TableCell className={opsCell}>{product.goodsName ?? "—"}</TableCell>
                      <TableCell className={opsNumericCell}>
                        {faBillionToman(product.soldValueThousandRial)}
                      </TableCell>
                      <TableCell className={opsCell}>{faDate(product.lastTradeDate)}</TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          )}

          <div className="space-y-2">
            <p className="text-sm font-semibold text-slate-900">نام‌ها</p>
            <ul className="space-y-1 text-xs text-slate-700">
              {detail.names.map((name) => (
                <li key={name.normalizedName} className="flex items-center justify-between gap-2">
                  <span>{name.sourceName}</span>
                  <FlagValue value={name.accepted} on="پذیرفته" off="در انتظار بررسی" />
                </li>
              ))}
            </ul>
          </div>

          {(detail.mappings.length > 0 || detail.reviews.length > 0) && (
            <div className="space-y-2">
              <p className="text-sm font-semibold text-slate-900">سابقه</p>
              <ul className="space-y-1.5 text-xs leading-5 text-slate-600">
                {detail.mappings.map((mapping) => (
                  <li key={mapping.id}>
                    نگاشت به {mapping.company.companySymbol ?? mapping.company.name} توسط{" "}
                    {mapping.mappedBy} (<DateTimeText value={mapping.mappedAt} />)
                    {!mapping.isActive && mapping.updatedBy && (
                      <>
                        {" "}
                        · غیرفعال توسط {mapping.updatedBy} (
                        <DateTimeText value={mapping.updatedAt} />)
                      </>
                    )}
                  </li>
                ))}
                {detail.reviews.map((review) => (
                  <li key={review.at}>
                    بررسی «
                    {review.decision === "SameProducer" ? "همان تولیدکننده" : "تولیدکنندهٔ دیگر"}»
                    توسط {review.actor} (<DateTimeText value={review.at} />)
                    {review.note ? ` · ${review.note}` : ""}
                  </li>
                ))}
              </ul>
            </div>
          )}
        </>
      )}
    </DetailSheet>
  );
}

/** Producers whose name matches exactly one company row; ticked rows become normal manual mappings. */
function BulkTab() {
  const [items, setItems] = useState<ImeBulkSuggestion[] | null>(null);
  const [selected, setSelected] = useState<Set<string>>(new Set());
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  const load = useCallback(async () => {
    setError(null);
    try {
      const rows = await listImeBulkSuggestions();
      setItems(rows);
      setSelected(new Set());
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const toggle = (id: string) =>
    setSelected((current) => {
      const next = new Set(current);
      if (next.has(id)) next.delete(id);
      else next.add(id);
      return next;
    });

  const allSelected = !!items?.length && selected.size === items.length;

  const apply = async () => {
    if (!items) return;
    const chosen = items
      .filter((item) => selected.has(item.producer.id))
      .map((item) => ({ producerId: item.producer.id, companyId: item.company.companyId }));
    setBusy(true);
    setError(null);
    setNotice(null);
    let done = 0;
    let failed = 0;
    let trades = 0;
    try {
      for (let start = 0; start < chosen.length; start += IME_BULK_MAPPING_LIMIT) {
        const result = await bulkMapImeProducers(
          chosen.slice(start, start + IME_BULK_MAPPING_LIMIT),
        );
        done += result.done;
        failed += result.failed;
        trades += result.results.reduce((sum, row) => sum + row.reResolvedTrades, 0);
      }
      setNotice(
        `${faNumber(done)} نگاشت ثبت شد و ${faNumber(trades)} معامله به شرکت‌ها نسبت داده شد.` +
          (failed
            ? ` ${faNumber(failed)} مورد ثبت نشد (مثلاً نام تولیدکننده در این فاصله تغییر کرده است).`
            : ""),
      );
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusy(false);
      await load();
    }
  };

  return (
    <SectionCard
      title="تأیید گروهی نگاشت‌ها"
      description="تولیدکنندگان بدون نگاشتی که نامشان دقیقاً با یک شرکت می‌خواند. ردیف‌های درست را تیک بزنید؛ هر کدام مثل نگاشت دستی با نام شما ثبت می‌شود و بعداً از تب «تولیدکنندگان» قابل غیرفعال کردن است."
      flush
      actions={
        <ActionButton
          icon={CheckCheck}
          variant="default"
          busy={busy}
          disabled={selected.size === 0}
          onRun={() => void apply()}
          confirm={{
            title: "تأیید نگاشت‌ها",
            description: `${faNumber(selected.size)} تولیدکننده به شرکت پیشنهادی نگاشت می‌شوند و معاملاتشان به آن شرکت نسبت داده می‌شود.`,
            confirmLabel: "تأیید",
          }}
        >
          تأیید {faNumber(selected.size)} نگاشت
        </ActionButton>
      }
    >
      {notice && (
        <div className="p-4">
          <Notice tone="success">{notice}</Notice>
        </div>
      )}
      {error && (
        <div className="p-4">
          <ErrorText>{error}</ErrorText>
        </div>
      )}
      {items === null && !error && (
        <div className="p-4">
          <LoadingBlocks count={2} />
        </div>
      )}
      {items && items.length === 0 && (
        <EmptyState icon={CheckCheck} title="پیشنهاد تک‌گزینه‌ای نمانده است">
          بقیهٔ تولیدکنندگان یا پیشنهادی ندارند یا چند پیشنهاد دارند؛ آن‌ها را از تب «تولیدکنندگان»
          نگاشت کنید.
        </EmptyState>
      )}
      {items && items.length > 0 && (
        <Table>
          <TableHeader>
            <TableRow>
              <OpsHead className="w-10">
                <input
                  type="checkbox"
                  aria-label="انتخاب همه"
                  checked={allSelected}
                  onChange={() =>
                    setSelected(
                      allSelected ? new Set() : new Set(items.map((item) => item.producer.id)),
                    )
                  }
                />
              </OpsHead>
              <OpsHead>تولیدکننده</OpsHead>
              <OpsHead>شرکت پیشنهادی</OpsHead>
              <OpsHead numeric>فروش ۹۰ روز</OpsHead>
            </TableRow>
          </TableHeader>
          <TableBody>
            {items.map(({ producer, company }) => (
              <TableRow key={producer.id}>
                <TableCell className={opsCell}>
                  <input
                    type="checkbox"
                    aria-label={`انتخاب ${producer.displayName}`}
                    checked={selected.has(producer.id)}
                    onChange={() => toggle(producer.id)}
                  />
                </TableCell>
                <TableCell className={opsCell}>
                  {producer.displayName}
                  <span className="ms-2 font-mono text-[11px] text-slate-400" dir="ltr">
                    {producer.code}
                  </span>
                </TableCell>
                <TableCell className={opsCell}>
                  <span className="font-medium">
                    {company.companySymbol ?? company.tseSymbol ?? "—"}
                  </span>{" "}
                  · {company.name}
                  <span className="ms-2 text-[11px] text-slate-400" dir="ltr">
                    {company.providerName}
                  </span>
                </TableCell>
                <TableCell className={opsNumericCell}>
                  {faBillionToman(producer.soldValueLast90DaysThousandRial)}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      )}
    </SectionCard>
  );
}

function MarketSelect({
  value,
  onChange,
}: {
  value: ImeMarket;
  onChange: (market: ImeMarket) => void;
}) {
  return (
    <select
      aria-label="بازار"
      value={value}
      onChange={(event) => onChange(event.target.value as ImeMarket)}
      className="h-9 rounded-md border border-slate-200 bg-white px-2 text-sm"
    >
      <option value="Physical">{MARKET_LABEL.Physical}</option>
      <option value="Export">{MARKET_LABEL.Export}</option>
    </select>
  );
}

function CoverageTab() {
  const [data, setData] = useState<ImeCoverage | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);
  const [from, setFrom] = useState("");
  const [to, setTo] = useState("");
  const [backfillFrom, setBackfillFrom] = useState("");
  const [importMarket, setImportMarket] = useState<ImeMarket>("Physical");
  const [backfillMarket, setBackfillMarket] = useState<ImeMarket>("Physical");

  const load = useCallback(async () => {
    setError(null);
    try {
      setData(await getImeCoverage());
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const activeRun = data?.coverage.backfillRuns.find(
    (run) => run.status === "Running" || run.status === "CancelRequested",
  );

  // Poll while a backfill run is active.
  useEffect(() => {
    if (!activeRun) return;
    const timer = setTimeout(() => void load(), 10_000);
    return () => clearTimeout(timer);
  }, [activeRun, load]);

  const act = async (action: () => Promise<string>) => {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      setNotice(await action());
      await load();
    } catch (caught) {
      setError(describeTechnicalDataError(caught));
    } finally {
      setBusy(false);
    }
  };

  const toEnglishDigits = (value: string) =>
    value.trim().replace(/[۰-۹]/g, (digit) => String("۰۱۲۳۴۵۶۷۸۹".indexOf(digit)));

  const runImport = () =>
    act(async () => {
      const start = toEnglishDigits(from);
      const result = await importImeTrades(start, toEnglishDigits(to) || start, importMarket);
      return `${MARKET_LABEL[importMarket]}: ${faNumber(result.counts.rowsReceived)} ردیف خوانده شد، ${faNumber(result.counts.rowsInserted)} ردیف تازه، ${faNumber(result.counts.rowsExisting)} ردیف از قبل بود.`;
    });

  const runBackfill = () =>
    act(async () => {
      const value = toEnglishDigits(backfillFrom).replace("/", "");
      const response = (await startImeBackfill(
        value ? Number(value) : undefined,
        backfillMarket,
      )) as {
        note?: string | null;
      };
      return response?.note
        ? "بک‌فیل ثبت شد، ولی کلید IME_TRADES_BACKFILL_ENABLED خاموش است و Worker آن را اجرا نمی‌کند."
        : `بک‌فیل ${MARKET_LABEL[backfillMarket]} ثبت شد؛ Worker ماه‌ها را از جدید به قدیم می‌خواند.`;
    });

  if (error && !data) return <ErrorText>{error}</ErrorText>;
  if (!data) return <LoadingBlocks count={3} />;
  const { coverage } = data;

  return (
    <div className="space-y-4">
      {!data.scheduleEnabled && (
        <Notice tone="warning">
          خواندن زمان‌بندی‌شده خاموش است (IME_TRADES_ENABLED). خواندن دستی و بک‌فیل از این صفحه کار
          می‌کنند.
        </Notice>
      )}
      {notice && <Notice tone="success">{notice}</Notice>}
      {error && <ErrorText>{error}</ErrorText>}

      <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
        <StatTile
          label="بازهٔ داده"
          value={coverage.firstTradeDate ? faDate(coverage.lastTradeDate) : "—"}
          hint={
            coverage.firstTradeDate ? `از ${faDate(coverage.firstTradeDate)}` : "هنوز داده‌ای نیست"
          }
        />
        <StatTile label="ردیف معامله" value={faNumber(coverage.totalTrades)} />
        <StatTile
          label="تولیدکننده"
          value={faNumber(coverage.producers)}
          hint={`${faNumber(coverage.mappedProducers)} نگاشت‌شده`}
        />
        <StatTile
          label="نام متفاوت"
          value={faNumber(coverage.conflictProducers)}
          tone={coverage.conflictProducers > 0 ? "danger" : "neutral"}
          hint={`آخرین روز زمان‌بندی‌شده: ${faDate(coverage.lastSuccessfulScheduledDay)}`}
        />
      </div>

      <div className="grid gap-4 lg:grid-cols-2">
        <SectionCard
          title="خواندن دستی"
          description={`تاریخ شمسی مثل ۱۴۰۵/۰۹/۲۲؛ حداکثر ۳۱ روز. خواندن خودکار: عصر ${faDigits(data.afternoonRead)} و صبح ${faDigits(data.morningRead)} (وقت تهران).`}
        >
          <form
            className="flex flex-wrap items-center gap-2"
            onSubmit={(event) => {
              event.preventDefault();
              void runImport();
            }}
          >
            <MarketSelect value={importMarket} onChange={setImportMarket} />
            <Input
              aria-label="از تاریخ"
              placeholder="از ۱۴۰۵/۰۹/۰۱"
              value={from}
              onChange={(event) => setFrom(event.target.value)}
              className="h-9 w-36"
              dir="ltr"
            />
            <Input
              aria-label="تا تاریخ"
              placeholder="تا (اختیاری)"
              value={to}
              onChange={(event) => setTo(event.target.value)}
              className="h-9 w-36"
              dir="ltr"
            />
            <Button type="submit" size="sm" className="h-9" disabled={busy || !from.trim()}>
              <Download aria-hidden="true" className="size-4" />
              بخوان
            </Button>
          </form>
        </SectionCard>

        <SectionCard
          title="بک‌فیل ماهانه"
          description={`از ماه داده‌شده (پیش‌فرض ماه قبل) تا ابتدای بازه، ماه به ماه، بیرون از ساعت معاملات. کلید Worker: ${data.backfillEnabled ? "روشن" : "خاموش"}.`}
        >
          {activeRun ? (
            <div className="flex flex-wrap items-center justify-between gap-3">
              <div className="text-sm text-slate-700">
                {statusBadge(BACKFILL_RUN_STATUS, activeRun.status)}{" "}
                {MARKET_LABEL[activeRun.market ?? "Physical"]}: {faNumber(activeRun.monthsDone)} ماه
                خوانده‌شده، {faNumber(activeRun.monthsRemaining)} ماه مانده
              </div>
              <ActionButton
                icon={Square}
                tone="danger"
                busy={busy}
                disabled={activeRun.status === "CancelRequested"}
                onRun={() =>
                  void act(async () => {
                    await cancelImeBackfill(activeRun.id);
                    return "درخواست توقف ثبت شد.";
                  })
                }
              >
                توقف
              </ActionButton>
            </div>
          ) : (
            <form
              className="flex flex-wrap items-center gap-2"
              onSubmit={(event) => {
                event.preventDefault();
                void runBackfill();
              }}
            >
              <MarketSelect value={backfillMarket} onChange={setBackfillMarket} />
              <Input
                aria-label="ماه شروع"
                placeholder="ماه شروع ۱۴۰۵/۰۸"
                value={backfillFrom}
                onChange={(event) => setBackfillFrom(event.target.value)}
                className="h-9 w-40"
                dir="ltr"
              />
              <Button type="submit" size="sm" className="h-9" disabled={busy}>
                <Play aria-hidden="true" className="size-4" />
                شروع بک‌فیل
              </Button>
            </form>
          )}
        </SectionCard>
      </div>

      <SectionCard
        title="روزهای اخیر"
        flush
        actions={
          <ActionButton icon={RefreshCw} busy={busy} onRun={() => void load()}>
            تازه‌سازی
          </ActionButton>
        }
      >
        {coverage.lastDays.length === 0 ? (
          <EmptyState icon={Warehouse} title="هنوز روزی خوانده نشده است" />
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>روز</OpsHead>
                <OpsHead numeric>ردیف</OpsHead>
                <OpsHead numeric>ردیف فروخته</OpsHead>
                <OpsHead numeric>ارزش فروش</OpsHead>
                <OpsHead numeric>ارزش نگاشت‌شده</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {coverage.lastDays.map((day) => (
                <TableRow key={day.tradeDate}>
                  <TableCell className={opsCell}>{faDate(day.tradeDate)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(day.rows)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(day.soldRows)}</TableCell>
                  <TableCell className={opsNumericCell}>
                    {faBillionToman(day.soldValueThousandRial)}
                  </TableCell>
                  <TableCell className={opsNumericCell}>
                    {faBillionToman(day.mappedValueThousandRial)}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </SectionCard>

      <SectionCard
        title="درخواست‌های خواندن"
        description="سی درخواست اخیر، زمان‌بندی‌شده و دستی."
        flush
      >
        {coverage.recentRequests.length === 0 ? (
          <EmptyState icon={Download} title="درخواستی ثبت نشده است" />
        ) : (
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>زمان</OpsHead>
                <OpsHead>بازار</OpsHead>
                <OpsHead>نوع</OpsHead>
                <OpsHead>بازه</OpsHead>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead numeric>دریافت</OpsHead>
                <OpsHead numeric>تازه</OpsHead>
                <OpsHead numeric>رد</OpsHead>
                <OpsHead numeric>ناهمخوان</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {coverage.recentRequests.map((request) => (
                <TableRow key={request.id} title={request.error ?? undefined}>
                  <TableCell className={opsCell}>
                    <DateTimeText value={request.startedAt} />
                  </TableCell>
                  <TableCell className={opsCell}>
                    {MARKET_LABEL[request.market ?? "Physical"]}
                  </TableCell>
                  <TableCell className={opsCell}>
                    {REQUEST_KIND[request.kind] ?? request.kind}
                  </TableCell>
                  <TableCell className={opsCell}>
                    {request.from === request.to
                      ? faDate(request.from)
                      : `${faDate(request.from)} تا ${faDate(request.to)}`}
                  </TableCell>
                  <TableCell className={opsCell}>
                    {statusBadge(REQUEST_STATUS, request.status)}
                  </TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(request.rowsReceived)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(request.rowsInserted)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(request.rowsRejected)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(request.mismatchRows)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        )}
      </SectionCard>

      <div className="grid gap-4 lg:grid-cols-2">
        <SectionCard title="ماه‌های بک‌فیل" flush>
          {coverage.backfillMonths.length === 0 ? (
            <EmptyState icon={Play} title="بک‌فیلی اجرا نشده است" />
          ) : (
            <div className="max-h-96 overflow-y-auto">
              <Table>
                <TableHeader>
                  <TableRow>
                    <OpsHead>ماه</OpsHead>
                    <OpsHead>بازار</OpsHead>
                    <OpsHead>وضعیت</OpsHead>
                    <OpsHead numeric>تلاش</OpsHead>
                    <OpsHead numeric>ردیف تازه</OpsHead>
                  </TableRow>
                </TableHeader>
                <TableBody>
                  {coverage.backfillMonths.map((month) => (
                    <TableRow
                      key={`${month.market ?? "Physical"}-${month.yearMonth}`}
                      title={month.error ?? undefined}
                    >
                      <TableCell className={opsCell}>{yearMonthLabel(month.yearMonth)}</TableCell>
                      <TableCell className={opsCell}>
                        {MARKET_LABEL[month.market ?? "Physical"]}
                      </TableCell>
                      <TableCell className={opsCell}>
                        {statusBadge(BACKFILL_MONTH_STATUS, month.status)}
                      </TableCell>
                      <TableCell className={opsNumericCell}>{faNumber(month.attempts)}</TableCell>
                      <TableCell className={opsNumericCell}>
                        {faNumber(month.rowsInserted)}
                      </TableCell>
                    </TableRow>
                  ))}
                </TableBody>
              </Table>
            </div>
          )}
        </SectionCard>

        <SectionCard
          title="تولیدکنندگان پرفروش بدون نگاشت"
          description="اول این‌ها را در تب «تولیدکنندگان» نگاشت کنید."
          flush
        >
          {coverage.topUnmappedProducers.length === 0 ? (
            <EmptyState icon={Link2} title="تولیدکنندهٔ پرفروش بدون نگاشتی نیست" />
          ) : (
            <Table>
              <TableHeader>
                <TableRow>
                  <OpsHead>تولیدکننده</OpsHead>
                  <OpsHead numeric>فروش ۹۰ روز</OpsHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {coverage.topUnmappedProducers.map((item) => (
                  <TableRow key={item.id}>
                    <TableCell className={opsCell}>
                      {item.displayName}
                      <span className="ms-2 font-mono text-[11px] text-slate-400" dir="ltr">
                        {item.code}
                      </span>
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faBillionToman(item.soldValueLast90DaysThousandRial)}
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          )}
        </SectionCard>
      </div>

      {coverage.backfillRuns.length > 0 && (
        <SectionCard title="اجراهای بک‌فیل" flush>
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>درخواست</OpsHead>
                <OpsHead>بازه</OpsHead>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead numeric>ماه خوانده</OpsHead>
                <OpsHead numeric>ماه ناموفق</OpsHead>
                <OpsHead numeric>ردیف تازه</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {coverage.backfillRuns.map((run) => (
                <TableRow key={run.id} title={run.error ?? undefined}>
                  <TableCell className={opsCell}>
                    {run.requestedBy} · <DateTimeText value={run.requestedAt} />
                  </TableCell>
                  <TableCell className={opsCell}>
                    {yearMonthLabel(run.fromYearMonth)} تا {yearMonthLabel(run.toYearMonth)}
                  </TableCell>
                  <TableCell className={opsCell}>
                    {statusBadge(BACKFILL_RUN_STATUS, run.status)}
                  </TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(run.monthsDone)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(run.monthsFailed)}</TableCell>
                  <TableCell className={opsNumericCell}>{faNumber(run.rowsInserted)}</TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </SectionCard>
      )}
    </div>
  );
}
