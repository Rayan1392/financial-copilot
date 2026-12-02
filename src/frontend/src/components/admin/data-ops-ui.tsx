import { useId, useState } from "react";
import {
  AlertCircle,
  AlertTriangle,
  CheckCircle2,
  Info,
  LoaderCircle,
  type LucideIcon,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/components/ui/alert-dialog";
import {
  Sheet,
  SheetContent,
  SheetDescription,
  SheetHeader,
  SheetTitle,
} from "@/components/ui/sheet";
import { TableHead } from "@/components/ui/table";
import { opsDateTime, runStatusLabel, type OpsTone } from "./data-ops-labels";

// Change 055 data-operations-redesign: building blocks shared by the «عملیات داده» pages, in the admin console's
// light slate look (the shell renders them inside `.light`).

const toneBadge: Record<OpsTone, string> = {
  success: "bg-emerald-50 text-emerald-700 ring-emerald-600/20",
  danger: "bg-rose-50 text-rose-700 ring-rose-600/20",
  warning: "bg-amber-50 text-amber-800 ring-amber-600/25",
  running: "bg-sky-50 text-sky-700 ring-sky-600/20",
  info: "bg-indigo-50 text-indigo-700 ring-indigo-600/20",
  neutral: "bg-slate-100 text-slate-600 ring-slate-500/20",
};
const toneDot: Record<OpsTone, string> = {
  success: "bg-emerald-500",
  danger: "bg-rose-500",
  warning: "bg-amber-500",
  running: "bg-sky-500 animate-pulse motion-reduce:animate-none",
  info: "bg-indigo-500",
  neutral: "bg-slate-400",
};
const toneValue: Record<OpsTone, string> = {
  success: "text-emerald-700",
  danger: "text-rose-700",
  warning: "text-amber-700",
  running: "text-sky-700",
  info: "text-indigo-700",
  neutral: "text-slate-900",
};

export function PageHeader({
  icon: Icon,
  title,
  description,
  actions,
}: {
  icon: LucideIcon;
  title: string;
  description?: React.ReactNode;
  actions?: React.ReactNode;
}) {
  return (
    <div className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
      <div className="flex min-w-0 items-start gap-3">
        <div className="flex size-10 shrink-0 items-center justify-center rounded-xl bg-emerald-50 text-emerald-700 ring-1 ring-emerald-600/15">
          <Icon aria-hidden="true" className="size-5" />
        </div>
        <div className="min-w-0">
          <h1 className="text-lg font-bold tracking-tight text-slate-900 sm:text-xl">{title}</h1>
          {description && (
            <p className="mt-1 max-w-3xl text-sm leading-6 text-slate-500">{description}</p>
          )}
        </div>
      </div>
      {actions && <div className="flex shrink-0 flex-wrap items-center gap-2">{actions}</div>}
    </div>
  );
}

export function SectionCard({
  title,
  description,
  actions,
  children,
  flush = false,
}: {
  title: string;
  description?: React.ReactNode;
  actions?: React.ReactNode;
  children: React.ReactNode;
  /** No inner padding, for a table that runs edge to edge. */
  flush?: boolean;
}) {
  const headingId = useId();
  return (
    <section
      aria-labelledby={headingId}
      className="min-w-0 overflow-hidden rounded-2xl border border-slate-200/90 bg-white shadow-sm shadow-slate-900/[0.03]"
    >
      <div className="flex flex-wrap items-center justify-between gap-3 border-b border-slate-100 px-4 py-3.5 sm:px-5">
        <div className="min-w-0">
          <h2 id={headingId} className="text-sm font-bold text-slate-900">
            {title}
          </h2>
          {description && <p className="mt-0.5 text-xs leading-5 text-slate-500">{description}</p>}
        </div>
        {actions && <div className="flex flex-wrap items-center gap-2">{actions}</div>}
      </div>
      <div className={flush ? "min-w-0" : "min-w-0 p-4 sm:p-5"}>{children}</div>
    </section>
  );
}

export function StatTile({
  label,
  value,
  tone = "neutral",
  hint,
}: {
  label: string;
  value: React.ReactNode;
  tone?: OpsTone;
  hint?: React.ReactNode;
}) {
  return (
    <div className="min-w-0 rounded-xl border border-slate-200/90 bg-white px-4 py-3 shadow-sm shadow-slate-900/[0.02]">
      <p className="text-xs font-medium text-slate-500">{label}</p>
      <p className={`mt-1 truncate text-xl font-bold tabular-nums ${toneValue[tone]}`}>{value}</p>
      {hint && <p className="mt-0.5 truncate text-[11px] text-slate-400">{hint}</p>}
    </div>
  );
}

/** A Persian label with a coloured dot; any label and tone may be given, the raw code goes in the tooltip. */
export function ToneBadge({
  tone,
  children,
  title,
}: {
  tone: OpsTone;
  children: React.ReactNode;
  title?: string;
}) {
  return (
    <span
      title={title}
      className={`inline-flex items-center gap-1.5 whitespace-nowrap rounded-full px-2 py-0.5 text-xs font-medium ring-1 ring-inset ${toneBadge[tone]}`}
    >
      <span aria-hidden="true" className={`size-1.5 rounded-full ${toneDot[tone]}`} />
      {children}
    </span>
  );
}

export function RunStatusBadge({ status }: { status: string | null | undefined }) {
  const { label, tone, code } = runStatusLabel(status);
  return (
    <ToneBadge tone={tone} title={code || undefined}>
      {label}
    </ToneBadge>
  );
}

/** Jalali Tehran time; the UTC time is in the tooltip (OQ-318). */
export function DateTimeText({ value }: { value: string | null | undefined }) {
  const { text, title } = opsDateTime(value);
  return (
    <span title={title} className="whitespace-nowrap tabular-nums">
      {text}
    </span>
  );
}

/** Table header aligned like its cells: text at the start, numbers at the end (shadcn defaults to `text-left`). */
export function OpsHead({
  numeric = false,
  className = "",
  children,
}: {
  numeric?: boolean;
  className?: string;
  children?: React.ReactNode;
}) {
  return (
    <TableHead
      className={`h-10 whitespace-nowrap bg-slate-50/80 px-3 text-xs font-semibold text-slate-500 ${numeric ? "text-end" : "text-start"} ${className}`}
    >
      {children}
    </TableHead>
  );
}

export const opsCell = "px-3 py-2.5 text-start text-sm text-slate-700";
export const opsNumericCell = "px-3 py-2.5 text-end text-sm tabular-nums text-slate-700";

const noticeStyle = {
  error: { box: "border-rose-200 bg-rose-50 text-rose-800", icon: AlertCircle },
  success: { box: "border-emerald-200 bg-emerald-50 text-emerald-800", icon: CheckCircle2 },
  warning: { box: "border-amber-200 bg-amber-50 text-amber-900", icon: AlertTriangle },
  info: { box: "border-sky-200 bg-sky-50 text-sky-900", icon: Info },
  running: { box: "border-sky-200 bg-sky-50 text-sky-900", icon: LoaderCircle },
} as const;

export function Notice({
  tone,
  children,
  action,
}: {
  tone: keyof typeof noticeStyle;
  children: React.ReactNode;
  action?: React.ReactNode;
}) {
  const { box, icon: Icon } = noticeStyle[tone];
  return (
    <div
      role={tone === "error" ? "alert" : "status"}
      className={`flex items-start gap-2.5 rounded-xl border px-4 py-3 text-sm leading-6 ${box}`}
    >
      <Icon
        aria-hidden="true"
        className={`mt-1 size-4 shrink-0 ${tone === "running" ? "animate-spin motion-reduce:animate-none" : ""}`}
      />
      <div className="min-w-0 flex-1 break-words">{children}</div>
      {action && <div className="shrink-0">{action}</div>}
    </div>
  );
}

export function EmptyState({
  icon: Icon,
  title,
  children,
}: {
  icon: LucideIcon;
  title: string;
  children?: React.ReactNode;
}) {
  return (
    <div className="flex flex-col items-center justify-center gap-2 px-6 py-10 text-center">
      <div className="flex size-11 items-center justify-center rounded-2xl bg-slate-100 text-slate-500">
        <Icon aria-hidden="true" className="size-5" />
      </div>
      <p className="text-sm font-semibold text-slate-700">{title}</p>
      {children && <div className="max-w-md text-xs leading-6 text-slate-500">{children}</div>}
    </div>
  );
}

export function LoadingBlocks({ count = 3 }: { count?: number }) {
  return (
    <div className="space-y-4" role="status" aria-label="در حال بارگذاری">
      {Array.from({ length: count }, (_, i) => (
        <div
          key={i}
          className="h-24 animate-pulse rounded-2xl bg-slate-200/60 motion-reduce:animate-none"
        />
      ))}
    </div>
  );
}

/** A button that runs an action; with `confirm`, it first asks in a dialog that says what will happen. */
export function ActionButton({
  children,
  onRun,
  busy = false,
  disabled = false,
  icon: Icon,
  variant = "outline",
  tone = "default",
  confirm,
}: {
  children: React.ReactNode;
  onRun: () => void;
  busy?: boolean;
  disabled?: boolean;
  icon?: LucideIcon;
  variant?: "default" | "outline" | "ghost";
  tone?: "default" | "danger";
  confirm?: { title: string; description: React.ReactNode; confirmLabel: string };
}) {
  const [open, setOpen] = useState(false);
  const toneClass =
    tone === "danger" && variant !== "default"
      ? "border-rose-200 text-rose-700 hover:bg-rose-50 hover:text-rose-800"
      : "";
  return (
    <>
      <Button
        type="button"
        size="sm"
        variant={variant}
        disabled={disabled || busy}
        aria-busy={busy || undefined}
        className={`h-9 rounded-lg ${variant === "outline" ? "border-slate-200 bg-white" : ""} ${toneClass}`}
        onClick={() => (confirm ? setOpen(true) : onRun())}
      >
        {busy ? (
          <LoaderCircle
            aria-hidden="true"
            className="size-4 animate-spin motion-reduce:animate-none"
          />
        ) : (
          Icon && <Icon aria-hidden="true" className="size-4" />
        )}
        {children}
      </Button>
      {confirm && (
        <AlertDialog open={open} onOpenChange={setOpen}>
          <AlertDialogContent dir="rtl" className="light scheme-light text-right text-slate-900">
            <AlertDialogHeader className="text-right sm:text-right">
              <AlertDialogTitle>{confirm.title}</AlertDialogTitle>
              <AlertDialogDescription className="leading-6">
                {confirm.description}
              </AlertDialogDescription>
            </AlertDialogHeader>
            <AlertDialogFooter className="gap-2 sm:justify-start sm:space-x-0">
              <AlertDialogAction
                className={tone === "danger" ? "bg-rose-600 text-white hover:bg-rose-700" : ""}
                onClick={() => {
                  setOpen(false);
                  onRun();
                }}
              >
                {confirm.confirmLabel}
              </AlertDialogAction>
              <AlertDialogCancel>انصراف</AlertDialogCancel>
            </AlertDialogFooter>
          </AlertDialogContent>
        </AlertDialog>
      )}
    </>
  );
}

/** Side panel for one row's details and error text (opens from the end side in RTL). */
export function DetailSheet({
  open,
  onOpenChange,
  title,
  description,
  children,
}: {
  open: boolean;
  onOpenChange: (open: boolean) => void;
  title: string;
  description?: string;
  children: React.ReactNode;
}) {
  return (
    <Sheet open={open} onOpenChange={onOpenChange}>
      <SheetContent
        side="left"
        dir="rtl"
        className="light scheme-light w-full overflow-y-auto bg-white text-slate-900 sm:max-w-lg"
      >
        <SheetHeader className="text-right">
          <SheetTitle>{title}</SheetTitle>
          {description && <SheetDescription>{description}</SheetDescription>}
        </SheetHeader>
        <div className="mt-5 space-y-4 text-sm">{children}</div>
      </SheetContent>
    </Sheet>
  );
}

/** Label/value rows for a detail panel. */
export function DetailList({ rows }: { rows: ReadonlyArray<readonly [string, React.ReactNode]> }) {
  return (
    <dl className="divide-y divide-slate-100 rounded-xl border border-slate-200">
      {rows.map(([label, value]) => (
        <div key={label} className="grid grid-cols-[minmax(7rem,auto)_1fr] gap-3 px-3 py-2.5">
          <dt className="text-xs text-slate-500">{label}</dt>
          <dd className="min-w-0 break-words text-sm text-slate-800">{value}</dd>
        </div>
      ))}
    </dl>
  );
}

/** Error text from a run, kept left-to-right because it is a server message. */
export function ErrorText({ children }: { children: React.ReactNode }) {
  return (
    <pre
      dir="ltr"
      className="max-h-80 overflow-auto whitespace-pre-wrap break-words rounded-xl border border-rose-200 bg-rose-50 p-3 text-left font-mono text-xs leading-5 text-rose-900"
    >
      {children}
    </pre>
  );
}

/** «بله»/«خیر» with a check or cross, for configuration flags. */
export function FlagValue({
  value,
  on = "فعال",
  off = "غیرفعال",
}: {
  value: boolean;
  on?: string;
  off?: string;
}) {
  return <ToneBadge tone={value ? "success" : "neutral"}>{value ? on : off}</ToneBadge>;
}

/** Light underline tabs for a page split into parts; the row scrolls sideways on a phone. */
export const opsTabsList =
  "flex h-auto w-full justify-start gap-1 overflow-x-auto rounded-none border-b border-slate-200 bg-transparent p-0 text-slate-500";
export const opsTabsTrigger =
  "relative -mb-px h-10 shrink-0 gap-2 rounded-none border-b-2 border-transparent px-3 text-sm font-medium text-slate-500 hover:text-slate-800 focus-visible:ring-emerald-500/40 data-[state=active]:border-emerald-600 data-[state=active]:bg-transparent data-[state=active]:text-slate-900 data-[state=active]:shadow-none";
