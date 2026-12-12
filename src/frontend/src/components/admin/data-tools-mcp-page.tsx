import { useCallback, useEffect, useState } from "react";
import { Ban, Copy, KeyRound, Plug, Plus, RefreshCw } from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { Table, TableBody, TableCell, TableHeader, TableRow } from "@/components/ui/table";
import {
  type McpCallPage,
  type McpClientView,
  type McpProfile,
  createMcpClient,
  listMcpCalls,
  listMcpClients,
  revokeMcpClient,
} from "@/integrations/financial-copilot/data-tools-admin-client";
import { type OpsTone, faNumber } from "./data-ops-labels";
import {
  MCP_OUTCOME_LABELS,
  MCP_PROFILE_LABELS,
  MCP_STATUS_LABELS,
  MCP_TOOLS,
  describeMcpError,
} from "./data-tools-mcp-format";
import {
  ActionButton,
  DateTimeText,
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

// Feature 204 phase 1: «ابزارهای داده (MCP)» — clients of the private Sapio MCP server (tokens shown once) and the
// audit of their tool calls. The pilot is private: Noavaran data is licensed.

const PAGE_SIZE = 50;

export function DataToolsMcpPage() {
  return (
    <div className="space-y-5">
      <PageHeader
        icon={Plug}
        title="ابزارهای داده (MCP)"
        description="کلاینت‌های سرور خصوصی MCP ساپیو و فراخوانی‌های آن‌ها. نمایش آزمایشی خصوصی است؛ داده‌های نوآوران مجوزدار است و نباید بیرون از نمایش استفاده شود."
      />
      <Tabs defaultValue="clients" dir="rtl">
        <TabsList className={opsTabsList}>
          <TabsTrigger value="clients" className={opsTabsTrigger}>
            کلاینت‌ها
          </TabsTrigger>
          <TabsTrigger value="calls" className={opsTabsTrigger}>
            فراخوانی‌ها
          </TabsTrigger>
        </TabsList>
        <TabsContent value="clients" className="mt-4">
          <ClientsTab />
        </TabsContent>
        <TabsContent value="calls" className="mt-4">
          <CallsTab />
        </TabsContent>
      </Tabs>
    </div>
  );
}

function ClientsTab() {
  const [clients, setClients] = useState<McpClientView[] | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [created, setCreated] = useState<{ name: string; token: string } | null>(null);
  const [busyId, setBusyId] = useState<string | null>(null);

  const load = useCallback(async () => {
    setError(null);
    try {
      setClients(await listMcpClients());
    } catch (caught) {
      setError(describeMcpError(caught));
    }
  }, []);

  useEffect(() => {
    void load();
  }, [load]);

  const revoke = async (client: McpClientView) => {
    setBusyId(client.id);
    try {
      await revokeMcpClient(client.id);
      await load();
    } catch (caught) {
      setError(describeMcpError(caught));
    } finally {
      setBusyId(null);
    }
  };

  return (
    <div className="space-y-5">
      {created && (
        <TokenNotice name={created.name} token={created.token} onClose={() => setCreated(null)} />
      )}
      <CreateClientForm
        onCreated={(name, token) => {
          setCreated({ name, token });
          void load();
        }}
      />
      <SectionCard
        title="کلاینت‌ها"
        flush
        actions={
          <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
            <RefreshCw aria-hidden="true" className="size-4" />
            تازه‌سازی
          </Button>
        }
      >
        {error && (
          <div className="p-4">
            <ErrorText>{error}</ErrorText>
          </div>
        )}
        {clients === null && !error && (
          <div className="p-4">
            <LoadingBlocks count={2} />
          </div>
        )}
        {clients?.length === 0 && (
          <EmptyState icon={KeyRound} title="هنوز کلاینتی ساخته نشده است">
            برای نمایش به نوآوران امین یک کلاینت با نمایهٔ «دموی نوآوران امین» بسازید.
          </EmptyState>
        )}
        {clients && clients.length > 0 && (
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>نام</OpsHead>
                <OpsHead>نمایه</OpsHead>
                <OpsHead>وضعیت</OpsHead>
                <OpsHead>شناسهٔ توکن</OpsHead>
                <OpsHead numeric>در دقیقه / روز / هم‌زمان</OpsHead>
                <OpsHead>انقضا</OpsHead>
                <OpsHead>آخرین استفاده</OpsHead>
                <OpsHead />
              </TableRow>
            </TableHeader>
            <TableBody>
              {clients.map((client) => {
                const status = MCP_STATUS_LABELS[client.status] ?? {
                  label: client.status,
                  tone: "neutral" as OpsTone,
                };
                return (
                  <TableRow key={client.id}>
                    <TableCell className={opsCell}>{client.name}</TableCell>
                    <TableCell className={opsCell}>
                      {MCP_PROFILE_LABELS[client.profile] ?? client.profile}
                    </TableCell>
                    <TableCell className={opsCell}>
                      <ToneBadge tone={status.tone}>{status.label}</ToneBadge>
                    </TableCell>
                    <TableCell className={`${opsCell} font-mono`} dir="ltr">
                      {client.tokenPrefix ? `${client.tokenPrefix}…` : "—"}
                    </TableCell>
                    <TableCell className={opsNumericCell}>
                      {faNumber(client.requestsPerMinute)} / {faNumber(client.callsPerDay)} /{" "}
                      {faNumber(client.maxConcurrent)}
                    </TableCell>
                    <TableCell className={opsCell}>
                      <DateTimeText value={client.expiresAt} />
                    </TableCell>
                    <TableCell className={opsCell}>
                      <DateTimeText value={client.lastUsedAt} />
                    </TableCell>
                    <TableCell className={opsCell}>
                      {client.status === "active" && (
                        <ActionButton
                          icon={Ban}
                          tone="danger"
                          busy={busyId === client.id}
                          onRun={() => void revoke(client)}
                          confirm={{
                            title: `باطل کردن «${client.name}»`,
                            description: "توکن این کلاینت بی‌درنگ از کار می‌افتد و برنمی‌گردد.",
                            confirmLabel: "باطل کن",
                          }}
                        >
                          باطل کردن
                        </ActionButton>
                      )}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
        )}
      </SectionCard>
    </div>
  );
}

function TokenNotice({
  name,
  token,
  onClose,
}: {
  name: string;
  token: string;
  onClose: () => void;
}) {
  const [copied, setCopied] = useState(false);
  return (
    <Notice
      tone="warning"
      action={
        <Button type="button" size="sm" variant="ghost" onClick={onClose}>
          بستن
        </Button>
      }
    >
      <p>
        توکن «{name}» فقط همین یک بار نمایش داده می‌شود. آن را کپی کنید و از راهی امن به گیرنده
        بدهید؛ ساپیو آن را نگه نمی‌دارد.
      </p>
      <div className="mt-2 flex flex-wrap items-center gap-2">
        <code
          dir="ltr"
          data-testid="mcp-token"
          className="break-all rounded bg-white/70 px-2 py-1 font-mono text-xs"
        >
          {token}
        </code>
        <Button
          type="button"
          size="sm"
          variant="outline"
          onClick={() => {
            void navigator.clipboard?.writeText(token).then(() => setCopied(true));
          }}
        >
          <Copy aria-hidden="true" className="size-4" />
          {copied ? "کپی شد" : "کپی"}
        </Button>
      </div>
    </Notice>
  );
}

function CreateClientForm({ onCreated }: { onCreated: (name: string, token: string) => void }) {
  const [name, setName] = useState("");
  const [profile, setProfile] = useState<McpProfile>("noavaran-demo");
  const [expiryDays, setExpiryDays] = useState("30");
  const [perMinute, setPerMinute] = useState("30");
  const [perDay, setPerDay] = useState("2000");
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<string | null>(null);

  const submit = async (event: React.FormEvent) => {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const result = await createMcpClient({
        name: name.trim(),
        profile,
        expiryDays: Number(expiryDays) || undefined,
        requestsPerMinute: Number(perMinute) || undefined,
        callsPerDay: Number(perDay) || undefined,
      });
      setName("");
      onCreated(result.client.name, result.token);
    } catch (caught) {
      setError(describeMcpError(caught));
    } finally {
      setBusy(false);
    }
  };

  const field = "flex flex-col gap-1 text-xs font-medium text-slate-600";
  return (
    <SectionCard
      title="کلاینت تازه"
      description="پیش‌فرض‌ها: ۳۰ روز اعتبار، ۳۰ درخواست در دقیقه، ۲٬۰۰۰ فراخوانی در روز."
    >
      <form
        onSubmit={(event) => void submit(event)}
        className="grid gap-3 sm:grid-cols-2 lg:grid-cols-6 lg:items-end"
      >
        <label className={`${field} lg:col-span-2`}>
          نام
          <Input
            value={name}
            onChange={(event) => setName(event.target.value)}
            maxLength={100}
            required
          />
        </label>
        <label className={field}>
          نمایه
          <select
            value={profile}
            onChange={(event) => setProfile(event.target.value as McpProfile)}
            className="h-9 rounded-md border border-slate-200 bg-white px-2 text-sm"
          >
            <option value="noavaran-demo">{MCP_PROFILE_LABELS["noavaran-demo"]}</option>
            <option value="internal-test">{MCP_PROFILE_LABELS["internal-test"]}</option>
          </select>
        </label>
        <label className={field}>
          اعتبار (روز)
          <Input
            type="number"
            min={1}
            max={365}
            value={expiryDays}
            onChange={(event) => setExpiryDays(event.target.value)}
          />
        </label>
        <label className={field}>
          در دقیقه
          <Input
            type="number"
            min={1}
            max={600}
            value={perMinute}
            onChange={(event) => setPerMinute(event.target.value)}
          />
        </label>
        <label className={field}>
          در روز
          <Input
            type="number"
            min={1}
            max={100000}
            value={perDay}
            onChange={(event) => setPerDay(event.target.value)}
          />
        </label>
        <div className="flex items-center gap-3 sm:col-span-2 lg:col-span-6">
          <Button type="submit" size="sm" disabled={busy || name.trim().length === 0}>
            <Plus aria-hidden="true" className="size-4" />
            ساخت کلاینت و توکن
          </Button>
          {error && <ErrorText>{error}</ErrorText>}
        </div>
      </form>
    </SectionCard>
  );
}

function CallsTab() {
  const [clients, setClients] = useState<McpClientView[]>([]);
  const [clientId, setClientId] = useState("");
  const [tool, setTool] = useState("");
  const [outcome, setOutcome] = useState("");
  const [page, setPage] = useState(1);
  const [data, setData] = useState<McpCallPage | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    listMcpClients()
      .then(setClients)
      .catch(() => setClients([]));
  }, []);

  const load = useCallback(async () => {
    setError(null);
    try {
      setData(await listMcpCalls({ clientId, tool, outcome, page, pageSize: PAGE_SIZE }));
    } catch (caught) {
      setError(describeMcpError(caught));
    }
  }, [clientId, tool, outcome, page]);

  useEffect(() => {
    void load();
  }, [load]);

  const select = "h-9 rounded-md border border-slate-200 bg-white px-2 text-sm";
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  return (
    <SectionCard
      title="فراخوانی‌ها"
      description="هر فراخوانی ابزار یک ردیف دارد؛ ردیف‌ها پس از ۹۰ روز پاک می‌شوند."
      flush
      actions={
        <div className="flex flex-wrap items-center gap-2">
          <select
            aria-label="کلاینت"
            value={clientId}
            onChange={(event) => {
              setClientId(event.target.value);
              setPage(1);
            }}
            className={select}
          >
            <option value="">همهٔ کلاینت‌ها</option>
            {clients.map((client) => (
              <option key={client.id} value={client.id}>
                {client.name}
              </option>
            ))}
          </select>
          <select
            aria-label="ابزار"
            value={tool}
            onChange={(event) => {
              setTool(event.target.value);
              setPage(1);
            }}
            className={select}
          >
            <option value="">همهٔ ابزارها</option>
            {MCP_TOOLS.map((name) => (
              <option key={name} value={name}>
                {name}
              </option>
            ))}
          </select>
          <select
            aria-label="نتیجه"
            value={outcome}
            onChange={(event) => {
              setOutcome(event.target.value);
              setPage(1);
            }}
            className={select}
          >
            <option value="">همهٔ نتیجه‌ها</option>
            {Object.entries(MCP_OUTCOME_LABELS).map(([code, item]) => (
              <option key={code} value={code}>
                {item.label}
              </option>
            ))}
          </select>
          <Button type="button" size="sm" variant="ghost" onClick={() => void load()}>
            <RefreshCw aria-hidden="true" className="size-4" />
            تازه‌سازی
          </Button>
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
          <LoadingBlocks count={3} />
        </div>
      )}
      {data?.items.length === 0 && <EmptyState icon={Plug} title="فراخوانی‌ای ثبت نشده است" />}
      {data && data.items.length > 0 && (
        <>
          <Table>
            <TableHeader>
              <TableRow>
                <OpsHead>زمان</OpsHead>
                <OpsHead>کلاینت</OpsHead>
                <OpsHead>ابزار</OpsHead>
                <OpsHead>نتیجه</OpsHead>
                <OpsHead numeric>ردیف</OpsHead>
                <OpsHead numeric>میلی‌ثانیه</OpsHead>
                <OpsHead>ورودی</OpsHead>
              </TableRow>
            </TableHeader>
            <TableBody>
              {data.items.map((call) => {
                const label = MCP_OUTCOME_LABELS[call.outcome] ?? {
                  label: call.outcome,
                  tone: "neutral" as OpsTone,
                };
                return (
                  <TableRow key={call.id}>
                    <TableCell className={opsCell}>
                      <DateTimeText value={call.calledAt} />
                    </TableCell>
                    <TableCell className={opsCell}>{call.clientName}</TableCell>
                    <TableCell className={`${opsCell} font-mono`} dir="ltr">
                      {call.tool}
                    </TableCell>
                    <TableCell className={opsCell}>
                      <ToneBadge tone={label.tone} title={call.errorCode ?? undefined}>
                        {label.label}
                      </ToneBadge>
                    </TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(call.rows)}</TableCell>
                    <TableCell className={opsNumericCell}>{faNumber(call.durationMs)}</TableCell>
                    <TableCell
                      className={`${opsCell} max-w-md truncate font-mono text-xs`}
                      dir="ltr"
                      title={call.argumentSummary}
                    >
                      {call.argumentSummary || "—"}
                    </TableCell>
                  </TableRow>
                );
              })}
            </TableBody>
          </Table>
          <div className="flex items-center justify-between gap-2 border-t border-slate-100 px-4 py-2 text-sm text-slate-500">
            <span>
              {faNumber(data.total)} فراخوانی · صفحهٔ {faNumber(page)} از {faNumber(pages)}
            </span>
            <div className="flex gap-2">
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={page <= 1}
                onClick={() => setPage(page - 1)}
              >
                قبلی
              </Button>
              <Button
                type="button"
                size="sm"
                variant="outline"
                disabled={page >= pages}
                onClick={() => setPage(page + 1)}
              >
                بعدی
              </Button>
            </div>
          </div>
        </>
      )}
    </SectionCard>
  );
}
