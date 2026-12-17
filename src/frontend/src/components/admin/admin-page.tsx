import { useEffect, useId, useRef, useState } from "react";
import { Link } from "@tanstack/react-router";
import {
  Building2,
  ChevronDown,
  ChevronLeft,
  ChevronRight,
  ClipboardList,
  CreditCard,
  Database,
  Factory,
  History as HistoryIcon,
  LifeBuoy,
  Landmark,
  Layers3,
  LoaderCircle,
  MessagesSquare,
  PieChart,
  Plus,
  RefreshCw,
  Search,
  Shield,
  ShieldCheck,
  SlidersHorizontal,
  TrendingUp,
  Users,
  X,
} from "lucide-react";
import { Button } from "@/components/ui/button";
import { Input } from "@/components/ui/input";
import { Textarea } from "@/components/ui/textarea";
import {
  Dialog,
  DialogContent,
  DialogDescription,
  DialogFooter,
  DialogHeader,
  DialogTitle,
} from "@/components/ui/dialog";
import { Tabs, TabsContent, TabsList, TabsTrigger } from "@/components/ui/tabs";
import { HelpReviewPage } from "@/components/admin/help-assistant/help-review-page";
import { Switch } from "@/components/ui/switch";
import {
  AdminSidebar,
  SidebarGroupHeading,
  SidebarItemContent,
} from "@/components/admin/admin-sidebar";
import { sidebarItemClass } from "@/components/admin/admin-sidebar-styles";
import { AdminCustomerChatHistory } from "@/components/admin/admin-customer-chat-history";
import { CustomerTopUpRows } from "@/components/admin/customer-credit-top-ups";
import { AdminMessageComposer, AdminMessageQueue } from "@/components/admin/admin-in-app-messages";
import { Loading, Message, Panel } from "@/components/admin/admin-ui";
import { showError } from "@/components/admin/admin-errors";
import { FinancialCopilotApiError } from "@/integrations/financial-copilot/api-client";
import { UserAnalyticsPanel } from "@/components/admin/user-analytics-panel";
import { AiConversationLogsPanel } from "@/components/admin/ai-conversation-logs-panel";
import { SemanticIntentPanel } from "@/components/admin/semantic-intent-panel";
import { TahlilAppTopUpReconciliationPanel } from "@/components/admin/tahlilapp-top-up-reconciliation-panel";
import { JalaliDateFilter } from "@/components/app/jalali-date-filter";
import { formatTehranDateTime } from "@/components/admin/ai-conversation-log-format";
import { lastTehranDays, tehranDayRangeToUtc } from "@/lib/format/tehran-day-range";
import {
  Table,
  TableBody,
  TableCell,
  TableHead,
  TableHeader,
  TableRow,
} from "@/components/ui/table";
import {
  adminApi,
  type AdminAudit,
  type AdminCapability,
  type AdminCreditAdjustment,
  type AdminCreditHistoryPage,
  type AdminCustomer360,
  type AdminPlan,
  type AdminPurchaseHistoryPage,
  type AdminRole,
  type AdminSubscription,
  type AdminTenant,
  type AdminTenantMember,
  type TahlilAppTopUpReconciliation,
  type AdminUsageLedger,
  type AdminUser,
  type AdminUserDirectoryItem,
  type AdminUserDirectoryPage,
  type AdminUserDirectoryQuery,
} from "@/integrations/financial-copilot/admin-client";
import {
  adminPermissions,
  hasPermission,
} from "@/integrations/financial-copilot/admin-permissions";
import type { AuthUser } from "@/integrations/financial-copilot/auth";

type AdminTab =
  | "messages"
  | "users"
  | "user-analytics"
  | "ai-logs"
  | "semantic-intent"
  | "help-assistant"
  | "roles"
  | "tenants"
  | "billing"
  | "audits";
const splitCsv = (value: string) =>
  value
    .split(",")
    .map((item) => item.trim())
    .filter(Boolean);

const permissionLabels: Record<string, { label: string; description: string }> = {
  "AiQuery.FinancialComparison": {
    label: "اجرای مقایسه مالی نمادها",
    description: "مقایسه شاخص‌ها و اطلاعات مالی چند نماد در کنار هم.",
  },
  "AiQuery.Scanner": {
    label: "غربال‌گری و فیلتر سهام",
    description: "یافتن نمادها با اجرای شرط‌ها و فیلترهای مالی.",
  },
  "AiQuery.StockAnalysis": {
    label: "دریافت تحلیل سهام",
    description: "پرس‌وجو درباره تحلیل جامع و وضعیت نمادها.",
  },
  "ComprehensiveAnalysis.FullText": {
    label: "متن کامل تحلیل جامع",
    description: "نمایش متن کامل آخرین تحلیل تحلیل‌اپ در پاسخ به «تحلیل جامع» به‌جای پیش‌نمایش.",
  },
  "MarketPulse.Read": {
    label: "مشاهده نبض بازار",
    description: "خواندن خلاصه شاخص‌ها و وضعیت بازار.",
  },
  "Notifications.Telegram": {
    label: "استفاده از اعلان‌های تلگرام",
    description: "دسترسی به قابلیت دریافت و ارسال اعلان از مسیر تلگرام.",
  },
  "Radar.Symbols": {
    label: "رصد نمادها در رادار",
    description: "مشاهده قابلیت‌های رادار برای پیگیری نمادها.",
  },
  "Reports.Read": {
    label: "مشاهده گزارش‌ها",
    description: "خواندن گزارش‌های مالی و تحلیلی در دسترس.",
  },
  "Tracker.Rules": {
    label: "مدیریت قوانین رهگیری",
    description: "ساخت و مدیریت قوانین رهگیری و هشدارها.",
  },
  "Watchlist.Symbols": {
    label: "مدیریت فهرست نمادهای پیگیری",
    description: "مشاهده و مدیریت نمادهای ذخیره‌شده در فهرست پیگیری.",
  },
};

permissionLabels[adminPermissions.messagesSend] = {
  label: "ارسال پیام به کاربر",
  description: "شروع یک گفتگو یا ارسال اطلاعیه از صفحهٔ کاربران.",
};
permissionLabels[adminPermissions.messagesSupport] = {
  label: "رسیدگی به پیام‌های کاربران",
  description: "مشاهده و پاسخ به گفتگوهای صف پشتیبانی.",
};
permissionLabels["Page.Disclosures"] = {
  label:
    "\u0635\u0641\u062d\u0647 \u0641\u0647\u0631\u0633\u062a \u0627\u0637\u0644\u0627\u0639\u06cc\u0647\u200c\u0647\u0627\u06cc \u0645\u0646\u062a\u0634\u0631\u0634\u062f\u0647",
  description:
    "\u062a\u0639\u06cc\u06cc\u0646 \u0645\u06cc\u200c\u06a9\u0646\u062f \u06a9\u062f\u0627\u0645 \u0637\u0631\u062d\u200c\u0647\u0627 \u0627\u0645\u06a9\u0627\u0646 \u0645\u0634\u0627\u0647\u062f\u0647 \u0641\u0647\u0631\u0633\u062a \u0627\u0637\u0644\u0627\u0639\u06cc\u0647\u200c\u0647\u0627 \u0631\u0627 \u062f\u0627\u0631\u0646\u062f.",
};

function permissionCopy(code: string) {
  return (
    permissionLabels[code] ?? {
      label: "مجوز تعریف‌شده",
      description: "شرح فارسی این مجوز هنوز ثبت نشده است.",
    }
  );
}

type AdminNavGroup = "people" | "access" | "finance";
const adminNavGroups: { id: AdminNavGroup; label: string }[] = [
  { id: "people", label: "کاربران و پشتیبانی" },
  { id: "access", label: "دسترسی و سازمان" },
  { id: "finance", label: "مالی و ممیزی" },
];
export function AdminPage({
  user,
  section,
  subTab,
  onLocationChange,
}: {
  user: AuthUser;
  /** The admin section in the URL (`?section=`); an unknown or forbidden one falls back to the first. */
  section?: string;
  /** The section's own tab in the URL (`?tab=`), used by sections that have tabs. */
  subTab?: string;
  onLocationChange?: (section: string, subTab?: string) => void;
}) {
  const navigation = [
    hasPermission(user, adminPermissions.usersRead) && {
      value: "users" as const,
      group: "people" as const,
      label: "کاربران",
      description: "جست‌وجو و مدیریت حساب‌ها",
      icon: Users,
    },
    hasPermission(user, adminPermissions.usersRead) && {
      value: "user-analytics" as const,
      group: "people" as const,
      label: "آمار کاربران",
      description: "منابع جذب و اشتراک‌ها",
      icon: TrendingUp,
    },
    hasPermission(user, adminPermissions.usersRead) && {
      value: "ai-logs" as const,
      group: "people" as const,
      label: "تاریخچه پرسش و پاسخ کاربران",
      description: "پرسش‌ها و پاسخ‌های ثبت‌شده",
      icon: HistoryIcon,
    },
    // Feature 196 task 10.1: the option question layer's turn log.
    hasPermission(user, adminPermissions.usersRead) && {
      value: "semantic-intent" as const,
      group: "people" as const,
      label: "درک پرسش اختیار",
      description: "مسیر، هزینه و تأخیر خوانش پرسش‌های اختیار",
      icon: HistoryIcon,
    },
    hasPermission(user, adminPermissions.usersRead) && {
      value: "help-assistant" as const,
      group: "people" as const,
      label: "دستیار راهنما",
      description: "پرسش‌ها، کمبودهای راهنما و وضعیت دستیار",
      icon: LifeBuoy,
    },
    hasPermission(user, adminPermissions.usersRead) &&
      hasPermission(user, adminPermissions.messagesSupport) && {
        value: "messages" as const,
        group: "people" as const,
        label: "پیام‌های کاربران",
        description: "پیگیری پاسخ‌های پشتیبانی",
        icon: MessagesSquare,
      },
    hasPermission(user, adminPermissions.rolesRead) && {
      value: "roles" as const,
      group: "access" as const,
      label: "نقش‌ها و مجوزها",
      description: "دسترسی‌های پنل",
      icon: ShieldCheck,
    },
    hasPermission(user, adminPermissions.tenantsRead) && {
      value: "tenants" as const,
      group: "access" as const,
      label: "مستاجران",
      description: "سازمان‌ها و اعضا",
      icon: Building2,
    },
    (hasPermission(user, adminPermissions.plansRead) ||
      hasPermission(user, adminPermissions.subscriptionsRead) ||
      hasPermission(user, adminPermissions.usageLedgerRead)) && {
      value: "billing" as const,
      group: "finance" as const,
      label: "اشتراک و اعتبار",
      description: "طرح‌ها، اشتراک‌ها و دفترکل",
      icon: CreditCard,
    },
    (hasPermission(user, adminPermissions.securityAuditRead) ||
      hasPermission(user, adminPermissions.billingAuditRead)) && {
      value: "audits" as const,
      group: "finance" as const,
      label: "رویدادهای ممیزی",
      description: "تغییرات ثبت‌شده در سامانه",
      icon: ClipboardList,
    },
  ].filter(Boolean) as {
    value: AdminTab;
    group: AdminNavGroup;
    label: string;
    description: string;
    icon: typeof Users;
  }[];
  // BUG-091: the data pages live on their own routes; the redesigned sidebar lost their links.
  const dataLinks = [
    hasPermission(user, adminPermissions.dataSyncManage) && {
      to: "/admin/data" as const,
      label: "نمای کلی داده‌ها",
      description: "همگام‌سازی، پایش و تطبیق",
      icon: Database,
    },
    hasPermission(user, adminPermissions.dataSyncManage) && {
      to: "/admin/fund-portfolio" as const,
      label: "پرتفوی صندوق‌ها",
      description: "ورود گزارش ماهانهٔ صندوق‌ها",
      icon: PieChart,
    },
    hasPermission(user, adminPermissions.dataSyncManage) && {
      to: "/admin/data/shareholders" as const,
      label: "سهامداران عمده",
      description: "دریافت و جست‌وجوی سهامداران عمدهٔ نمادها",
      icon: Landmark,
    },
    (hasPermission(user, adminPermissions.noavaranMonthlyBackfillExecute) ||
      hasPermission(user, adminPermissions.dataSyncManage)) && {
      to: "/admin/getCompanyId" as const,
      label: "دریافت تولید و فروش ماهانه",
      description: "گزارش ماهانهٔ شرکت‌ها",
      icon: Factory,
    },
  ].filter(Boolean) as {
    to:
      | "/admin/data"
      | "/admin/fund-portfolio"
      | "/admin/data/shareholders"
      | "/admin/getCompanyId";
    label: string;
    description: string;
    icon: typeof Users;
  }[];
  const [tab, setTabState] = useState<AdminTab>(
    () =>
      navigation.find((item) => item.value === section)?.value ?? navigation[0]?.value ?? "users",
  );
  const setTab = (next: AdminTab) => {
    setTabState(next);
    onLocationChange?.(next);
  };
  const [customerSelection, setCustomerSelection] = useState<CustomerSelection | null>(null);
  const creditAttempts = useRef<CreditAttempts>(new Map());
  const openCustomer: OpenCustomer = (identity, trigger, onUserChanged) =>
    setCustomerSelection({ identity, trigger, onUserChanged });
  const activeItem = navigation.find((item) => item.value === tab) ?? navigation[0];
  const navGroups = adminNavGroups
    .map((group) => ({ ...group, items: navigation.filter((item) => item.group === group.id) }))
    .filter((group) => group.items.length > 0);

  return (
    <div
      dir="rtl"
      className="light scheme-light min-h-screen bg-slate-50 text-slate-900 lg:min-h-0 lg:flex-1"
    >
      <div className="min-h-screen lg:grid lg:h-full lg:min-h-0 lg:grid-cols-[280px_minmax(0,1fr)]">
        {/* BUG-094: on lg the panel fills the screen under the app header; only the sidebar menu and the content scroll. */}
        <AdminSidebar subtitle="کنسول مدیریت" email={user.email}>
          <nav
            aria-label="منوی پنل مدیریت"
            className="flex gap-1 overflow-x-auto pb-1 lg:block lg:overflow-visible lg:pb-0"
          >
            {navGroups.map((group, index) => (
              // Below lg the groups dissolve into one horizontal row; on desktop each has its own heading.
              <div key={group.id} className="contents lg:block">
                <SidebarGroupHeading first={index === 0}>{group.label}</SidebarGroupHeading>
                <div className="contents lg:flex lg:flex-col lg:gap-0.5">
                  {group.items.map(({ value, label, description, icon: Icon }) => {
                    const isActive = tab === value;
                    return (
                      <button
                        key={value}
                        type="button"
                        aria-current={isActive ? "page" : undefined}
                        onClick={() => setTab(value)}
                        title={description}
                        className={sidebarItemClass(isActive)}
                      >
                        <SidebarItemContent icon={Icon} label={label} active={isActive} />
                      </button>
                    );
                  })}
                </div>
              </div>
            ))}
          </nav>

          {dataLinks.length > 0 && (
            <>
              <SidebarGroupHeading first={navGroups.length === 0}>مدیریت داده</SidebarGroupHeading>
              <nav
                aria-label="مدیریت داده"
                className="mt-1 flex gap-1 overflow-x-auto pb-1 lg:mt-0 lg:flex-col lg:gap-0.5 lg:overflow-visible lg:pb-0"
              >
                {dataLinks.map(({ to, label, description, icon: Icon }) => (
                  <Link
                    key={to}
                    to={to}
                    title={`${description} (صفحهٔ جداگانه)`}
                    className={sidebarItemClass(false)}
                  >
                    <SidebarItemContent icon={Icon} label={label} external />
                  </Link>
                ))}
              </nav>
            </>
          )}
        </AdminSidebar>

        <div className="min-w-0 lg:overflow-y-auto">
          <header className="border-b border-slate-200/80 bg-white/90 px-4 py-3 backdrop-blur sm:px-7 lg:px-10">
            <div className="mx-auto flex max-w-[1500px] items-center justify-between gap-4">
              <div>
                <p className="text-xs text-slate-500">مدیریت / {activeItem?.label}</p>
                <h1 className="mt-1 text-lg font-bold tracking-tight text-slate-900 sm:text-xl">
                  {activeItem?.label}
                </h1>
              </div>
              <div className="hidden items-center gap-2 rounded-full border border-emerald-100 bg-emerald-50 px-3 py-1.5 text-xs font-medium text-emerald-800 sm:flex">
                <span className="size-2 rounded-full bg-emerald-500" />
                نشست مدیریت فعال
              </div>
            </div>
          </header>
          <main className="mx-auto w-full max-w-[1500px] min-w-0 space-y-6 p-4 sm:p-7 lg:p-10">
            <div className="rounded-2xl border border-slate-200 bg-white px-5 py-4 shadow-sm shadow-slate-900/[0.02] sm:flex sm:items-center sm:justify-between sm:px-6">
              <div>
                <p className="text-sm font-semibold text-slate-800">
                  سلام، {user.email.split("@")[0]}
                </p>
                <p className="mt-1 text-xs text-slate-500">
                  از این بخش می‌توانید {activeItem?.description} را مدیریت کنید.
                </p>
              </div>
              <div className="mt-3 flex items-center gap-2 text-xs text-slate-500 sm:mt-0">
                <Shield className="size-4 text-emerald-600" />
                <span>دسترسی‌ها بر اساس مجوز حساب شما نمایش داده می‌شوند.</span>
              </div>
            </div>

            {tab === "users" && <UsersPanel user={user} openCustomer={openCustomer} />}
            {tab === "messages" &&
              hasPermission(user, adminPermissions.usersRead) &&
              hasPermission(user, adminPermissions.messagesSupport) && (
                <AdminMessageQueue key={`${user.tenantId}:${user.userId}`} />
              )}
            {tab === "user-analytics" && (
              <UserAnalyticsPanel
                tab={onLocationChange ? subTab : undefined}
                onTabChange={(next) => onLocationChange?.("user-analytics", next)}
                onOpenUser={openCustomer}
              />
            )}
            {tab === "ai-logs" && <AiConversationLogsPanel onOpenUser={openCustomer} />}
            {tab === "semantic-intent" && <SemanticIntentPanel />}
            {tab === "help-assistant" && (
              <HelpReviewPage
                tab={onLocationChange ? subTab : undefined}
                onTabChange={(next) => onLocationChange?.("help-assistant", next)}
                onOpenUser={openCustomer}
              />
            )}
            {tab === "roles" && <RolesPanel user={user} />}
            {tab === "tenants" && <TenantsPanel user={user} />}
            {tab === "billing" && (
              <BillingPanel user={user} creditAttempts={creditAttempts.current} />
            )}
            {tab === "audits" && <AuditsPanel user={user} />}
            {customerSelection && (
              <Customer360Dialog
                key={customerSelection.identity.userId}
                user={user}
                selection={customerSelection}
                creditAttempts={creditAttempts.current}
                onClose={() => setCustomerSelection(null)}
              />
            )}
          </main>
        </div>
      </div>
    </div>
  );
}

type AdminDialogChoice = { value: string; label: string; description?: string };
type AdminDialogField = {
  name: string;
  label: string;
  type?: "text" | "number" | "textarea" | "select" | "multiselect";
  placeholder?: string;
  initialValue?: string;
  required?: boolean;
  min?: string;
  dir?: "ltr" | "rtl";
  choices?: AdminDialogChoice[];
};
type AdminDialogConfig = {
  title: string;
  description?: string;
  confirmLabel?: string;
  danger?: boolean;
  fields: AdminDialogField[];
};
type AdminDialogRequest = {
  config: AdminDialogConfig;
  values: Record<string, string>;
  validationError?: string;
};

function useAdminDialog() {
  const [request, setRequest] = useState<AdminDialogRequest | null>(null);
  const resolver = useRef<((value: Record<string, string> | null) => void) | null>(null);

  function ask(config: AdminDialogConfig) {
    return new Promise<Record<string, string> | null>((resolve) => {
      resolver.current?.(null);
      resolver.current = resolve;
      setRequest({
        config,
        values: Object.fromEntries(
          config.fields.map((field) => [field.name, field.initialValue ?? ""]),
        ),
      });
    });
  }

  function finish(value: Record<string, string> | null) {
    resolver.current?.(value);
    resolver.current = null;
    setRequest(null);
  }

  function update(name: string, value: string) {
    setRequest((current) =>
      current
        ? { ...current, values: { ...current.values, [name]: value }, validationError: undefined }
        : current,
    );
  }

  function submit(event: React.FormEvent<HTMLFormElement>) {
    event.preventDefault();
    if (!request) return;
    const missing = request.config.fields.some(
      (field) => field.required && !request.values[field.name]?.trim(),
    );
    if (missing) {
      setRequest({ ...request, validationError: "لطفاً همه فیلدهای ضروری را تکمیل کنید." });
      return;
    }
    finish(request.values);
  }

  const dialog = (
    <Dialog open={Boolean(request)} onOpenChange={(open) => !open && finish(null)}>
      <DialogContent
        dir="rtl"
        className="light scheme-light max-h-[90vh] overflow-y-auto rounded-2xl border-slate-200 p-0 text-right shadow-2xl sm:max-w-xl"
      >
        {request && (
          <form onSubmit={submit}>
            <DialogHeader className="border-b border-slate-100 px-6 py-5 text-right">
              <DialogTitle className="text-base font-bold text-slate-900">
                {request.config.title}
              </DialogTitle>
              {request.config.description && (
                <DialogDescription className="pt-1 leading-6 text-slate-500">
                  {request.config.description}
                </DialogDescription>
              )}
            </DialogHeader>
            <div className="space-y-4 px-6 py-5">
              {request.config.fields.map((field) => {
                const value = request.values[field.name] ?? "";
                const controlClass =
                  "mt-1.5 w-full rounded-xl border-slate-200 bg-white focus-visible:ring-emerald-500";
                return (
                  <div key={field.name} className="space-y-1">
                    <label
                      className="text-sm font-medium text-slate-700"
                      htmlFor={`admin-dialog-${field.name}`}
                    >
                      {field.label}
                      {field.required && <span className="mr-1 text-rose-500">*</span>}
                    </label>
                    {field.type === "textarea" ? (
                      <Textarea
                        id={`admin-dialog-${field.name}`}
                        className={`${controlClass} min-h-24 resize-y`}
                        placeholder={field.placeholder}
                        value={value}
                        onChange={(event) => update(field.name, event.target.value)}
                        required={field.required}
                      />
                    ) : field.type === "select" ? (
                      <select
                        id={`admin-dialog-${field.name}`}
                        className={`${controlClass} h-10 px-3 text-sm`}
                        value={value}
                        onChange={(event) => update(field.name, event.target.value)}
                      >
                        {field.choices?.map((choice) => (
                          <option key={choice.value} value={choice.value}>
                            {choice.label}
                          </option>
                        ))}
                      </select>
                    ) : field.type === "multiselect" ? (
                      <div className="grid gap-2 rounded-xl border border-slate-200 bg-slate-50/70 p-3 sm:grid-cols-2">
                        {field.choices?.map((choice) => {
                          const checked = value.split(",").filter(Boolean).includes(choice.value);
                          return (
                            <label
                              key={choice.value}
                              className="flex cursor-pointer items-start gap-2 rounded-lg border border-transparent bg-white p-2.5 text-sm shadow-sm hover:border-emerald-200"
                            >
                              <input
                                type="checkbox"
                                className="mt-0.5 size-4 accent-emerald-600"
                                checked={checked}
                                onChange={(event) => {
                                  const current = value.split(",").filter(Boolean);
                                  const next = event.target.checked
                                    ? [...current, choice.value]
                                    : current.filter((item) => item !== choice.value);
                                  update(field.name, next.join(","));
                                }}
                              />
                              <span className="min-w-0">
                                <span className="block font-medium text-slate-700">
                                  {choice.label}
                                </span>
                                {choice.description && (
                                  <span className="mt-0.5 block text-xs leading-5 text-slate-500">
                                    {choice.description}
                                  </span>
                                )}
                              </span>
                            </label>
                          );
                        })}
                      </div>
                    ) : (
                      <Input
                        id={`admin-dialog-${field.name}`}
                        type={field.type === "number" ? "number" : "text"}
                        min={field.type === "number" ? field.min : undefined}
                        dir={field.dir ?? (field.type === "number" ? "ltr" : "rtl")}
                        className={controlClass}
                        placeholder={field.placeholder}
                        value={value}
                        onChange={(event) => update(field.name, event.target.value)}
                        required={field.required}
                      />
                    )}
                  </div>
                );
              })}
              {request.validationError && (
                <p role="alert" className="text-sm text-rose-700">
                  {request.validationError}
                </p>
              )}
            </div>
            <DialogFooter className="gap-2 border-t border-slate-100 bg-slate-50/70 px-6 py-4 sm:space-x-0">
              <Button
                type="button"
                variant="outline"
                className="rounded-xl"
                onClick={() => finish(null)}
              >
                انصراف
              </Button>
              <Button
                type="submit"
                variant={request.config.danger ? "destructive" : "default"}
                className="rounded-xl"
              >
                {request.config.confirmLabel ?? "ثبت تغییر"}
              </Button>
            </DialogFooter>
          </form>
        )}
      </DialogContent>
    </Dialog>
  );

  return { ask, dialog };
}

function useAdminPagination<T>(items: T[], pageSize = 10) {
  const [pageIndex, setPageIndex] = useState(0);
  const pageCount = Math.max(1, Math.ceil(items.length / pageSize));
  useEffect(() => {
    setPageIndex((current) => Math.min(current, pageCount - 1));
  }, [pageCount]);
  return {
    pageIndex,
    setPageIndex,
    pageCount,
    pageSize,
    total: items.length,
    pageItems: items.slice(pageIndex * pageSize, (pageIndex + 1) * pageSize),
    firstItem: items.length === 0 ? 0 : pageIndex * pageSize + 1,
    lastItem: Math.min((pageIndex + 1) * pageSize, items.length),
  };
}

function AdminPagination({
  pageIndex,
  pageCount,
  firstItem,
  lastItem,
  total,
  pageSize = 10,
  onPageChange,
}: {
  pageIndex: number;
  pageCount: number;
  firstItem: number;
  lastItem: number;
  total: number;
  pageSize?: number;
  onPageChange: (page: number) => void;
}) {
  return (
    <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-slate-100 pt-4 text-xs text-slate-500">
      <span>
        نمایش {firstItem} تا {lastItem} از {total} مورد · {pageSize} مورد در هر صفحه
      </span>
      <div className="flex items-center gap-2">
        <Button
          size="sm"
          variant="outline"
          className="h-8 rounded-lg px-2.5"
          disabled={pageIndex === 0}
          onClick={() => onPageChange(pageIndex - 1)}
        >
          <ChevronRight className="ml-1 size-4" /> قبلی
        </Button>
        <span className="min-w-16 text-center font-medium text-slate-600">
          صفحه {pageIndex + 1} از {pageCount}
        </span>
        <Button
          size="sm"
          variant="outline"
          className="h-8 rounded-lg px-2.5"
          disabled={pageIndex + 1 >= pageCount}
          onClick={() => onPageChange(pageIndex + 1)}
        >
          بعدی <ChevronLeft className="mr-1 size-4" />
        </Button>
      </div>
    </div>
  );
}

type UserFilterDraft = {
  status: string;
  source: string;
  provider: string;
  externalId: string;
  registeredFrom: string;
  registeredTo: string;
  lastLoginFrom: string;
  lastLoginTo: string;
  includeUsage: boolean;
  usagePeriod: string;
  questionFrom: string;
  questionTo: string;
  minimumQuestions: string;
  maximumQuestions: string;
  zeroQuestions: boolean;
  currentPlan: string;
  questionSort: string;
};

const emptyUserFilters: UserFilterDraft = {
  status: "any",
  source: "",
  provider: "",
  externalId: "",
  registeredFrom: "",
  registeredTo: "",
  lastLoginFrom: "",
  lastLoginTo: "",
  includeUsage: false,
  usagePeriod: "30",
  questionFrom: "",
  questionTo: "",
  minimumQuestions: "",
  maximumQuestions: "",
  zeroQuestions: false,
  currentPlan: "",
  questionSort: "",
};

const userStatusLabels: Record<string, string> = {
  enabled: "فعال",
  disabled: "غیرفعال",
  locked: "قفل‌شده",
};
const userSourceLabels: Record<string, string> = {
  native: "Native",
  tahlilapp: "تحلیل‌اپ",
  unknown: "نامشخص",
};
// Persian text names TahlilApp «تحلیل‌اپ» (docs/ui-copy-glossary-fa.md), as the filter options do.
const userProviderLabels: Record<string, string> = { tahlilapp: "تحلیل‌اپ", telegram: "Telegram" };
const usagePeriodLabels: Record<string, string> = {
  "30": "۳۰ روز اخیر",
  "7": "۷ روز اخیر",
  "90": "۹۰ روز اخیر",
  custom: "بازهٔ دلخواه",
};

function formatFilterDateTime(value: string) {
  const date = new Date(value);
  return Number.isNaN(date.getTime())
    ? value
    : date.toLocaleString("fa-IR", { dateStyle: "short", timeStyle: "short" });
}

function formatFilterRange(from: string, to: string) {
  return [from && `از ${formatFilterDateTime(from)}`, to && `تا ${formatFilterDateTime(to)}`]
    .filter(Boolean)
    .join(" ");
}

type UserFilterChip = { key: string; label: string; clear: Partial<UserFilterDraft> };

/** One removable chip per applied panel filter; the search text has its own field and is not a chip. */
function userFilterChips(applied: UserFilterDraft): UserFilterChip[] {
  const chips: UserFilterChip[] = [];
  if (applied.status !== "any")
    chips.push({
      key: "status",
      label: `وضعیت: ${userStatusLabels[applied.status] ?? applied.status}`,
      clear: { status: "any" },
    });
  if (applied.source)
    chips.push({
      key: "source",
      label: `منبع جذب: ${userSourceLabels[applied.source] ?? applied.source}`,
      clear: { source: "" },
    });
  if (applied.provider)
    chips.push({
      key: "provider",
      label: `حساب متصل: ${userProviderLabels[applied.provider] ?? applied.provider}`,
      clear: { provider: "" },
    });
  if (applied.externalId.trim())
    chips.push({
      key: "externalId",
      label: `شناسه تحلیل‌اپ: ${applied.externalId.trim()}`,
      clear: { externalId: "" },
    });
  if (applied.registeredFrom || applied.registeredTo)
    chips.push({
      key: "registered",
      label: `ثبت‌نام ${formatFilterRange(applied.registeredFrom, applied.registeredTo)}`,
      clear: { registeredFrom: "", registeredTo: "" },
    });
  if (applied.lastLoginFrom || applied.lastLoginTo)
    chips.push({
      key: "lastLogin",
      label: `آخرین ورود ${formatFilterRange(applied.lastLoginFrom, applied.lastLoginTo)}`,
      clear: { lastLoginFrom: "", lastLoginTo: "" },
    });
  if (applied.includeUsage) {
    const details = [usagePeriodLabels[applied.usagePeriod] ?? applied.usagePeriod];
    if (applied.zeroQuestions) details.push("بدون پرسش");
    else {
      if (applied.minimumQuestions !== "")
        details.push(`حداقل ${Number(applied.minimumQuestions).toLocaleString("fa-IR")}`);
      if (applied.maximumQuestions !== "")
        details.push(`حداکثر ${Number(applied.maximumQuestions).toLocaleString("fa-IR")}`);
    }
    if (applied.currentPlan) details.push(`طرح ${applied.currentPlan}`);
    chips.push({
      key: "usage",
      label: `پرسش‌ها: ${details.join("، ")}`,
      clear: { includeUsage: false },
    });
  }
  return chips;
}

const filterInputClass = "h-10 rounded-xl border-slate-200 bg-white";
const filterSelectClass =
  "h-10 w-full rounded-xl border border-slate-200 bg-white px-3 text-sm text-slate-900 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/50";

function FilterGroup({ title, children }: { title: string; children: React.ReactNode }) {
  return (
    <fieldset className="min-w-0">
      <legend className="mb-2.5 text-xs font-bold text-slate-700">{title}</legend>
      <div className="grid gap-3 sm:grid-cols-2 xl:grid-cols-4">{children}</div>
    </fieldset>
  );
}

function FilterField({ label, children }: { label: string; children: React.ReactNode }) {
  return (
    <label className="grid min-w-0 gap-1.5 text-xs font-medium text-slate-600">
      {label}
      {children}
    </label>
  );
}

function UsersPanel({ user, openCustomer }: { user: AuthUser; openCustomer: OpenCustomer }) {
  const { ask, dialog: actionDialog } = useAdminDialog();
  const [search, setSearch] = useState("");
  const [filters, setFilters] = useState<UserFilterDraft>(emptyUserFilters);
  // The filters of the last successful apply; the chips and the count describe these, not unsaved edits.
  const [appliedDraft, setAppliedDraft] = useState<UserFilterDraft>(emptyUserFilters);
  const [filtersOpen, setFiltersOpen] = useState(false);
  const filtersPanelId = useId();
  const setFilter = <K extends keyof UserFilterDraft>(key: K, value: UserFilterDraft[K]) =>
    setFilters((current) => ({ ...current, [key]: value }));
  const [appliedFilters, setAppliedFilters] = useState<AdminUserDirectoryQuery>({ status: "any" });
  const [directory, setDirectory] = useState<AdminUserDirectoryPage | null>(null);
  const [pageCursors, setPageCursors] = useState<(string | null)[]>([null]);
  const [pageIndex, setPageIndex] = useState(0);
  const [selectedUsers, setSelectedUsers] = useState<Map<string, AdminUserDirectoryItem>>(
    () => new Map(),
  );
  const [bulkActionLoading, setBulkActionLoading] = useState(false);
  const [loading, setLoading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const canManage = hasPermission(user, adminPermissions.usersManage);
  const canReadCredits = hasPermission(user, adminPermissions.usageLedgerRead);
  const canReadSubscriptions = hasPermission(user, adminPermissions.subscriptionsRead);
  const showingUsage = directory?.items.some((item) => item.recordedUsage != null) ?? false;
  const currentCursor = pageCursors[pageIndex] ?? null;
  const currentPageActiveUsers =
    directory?.items.filter((item) => item.status !== "disabled") ?? [];
  const allCurrentPageSelected =
    currentPageActiveUsers.length > 0 &&
    currentPageActiveUsers.every((item) => selectedUsers.has(item.userId));
  const dateFilter = (value: string) => (value ? new Date(value).toISOString() : undefined);

  async function load(cursor: string | null = currentCursor, filters = appliedFilters) {
    setLoading(true);
    setError(null);
    try {
      const nextDirectory = await adminApi.userDirectory({
        ...filters,
        pageSize: 10,
        cursor,
      });
      setDirectory(nextDirectory);
      setSelectedUsers((previous) => {
        const refreshed = new Map(previous);
        for (const item of nextDirectory.items) {
          if (item.status === "disabled") refreshed.delete(item.userId);
          else if (refreshed.has(item.userId)) refreshed.set(item.userId, item);
        }
        return refreshed;
      });
    } catch (e) {
      setError(showError(e));
    } finally {
      setLoading(false);
    }
  }
  useEffect(() => {
    void load(null);
  }, []); // eslint-disable-line react-hooks/exhaustive-deps -- load the initial admin snapshot once

  const activeChips = userFilterChips(appliedDraft);

  /** Applies `next` from page 1; returns false when the question range is invalid and nothing was requested. */
  function applyFilters(next: UserFilterDraft = filters) {
    setFilters(next);
    const query: AdminUserDirectoryQuery = {
      search: search.trim() || undefined,
      status: next.status as AdminUserDirectoryQuery["status"],
      acquisitionSource: (next.source || undefined) as AdminUserDirectoryQuery["acquisitionSource"],
      linkedProvider: (next.provider || undefined) as AdminUserDirectoryQuery["linkedProvider"],
      externalProvider: next.externalId.trim() ? "tahlilapp" : undefined,
      externalUserId: next.externalId.trim() || undefined,
      registeredFromUtc: dateFilter(next.registeredFrom),
      registeredToUtc: dateFilter(next.registeredTo),
      lastLoginFromUtc: dateFilter(next.lastLoginFrom),
      lastLoginToUtc: dateFilter(next.lastLoginTo),
    };
    if (next.includeUsage) {
      const days =
        next.usagePeriod === "custom"
          ? { from: next.questionFrom, to: next.questionTo }
          : lastTehranDays(Number(next.usagePeriod));
      const { fromUtc, toUtc } = tehranDayRangeToUtc(days.from, days.to);
      if (!fromUtc || !toUtc || days.from > days.to) {
        setError("تاریخ شروع و پایان بازهٔ پرسش‌ها را به ترتیب انتخاب کنید.");
        return false;
      }
      Object.assign(query, {
        includeUsage: true,
        questionFromUtc: fromUtc,
        questionToUtc: toUtc,
        minQuestions:
          !next.zeroQuestions && next.minimumQuestions !== ""
            ? Number(next.minimumQuestions)
            : undefined,
        maxQuestions: next.zeroQuestions
          ? 0
          : next.maximumQuestions !== ""
            ? Number(next.maximumQuestions)
            : undefined,
        currentPlanCode: canReadSubscriptions ? next.currentPlan || undefined : undefined,
        sort: next.questionSort || undefined,
      });
    }
    setAppliedDraft(next);
    setAppliedFilters(query);
    setPageCursors([null]);
    setPageIndex(0);
    setSelectedUsers(new Map());
    void load(null, query);
    return true;
  }

  function toggleCurrentPageSelection(checked: boolean) {
    setSelectedUsers((previous) => {
      const next = new Map(previous);
      for (const item of currentPageActiveUsers) {
        if (checked) next.set(item.userId, item);
        else next.delete(item.userId);
      }
      return next;
    });
  }

  async function deactivateSelectedUsers() {
    const targets = [...selectedUsers.values()].filter((item) => item.status !== "disabled");
    if (!targets.length) return;

    const form = await ask({
      title: "غیرفعال‌سازی کاربران انتخاب‌شده",
      description: `${targets.length.toLocaleString("fa-IR")} حساب غیرفعال می‌شود. دلیل این اقدام برای هر کاربر در ممیزی ثبت خواهد شد.`,
      confirmLabel: `غیرفعال‌سازی ${targets.length.toLocaleString("fa-IR")} کاربر`,
      danger: true,
      fields: [{ name: "reason", label: "دلیل غیرفعال‌سازی", type: "textarea", required: true }],
    });
    const reason = form?.reason.trim();
    if (!reason) return;

    setBulkActionLoading(true);
    setError(null);
    setSuccess(null);
    try {
      const failed: { item: AdminUserDirectoryItem; reason: unknown }[] = [];
      let succeeded = 0;
      for (const item of targets) {
        try {
          await adminApi.setUserStatus(item.userId, false, false, reason);
          succeeded += 1;
        } catch (reason) {
          failed.push({ item, reason });
        }
      }
      setSelectedUsers(new Map(failed.map(({ item }) => [item.userId, item])));
      await load();
      if (succeeded > 0) {
        setSuccess(`${succeeded.toLocaleString("fa-IR")} کاربر غیرفعال شد.`);
      }
      if (failed.length > 0) {
        setError(
          `${failed.length.toLocaleString("fa-IR")} کاربر غیرفعال نشد. ${showError(failed[0].reason)}`,
        );
      }
    } catch (e) {
      setError(showError(e));
    } finally {
      setBulkActionLoading(false);
    }
  }

  return (
    <>
      <div className="space-y-4">
        <Message error={error} success={success} />
        <Panel title="مدیریت یکپارچه کاربران">
          <form
            className="space-y-3"
            onSubmit={(e) => {
              e.preventDefault();
              if (applyFilters()) setFiltersOpen(false);
            }}
          >
            <div className="flex flex-col gap-2 sm:flex-row sm:items-center">
              <div className="relative min-w-0 flex-1">
                <Search
                  aria-hidden="true"
                  className="pointer-events-none absolute start-3 top-1/2 size-4 -translate-y-1/2 text-slate-400"
                />
                <Input
                  type="search"
                  aria-label="جست‌وجوی کاربر"
                  value={search}
                  onChange={(e) => setSearch(e.target.value)}
                  placeholder="ایمیل یا شناسه کاربر"
                  className={`${filterInputClass} ps-9`}
                />
              </div>
              <div className="flex gap-2">
                <Button
                  type="button"
                  variant="outline"
                  aria-expanded={filtersOpen}
                  aria-controls={filtersPanelId}
                  onClick={() => setFiltersOpen((open) => !open)}
                  className="h-10 flex-1 rounded-xl border-slate-200 bg-white sm:flex-none"
                >
                  <SlidersHorizontal aria-hidden="true" className="size-4" />
                  فیلترها
                  {activeChips.length > 0 && (
                    <>
                      <span
                        aria-hidden="true"
                        className="inline-flex h-5 min-w-5 items-center justify-center rounded-full bg-emerald-600 px-1.5 text-[11px] font-bold text-white"
                      >
                        {activeChips.length.toLocaleString("fa-IR")}
                      </span>
                      <span className="sr-only">
                        ({activeChips.length.toLocaleString("fa-IR")} فیلتر فعال)
                      </span>
                    </>
                  )}
                  <ChevronDown
                    aria-hidden="true"
                    className={`size-4 text-slate-500 transition-transform duration-200 motion-reduce:transition-none ${filtersOpen ? "rotate-180" : ""}`}
                  />
                </Button>
                <Button
                  type="submit"
                  className="h-10 flex-1 rounded-xl sm:flex-none"
                  disabled={loading}
                >
                  جست‌وجو
                </Button>
              </div>
            </div>

            {activeChips.length > 0 && (
              <div
                role="group"
                aria-label="فیلترهای فعال"
                className="flex flex-wrap items-center gap-2"
              >
                {activeChips.map((chip) => (
                  <button
                    key={chip.key}
                    type="button"
                    disabled={loading}
                    aria-label={`حذف فیلتر ${chip.label}`}
                    onClick={() => applyFilters({ ...appliedDraft, ...chip.clear })}
                    className="inline-flex max-w-full items-center gap-1.5 rounded-full border border-emerald-200 bg-emerald-50 py-1 ps-3 pe-2 text-xs font-medium text-emerald-900 transition-colors hover:bg-emerald-100 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/60 disabled:opacity-50"
                  >
                    <span className="truncate">{chip.label}</span>
                    <X aria-hidden="true" className="size-3.5 shrink-0" />
                  </button>
                ))}
                <button
                  type="button"
                  disabled={loading}
                  onClick={() => applyFilters(emptyUserFilters)}
                  className="rounded-md px-1.5 py-1 text-xs font-medium text-slate-500 underline-offset-4 hover:text-slate-800 hover:underline focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/60 disabled:opacity-50"
                >
                  پاک کردن همه
                </button>
              </div>
            )}

            {filtersOpen && (
              <div
                id={filtersPanelId}
                role="region"
                aria-label="فیلترهای کاربران"
                className="space-y-5 rounded-xl border border-slate-200 bg-slate-50/70 p-4 duration-200 animate-in fade-in-0 slide-in-from-top-1 motion-reduce:animate-none sm:p-5"
              >
                <FilterGroup title="حساب">
                  <FilterField label="وضعیت حساب">
                    <select
                      className={filterSelectClass}
                      value={filters.status}
                      onChange={(e) => setFilter("status", e.target.value)}
                    >
                      <option value="any">همه وضعیت‌ها</option>
                      <option value="enabled">فعال</option>
                      <option value="disabled">غیرفعال</option>
                      <option value="locked">قفل‌شده</option>
                    </select>
                  </FilterField>
                  <FilterField label="منبع جذب">
                    <select
                      className={filterSelectClass}
                      value={filters.source}
                      onChange={(e) => setFilter("source", e.target.value)}
                    >
                      <option value="">همه منابع جذب</option>
                      <option value="native">Native</option>
                      <option value="tahlilapp">تحلیل‌اپ</option>
                      <option value="unknown">نامشخص</option>
                    </select>
                  </FilterField>
                  <FilterField label="حساب متصل">
                    <select
                      className={filterSelectClass}
                      value={filters.provider}
                      onChange={(e) => setFilter("provider", e.target.value)}
                    >
                      <option value="">همه اتصال‌ها</option>
                      <option value="tahlilapp">تحلیل‌اپ</option>
                      <option value="telegram">Telegram</option>
                    </select>
                  </FilterField>
                  <FilterField label="شناسه خارجی تحلیل‌اپ">
                    <Input
                      value={filters.externalId}
                      onChange={(e) => setFilter("externalId", e.target.value)}
                      dir="ltr"
                      className={filterInputClass}
                    />
                  </FilterField>
                </FilterGroup>

                <FilterGroup title="تاریخ‌ها">
                  <FilterField label="ثبت‌نام از">
                    <Input
                      type="datetime-local"
                      value={filters.registeredFrom}
                      onChange={(e) => setFilter("registeredFrom", e.target.value)}
                      className={filterInputClass}
                    />
                  </FilterField>
                  <FilterField label="ثبت‌نام تا">
                    <Input
                      type="datetime-local"
                      value={filters.registeredTo}
                      onChange={(e) => setFilter("registeredTo", e.target.value)}
                      className={filterInputClass}
                    />
                  </FilterField>
                  <FilterField label="آخرین ورود از">
                    <Input
                      type="datetime-local"
                      value={filters.lastLoginFrom}
                      onChange={(e) => setFilter("lastLoginFrom", e.target.value)}
                      className={filterInputClass}
                    />
                  </FilterField>
                  <FilterField label="آخرین ورود تا">
                    <Input
                      type="datetime-local"
                      value={filters.lastLoginTo}
                      onChange={(e) => setFilter("lastLoginTo", e.target.value)}
                      className={filterInputClass}
                    />
                  </FilterField>
                </FilterGroup>

                <FilterGroup title="پرسش‌ها">
                  <label className="flex items-center gap-2 text-sm text-slate-700 sm:col-span-2 xl:col-span-4">
                    <input
                      type="checkbox"
                      className="size-4 accent-emerald-600"
                      checked={filters.includeUsage}
                      disabled={loading}
                      onChange={(event) =>
                        applyFilters({ ...filters, includeUsage: event.target.checked })
                      }
                    />
                    نمایش پرسش‌های ثبت‌شده
                  </label>
                  {filters.includeUsage && (
                    <>
                      <FilterField label="بازهٔ پرسش‌ها">
                        <select
                          className={filterSelectClass}
                          value={filters.usagePeriod}
                          onChange={(event) => setFilter("usagePeriod", event.target.value)}
                        >
                          <option value="30">۳۰ روز اخیر</option>
                          <option value="7">۷ روز اخیر</option>
                          <option value="90">۹۰ روز اخیر</option>
                          <option value="custom">بازهٔ دلخواه</option>
                        </select>
                      </FilterField>
                      {filters.usagePeriod === "custom" && (
                        <>
                          <JalaliDateFilter
                            label="از تاریخ"
                            ariaLabel="شروع بازهٔ پرسش‌ها"
                            value={filters.questionFrom}
                            onChange={(value) => setFilter("questionFrom", value)}
                          />
                          <JalaliDateFilter
                            label="تا تاریخ"
                            ariaLabel="پایان بازهٔ پرسش‌ها"
                            value={filters.questionTo}
                            onChange={(value) => setFilter("questionTo", value)}
                          />
                        </>
                      )}
                      <FilterField label="حداقل تعداد پرسش">
                        <Input
                          type="number"
                          min={0}
                          disabled={filters.zeroQuestions}
                          value={filters.minimumQuestions}
                          onChange={(event) => setFilter("minimumQuestions", event.target.value)}
                          className={filterInputClass}
                        />
                      </FilterField>
                      <FilterField label="حداکثر تعداد پرسش">
                        <Input
                          type="number"
                          min={0}
                          disabled={filters.zeroQuestions}
                          value={filters.maximumQuestions}
                          onChange={(event) => setFilter("maximumQuestions", event.target.value)}
                          className={filterInputClass}
                        />
                      </FilterField>
                      {canReadSubscriptions && (
                        <FilterField label="طرح فعلی">
                          <select
                            className={filterSelectClass}
                            value={filters.currentPlan}
                            onChange={(event) => setFilter("currentPlan", event.target.value)}
                          >
                            <option value="">همه طرح‌ها</option>
                            {["Free", "Plus", "Pro", "Max"].map((plan) => (
                              <option key={plan}>{plan}</option>
                            ))}
                          </select>
                        </FilterField>
                      )}
                      <FilterField label="مرتب‌سازی">
                        <select
                          className={filterSelectClass}
                          value={filters.questionSort}
                          onChange={(event) => setFilter("questionSort", event.target.value)}
                        >
                          <option value="">تازه‌ترین ثبت‌نام</option>
                          <option value="questionCount-desc,userId-asc">بیشترین تعداد پرسش</option>
                          <option value="questionCount-asc,userId-asc">کمترین تعداد پرسش</option>
                        </select>
                      </FilterField>
                      <label className="flex items-center gap-2 self-end pb-2.5 text-sm text-slate-700">
                        <input
                          type="checkbox"
                          className="size-4 accent-emerald-600"
                          checked={filters.zeroQuestions}
                          onChange={(event) => setFilter("zeroQuestions", event.target.checked)}
                        />
                        بدون پرسش ثبت‌شده در بازهٔ انتخابی
                      </label>
                      <p className="text-xs leading-6 text-slate-500 sm:col-span-2 xl:col-span-4">
                        شمارش بر اساس گفت‌وگوهای موجود است. ارسال دوباره و برخی دکمه‌های تلگرام ممکن
                        است شمرده شوند. گفت‌وگوهای حذف‌شده و درخواست‌هایی که پیش از ثبت ناموفق
                        بوده‌اند در شمارش دیده نمی‌شوند.
                      </p>
                    </>
                  )}
                </FilterGroup>

                <div className="flex flex-col-reverse gap-2 border-t border-slate-200 pt-4 sm:flex-row sm:justify-end">
                  <Button
                    type="button"
                    variant="ghost"
                    className="rounded-xl"
                    disabled={loading}
                    onClick={() => applyFilters(emptyUserFilters)}
                  >
                    پاک کردن فیلترها
                  </Button>
                  <Button type="submit" className="rounded-xl" disabled={loading}>
                    <RefreshCw aria-hidden="true" className="size-4" /> اعمال فیلترها
                  </Button>
                </div>
              </div>
            )}
          </form>
          <Loading active={loading} />
          {canManage && (
            <div className="mt-4 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-slate-200 bg-slate-50 px-3 py-3 sm:px-4">
              <p className="text-sm text-slate-600" aria-live="polite">
                {selectedUsers.size
                  ? `${selectedUsers.size.toLocaleString("fa-IR")} کاربر انتخاب شده`
                  : "از یک یا چند صفحه کاربران را برای غیرفعال‌سازی گروهی انتخاب کنید."}
              </p>
              <div className="flex flex-wrap items-center gap-2">
                {selectedUsers.size > 0 && (
                  <Button
                    size="sm"
                    variant="ghost"
                    className="rounded-lg"
                    onClick={() => setSelectedUsers(new Map())}
                    disabled={bulkActionLoading}
                  >
                    پاک‌کردن انتخاب
                  </Button>
                )}
                <Button
                  size="sm"
                  variant="destructive"
                  className="rounded-lg"
                  onClick={() => void deactivateSelectedUsers()}
                  disabled={selectedUsers.size === 0 || bulkActionLoading || loading}
                >
                  {bulkActionLoading && <LoaderCircle className="ml-2 size-4 animate-spin" />}
                  غیرفعال‌سازی {selectedUsers.size.toLocaleString("fa-IR")} کاربر
                </Button>
              </div>
            </div>
          )}
          <div className="mt-4 overflow-x-auto rounded-xl border border-slate-100">
            <Table className="admin-table">
              <TableHeader>
                <TableRow>
                  {canManage && (
                    <TableHead className="w-12">
                      <input
                        type="checkbox"
                        aria-label="انتخاب همه کاربران فعال این صفحه"
                        checked={allCurrentPageSelected}
                        disabled={currentPageActiveUsers.length === 0 || loading}
                        onChange={(event) => toggleCurrentPageSelection(event.target.checked)}
                        className="size-4 cursor-pointer accent-emerald-600"
                      />
                    </TableHead>
                  )}
                  <TableHead>ایمیل کاربر</TableHead>
                  <TableHead>وضعیت</TableHead>
                  <TableHead>منبع جذب</TableHead>
                  <TableHead>اتصال‌ها</TableHead>
                  <TableHead>ثبت‌نام</TableHead>
                  <TableHead>آخرین ورود موفق</TableHead>
                  {showingUsage && <TableHead>پرسش‌های ثبت‌شده در بازه</TableHead>}
                  {showingUsage && <TableHead>آخرین پرسش ثبت‌شده</TableHead>}
                  {showingUsage && canReadSubscriptions && <TableHead>طرح فعلی</TableHead>}
                  {showingUsage && canReadCredits && (
                    <TableHead>اعتبار کسرشده پیش از بازپرداخت</TableHead>
                  )}
                </TableRow>
              </TableHeader>
              <TableBody>
                {directory?.items.map((item) => (
                  <TableRow key={item.userId} className="hover:bg-slate-50/80">
                    {canManage && (
                      <TableCell>
                        <input
                          type="checkbox"
                          aria-label={`انتخاب ${item.email ?? item.displayName ?? "کاربر"}`}
                          checked={selectedUsers.has(item.userId)}
                          disabled={item.status === "disabled" || loading}
                          onChange={(event) =>
                            setSelectedUsers((previous) => {
                              const next = new Map(previous);
                              if (event.target.checked) next.set(item.userId, item);
                              else next.delete(item.userId);
                              return next;
                            })
                          }
                          className="size-4 cursor-pointer accent-emerald-600 disabled:cursor-not-allowed"
                        />
                      </TableCell>
                    )}
                    <TableCell>
                      <button
                        type="button"
                        onClick={(event) =>
                          openCustomer(item, event.currentTarget, async (updated) => {
                            if (!updated.isEnabled) {
                              setSelectedUsers((previous) => {
                                const remaining = new Map(previous);
                                remaining.delete(updated.userId);
                                return remaining;
                              });
                            }
                            await load();
                          })
                        }
                        className="group block max-w-full text-right focus-visible:rounded-md focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500"
                        aria-label={`نمایش جزئیات ${item.email ?? "کاربر"}`}
                      >
                        <span className="font-semibold text-slate-800 group-hover:text-emerald-700">
                          {item.displayName ?? "بدون نام"}
                        </span>
                        <span dir="ltr" className="mt-0.5 block text-left text-xs text-slate-500">
                          {item.email ?? "بدون ایمیل"}
                        </span>
                        <span
                          dir="ltr"
                          className="mt-1 block text-left font-mono text-[10px] text-slate-400"
                        >
                          {item.userId}
                        </span>
                      </button>
                    </TableCell>
                    <TableCell>
                      <span
                        className={`inline-flex items-center rounded-full px-2.5 py-1 text-xs font-semibold ${item.status === "enabled" ? "bg-emerald-50 text-emerald-700" : item.status === "locked" ? "bg-amber-50 text-amber-700" : "bg-slate-100 text-slate-600"}`}
                      >
                        <span
                          className={`ml-1.5 size-1.5 rounded-full ${item.status === "enabled" ? "bg-emerald-500" : item.status === "locked" ? "bg-amber-500" : "bg-slate-400"}`}
                        />
                        {statusLabel(item.status)}
                      </span>
                    </TableCell>
                    <TableCell>{sourceLabel(item.acquisitionSourceCode)}</TableCell>
                    <TableCell>{item.linkedProviderCodes.join("، ") || "-"}</TableCell>
                    <TableCell>{dateLabel(item.registeredAtUtc)}</TableCell>
                    <TableCell>{dateLabel(item.lastSuccessfulLoginAtUtc)}</TableCell>
                    {showingUsage && (
                      <TableCell>
                        {item.recordedUsage?.questionCount.toLocaleString("fa-IR") ?? "—"}
                      </TableCell>
                    )}
                    {showingUsage && (
                      <TableCell>
                        {item.recordedUsage?.lastQuestionAtUtc
                          ? formatTehranDateTime(item.recordedUsage.lastQuestionAtUtc)
                          : "—"}
                      </TableCell>
                    )}
                    {showingUsage && canReadSubscriptions && (
                      <TableCell>{item.recordedUsage?.currentPlanCode ?? "—"}</TableCell>
                    )}
                    {showingUsage && canReadCredits && (
                      <TableCell>
                        {item.recordedUsage?.creditsChargedBeforeRefunds?.toLocaleString("fa-IR") ??
                          "—"}
                      </TableCell>
                    )}
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
          {!loading && !directory?.items.length && (
            <p className="py-3 text-sm text-muted-foreground">کاربری یافت نشد.</p>
          )}
          <div className="mt-4 flex flex-wrap items-center justify-between gap-3 border-t border-slate-100 pt-4 text-xs text-slate-500">
            <span>
              ۱۰ کاربر در هر صفحه · صفحه {pageIndex + 1} · زمان مبنا{" "}
              {directory ? dateLabel(directory.asOfUtc) : "-"}
            </span>
            <div className="flex gap-2">
              <Button
                size="sm"
                variant="outline"
                className="h-8 rounded-lg px-2.5"
                disabled={loading || pageIndex === 0}
                onClick={() => {
                  const nextIndex = pageIndex - 1;
                  setPageIndex(nextIndex);
                  void load(pageCursors[nextIndex] ?? null);
                }}
              >
                <ChevronRight className="ml-1 size-4" /> قبلی
              </Button>
              <Button
                size="sm"
                variant="outline"
                className="h-8 rounded-lg px-2.5"
                disabled={loading || !directory?.hasMore || !directory.nextCursor}
                onClick={() => {
                  if (!directory?.nextCursor) return;
                  const nextIndex = pageIndex + 1;
                  const next = [...pageCursors.slice(0, nextIndex), directory.nextCursor];
                  setPageCursors(next);
                  setPageIndex(nextIndex);
                  void load(directory.nextCursor);
                }}
              >
                بعدی <ChevronLeft className="mr-1 size-4" />
              </Button>
            </div>
          </div>
        </Panel>
      </div>
      {actionDialog}
    </>
  );
}

type CustomerIdentity = Pick<AdminUserDirectoryItem, "userId" | "displayName" | "email"> & {
  maskedMobile?: string | null;
};
type CustomerSelection = {
  identity: CustomerIdentity;
  trigger: HTMLButtonElement;
  onUserChanged?: (user: AdminUser) => Promise<void>;
};
type OpenCustomer = (
  identity: CustomerIdentity,
  trigger: HTMLButtonElement,
  onUserChanged?: CustomerSelection["onUserChanged"],
) => void;

function Customer360Dialog({
  user,
  selection: { identity, trigger, onUserChanged },
  creditAttempts,
  onClose,
}: {
  user: AuthUser;
  selection: CustomerSelection;
  creditAttempts: CreditAttempts;
  onClose: () => void;
}) {
  const { ask, dialog: actionDialog } = useAdminDialog();
  const [selected, setSelected] = useState<AdminUser | null>(null);
  const [customer, setCustomer] = useState<AdminCustomer360 | null>(null);
  const [creditHistory, setCreditHistory] = useState<AdminCreditHistoryPage | null>(null);
  const [purchaseHistory, setPurchaseHistory] = useState<AdminPurchaseHistoryPage | null>(null);
  const [detailLoading, setDetailLoading] = useState(true);
  const [creditHistoryLoading, setCreditHistoryLoading] = useState(false);

  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const creditHistoryRows = creditHistory?.items ?? [];
  const purchaseHistoryRows =
    purchaseHistory?.items ?? customer?.purchases.data?.recentLocalPurchases ?? [];
  const creditHistoryPagination = useAdminPagination(creditHistoryRows);
  const purchaseHistoryPagination = useAdminPagination(purchaseHistoryRows);
  const creditPeriodsPagination = useAdminPagination(customer?.credits.data?.activePeriods ?? []);
  const creditTopUpsPagination = useAdminPagination(customer?.credits.data?.topUps ?? []);
  const providerLinksPagination = useAdminPagination(customer?.linkedProviders ?? []);
  const canManage = hasPermission(user, adminPermissions.usersManage);
  const canManageRoles = hasPermission(user, adminPermissions.rolesManage);
  const canReadCredits = hasPermission(user, adminPermissions.usageLedgerRead);

  const canReadPurchases = hasPermission(user, adminPermissions.billingAuditRead);
  const creditAccountId = hasPermission(user, adminPermissions.creditsAdjust)
    ? customer?.creditAdjustmentAccountId
    : null;
  const { grant, saving: creditSaving } = useManualCreditGrant(ask, creditAttempts);
  const title = identity.displayName || identity.email || identity.maskedMobile || "بدون نام";
  const userId = identity.userId;

  useEffect(() => {
    let active = true;
    setDetailLoading(true);
    setError(null);
    Promise.all([adminApi.user(userId), adminApi.customer360(userId)])
      .then(([account, details]) => {
        if (!active) return;
        setSelected(account);
        setCustomer(details);
      })
      .catch((reason: unknown) => {
        if (!active) return;
        const accountUnavailable =
          reason instanceof FinancialCopilotApiError &&
          ((reason.status === 403 &&
            reason.type === "https://financialcopilot/errors/tenant-scope-violation") ||
            (reason.status === 404 &&
              reason.type === "https://financialcopilot/errors/resource-not-found"));
        setError(accountUnavailable ? "حساب این کاربر دیگر در دسترس نیست." : showError(reason));
      })
      .finally(() => {
        if (active) setDetailLoading(false);
      });
    return () => {
      active = false;
    };
  }, [userId]);

  async function addCredits() {
    if (!creditAccountId) return;
    setError(null);
    setSuccess(null);
    try {
      await grant(creditAccountId, async (result, amount) => {
        setSuccess(creditGrantMessage(result, amount, canReadCredits));
        const [details, history] = await Promise.allSettled([
          adminApi.customer360(userId),
          creditHistory ? adminApi.customerCreditHistory(userId, 10) : Promise.resolve(null),
        ]);
        if (details.status === "fulfilled") setCustomer(details.value);
        if (history.status === "fulfilled" && history.value) {
          setCreditHistory(history.value);
          creditHistoryPagination.setPageIndex(0);
        }
        if (details.status === "rejected" || history.status === "rejected") {
          setError("اعتبار ثبت شد، اما بخشی از اطلاعات حساب به‌روز نشد. پنجره را دوباره باز کنید.");
        }
      });
    } catch (reason) {
      setError(showError(reason));
    }
  }

  async function status(isEnabled: boolean, unlock = false) {
    if (!selected) return;
    const form = await ask({
      title: unlock ? "رفع قفل کاربر" : isEnabled ? "فعال‌سازی کاربر" : "غیرفعال‌سازی کاربر",
      description: `${selected.email} · این تغییر در رویدادهای ممیزی ثبت می‌شود.`,
      confirmLabel: unlock ? "رفع قفل" : isEnabled ? "فعال‌سازی" : "غیرفعال‌سازی",
      danger: !isEnabled && !unlock,
      fields: [{ name: "reason", label: "دلیل تغییر", type: "textarea", required: true }],
    });
    const reason = form?.reason.trim();
    if (!reason) return;
    try {
      const next = await adminApi.setUserStatus(selected.userId, isEnabled, unlock, reason);
      setSelected(next);
      await onUserChanged?.(next);
      setCustomer(await adminApi.customer360(selected.userId));
      setSuccess("وضعیت کاربر به‌روزرسانی شد.");
    } catch (e) {
      setError(showError(e));
    }
  }
  async function revoke() {
    if (!selected) return;
    const form = await ask({
      title: "ابطال نشست‌های فعال",
      description: `همه نشست‌های فعال ${selected.email} باطل می‌شوند و این اقدام در ممیزی ثبت خواهد شد.`,
      confirmLabel: "ابطال نشست‌ها",
      danger: true,
      fields: [{ name: "reason", label: "دلیل ابطال", type: "textarea", required: true }],
    });
    const reason = form?.reason.trim();
    if (!reason) return;
    try {
      const count = await adminApi.revokeSessions(selected.userId, reason);
      setSuccess(`${count} نشست باطل شد.`);
      setCustomer(await adminApi.customer360(selected.userId));
    } catch (e) {
      setError(showError(e));
    }
  }
  async function saveRoles() {
    if (!selected) return;
    let availableRoles: AdminRole[];
    try {
      availableRoles = await adminApi.roles();
    } catch (e) {
      setError(showError(e));
      return;
    }
    const selectedRoleIds = availableRoles
      .filter((role) => selected.roles.includes(role.name))
      .map((role) => role.roleId);
    const form = await ask({
      title: "تنظیم نقش‌های کاربر",
      description: `نقش‌های فعال برای ${selected.email} را انتخاب کنید.`,
      confirmLabel: "ذخیره نقش‌ها",
      fields: [
        {
          name: "roleIds",
          label: "نقش‌های فعال",
          type: "multiselect",
          initialValue: selectedRoleIds.join(","),
          choices: availableRoles.map((role) => ({ value: role.roleId, label: role.name })),
        },
        { name: "reason", label: "دلیل تغییر", type: "textarea", required: true },
      ],
    });
    const reason = form?.reason.trim();
    if (!reason) return;
    try {
      const chosen = (form?.roleIds ?? "").split(",").filter(Boolean);
      const next = await adminApi.setUserRoles(selected.userId, chosen, reason);
      setSelected(next);
      setSuccess("نقش‌های کاربر ثبت شد.");
    } catch (e) {
      setError(showError(e));
    }
  }
  async function loadCreditHistory() {
    if (!selected || !canReadCredits || creditHistoryLoading || creditSaving) return;
    setCreditHistoryLoading(true);
    try {
      const page = await adminApi.customerCreditHistory(
        selected.userId,
        10,
        creditHistory?.nextCursor,
      );
      setCreditHistory((previous) =>
        previous ? { ...page, items: [...previous.items, ...page.items] } : page,
      );
    } catch (e) {
      setError(showError(e));
    } finally {
      setCreditHistoryLoading(false);
    }
  }
  async function loadPurchaseHistory() {
    if (!selected || !canReadPurchases) return;
    try {
      const page = await adminApi.customerPurchaseHistory(
        selected.userId,
        10,
        purchaseHistory?.nextCursor,
      );
      setPurchaseHistory((previous) =>
        previous ? { ...page, items: [...previous.items, ...page.items] } : page,
      );
    } catch (e) {
      setError(showError(e));
    }
  }

  const customerStatus = customer
    ? statusLabel(customer.isEnabled ? (customer.isLockedOut ? "locked" : "enabled") : "disabled")
    : null;

  return (
    <Dialog open onOpenChange={(open) => !open && !creditSaving && onClose()}>
      <DialogContent
        dir="rtl"
        onCloseAutoFocus={(event) => {
          event.preventDefault();
          if (trigger.isConnected) trigger.focus();
        }}
        className="light scheme-light flex max-h-[90dvh] w-[calc(100vw-1.5rem)] flex-col gap-0 overflow-hidden rounded-2xl bg-white p-0 sm:max-w-[min(94vw,1050px)]"
      >
        <Tabs defaultValue="account" dir="rtl" className="flex min-h-0 flex-1 flex-col">
          <div className="space-y-4 border-b border-slate-200 bg-slate-50 px-4 py-4 sm:px-6">
            <div className="flex flex-wrap items-center justify-between gap-3 ps-8">
              <DialogHeader className="min-w-0 text-right">
                <DialogTitle className="flex flex-wrap items-center gap-2 text-lg">
                  <bdi className="break-all">{title}</bdi>
                  {customer && (
                    <span
                      className={`rounded-full px-2.5 py-1 text-xs font-semibold ${customer.isEnabled ? (customer.isLockedOut ? "bg-amber-50 text-amber-800" : "bg-emerald-50 text-emerald-800") : "bg-slate-200 text-slate-700"}`}
                    >
                      {customerStatus}
                    </span>
                  )}
                </DialogTitle>
                <DialogDescription asChild>
                  <span className="flex flex-wrap items-center gap-x-2 gap-y-1">
                    <span>شناسه کاربر</span>
                    <bdi dir="ltr" className="break-all font-mono text-xs">
                      {userId}
                    </bdi>
                    {identity.email && identity.email !== title && (
                      <bdi dir="ltr">{identity.email}</bdi>
                    )}
                    {identity.maskedMobile && identity.maskedMobile !== title && (
                      <bdi dir="ltr">{identity.maskedMobile}</bdi>
                    )}
                  </span>
                </DialogDescription>
              </DialogHeader>
              {selected?.isEnabled &&
                !selected.isLockedOut &&
                hasPermission(user, adminPermissions.messagesSend) && (
                  <AdminMessageComposer recipient={identity} />
                )}
            </div>
            <TabsList aria-label="بخش‌های نمای مشتری">
              <TabsTrigger value="account">اطلاعات حساب</TabsTrigger>
              <TabsTrigger value="chat-history">تاریخچه گفتگوها</TabsTrigger>
            </TabsList>
          </div>
          <div className="min-h-0 flex-1 overflow-y-auto overscroll-contain px-4 py-4 sm:px-6">
            <Message error={error} success={success} />
            <TabsContent value="account" className="m-0">
              <Loading active={detailLoading} />
              {customer && selected ? (
                <div className="space-y-4 text-sm">
                  <section className="space-y-4 rounded-xl border border-slate-200 bg-white p-4">
                    <h3 className="font-semibold text-slate-900">مشخصات حساب</h3>
                    <CustomerFields
                      fields={[
                        ["منبع جذب", sourceLabel(customer.acquisitionSourceCode)],
                        ["ثبت‌نام", dateLabel(customer.registeredAtUtc)],
                        ["آخرین ورود موفق", dateLabel(customer.lastSuccessfulLoginAtUtc)],
                        ["ارائه‌دهنده آخرین ورود", customer.lastLoginProviderCode ?? "نامشخص"],
                        ["اعتبار بومی", customer.hasNativeCredential ? "دارد" : "ندارد"],
                        ["ایمیل تأییدشده", customer.emailConfirmed ? "بله" : "خیر"],
                        [
                          "نشست‌های نوسازی فعال",
                          customer.activeRefreshSessions.toLocaleString("fa-IR"),
                        ],
                        [
                          "عضویت در مستأجر",
                          customer.tenantMemberships.length
                            ? customer.tenantMemberships.map((tenantId) => (
                                <bdi key={tenantId} dir="ltr" className="block break-all">
                                  {tenantId}
                                </bdi>
                              ))
                            : "عضویتی ثبت نشده",
                        ],
                      ]}
                    />
                    <div className="flex flex-wrap gap-2">
                      {canManage && (
                        <>
                          <Button
                            size="sm"
                            className="rounded-lg"
                            onClick={() => void status(!selected.isEnabled)}
                          >
                            {selected.isEnabled ? "غیرفعال‌سازی" : "فعال‌سازی"}
                          </Button>
                          <Button
                            size="sm"
                            className="rounded-lg"
                            variant="outline"
                            onClick={() => void status(true, true)}
                          >
                            رفع قفل
                          </Button>
                          <Button
                            size="sm"
                            className="rounded-lg"
                            variant="destructive"
                            onClick={() => void revoke()}
                          >
                            ابطال نشست‌ها
                          </Button>
                        </>
                      )}
                      {canManageRoles && (
                        <Button
                          size="sm"
                          className="rounded-lg"
                          variant="outline"
                          onClick={() => void saveRoles()}
                        >
                          تنظیم نقش‌ها
                        </Button>
                      )}
                    </div>
                  </section>
                  <section className="space-y-3 rounded-xl border border-slate-200 p-4">
                    <h3 className="mb-2 font-semibold text-slate-800">هویت‌های پیوندخورده</h3>
                    {customer.linkedProviders.length ? (
                      providerLinksPagination.pageItems.map((link) => (
                        <div
                          key={`${link.providerCode}:${link.maskedExternalId}`}
                          className="mb-2 rounded-lg border border-slate-100 p-3 text-xs leading-6 text-slate-600"
                        >
                          <CustomerFields
                            fields={[
                              ["ارائه‌دهنده", <bdi>{link.providerCode}</bdi>],
                              ["وضعیت", link.status],
                              ["شناسه پیوند", <bdi dir="ltr">{link.maskedExternalId}</bdi>],
                              ["زمان پیوند", dateLabel(link.linkedAtUtc)],
                              ["تازگی پروفایل", dateLabel(link.profileSyncedAtUtc)],
                              ...(link.displayMetadata
                                ? [["اطلاعات تکمیلی", <bdi>{link.displayMetadata}</bdi>] as const]
                                : []),
                            ]}
                          />
                        </div>
                      ))
                    ) : (
                      <p className="text-muted-foreground">هویت پیوندخورده‌ای ثبت نشده است.</p>
                    )}
                    {customer.linkedProviders.length > 10 && (
                      <AdminPagination
                        {...providerLinksPagination}
                        onPageChange={providerLinksPagination.setPageIndex}
                      />
                    )}
                  </section>
                  <CustomerSection title="اشتراک" section={customer.subscription}>
                    {(data) => (
                      <div className="space-y-3">
                        <CustomerFields
                          fields={[
                            ["طرح", data.planName ?? data.planCode ?? "نامشخص"],
                            ["فعال", data.isActive ? "بله" : "خیر"],
                            ["سهمیه", data.creditQuotaMode === "Unlimited" ? "نامحدود" : "محدود"],
                            ["شروع بازه", dateLabel(data.effectiveFromUtc)],
                            ["پایان بازه", dateLabel(data.effectiveToUtc)],
                            ["بازبینی", data.revision.toLocaleString("fa-IR")],
                            ["همگام‌سازی بیرونی", data.externalSyncStatus ?? "نامشخص"],
                            ["آخرین همگام‌سازی", dateLabel(data.externalLastSyncedAtUtc)],
                          ]}
                        />
                        <div>
                          <h4 className="mb-2 text-xs font-medium text-slate-600">قابلیت‌ها</h4>
                          <div className="flex flex-wrap gap-1.5">
                            {data.capabilities.map((item) => (
                              <bdi
                                key={item.code}
                                className="rounded-md bg-slate-100 px-2 py-1 text-xs [overflow-wrap:anywhere]"
                              >
                                {item.code}
                              </bdi>
                            ))}
                            {!data.capabilities.length && "—"}
                          </div>
                        </div>
                        <p className="text-xs text-muted-foreground">منبع: {data.sourceSystem}</p>
                      </div>
                    )}
                  </CustomerSection>
                  <CustomerSection
                    title="اعتبارها"
                    section={customer.credits}
                    action={
                      creditAccountId && (
                        <Button
                          size="sm"
                          disabled={creditSaving || creditHistoryLoading}
                          onClick={() => void addCredits()}
                        >
                          {creditSaving ? (
                            <LoaderCircle className="size-4 animate-spin" />
                          ) : (
                            <Plus className="size-4" />
                          )}
                          افزودن اعتبار
                        </Button>
                      )
                    }
                  >
                    {(data) => (
                      <div className="space-y-3">
                        <CustomerFields
                          fields={[
                            [
                              "ظرفیت قابل‌مصرف",
                              data.spendableCredits?.toLocaleString("fa-IR") ?? "نامشخص",
                            ],
                            ["رزروشده", data.reservedCredits?.toLocaleString("fa-IR") ?? "نامشخص"],
                            [
                              "سقف اعتباری",
                              data.approvedCreditLine?.toLocaleString("fa-IR") ?? "ندارد",
                            ],
                            [
                              "مانده دوره‌های اشتراک",
                              data.activeSubscriptionCredits.toLocaleString("fa-IR"),
                            ],
                            [
                              "مانده شارژ خریداری‌شده",
                              (data.activeTopUpCredits ?? 0).toLocaleString("fa-IR"),
                            ],
                            ["نزدیک‌ترین انقضا", dateLabel(data.nextExpiryUtc)],
                          ]}
                        />
                        {creditPeriodsPagination.pageItems.map((period) => (
                          <p
                            key={period.id}
                            className="rounded-lg bg-slate-50 px-3 py-2 text-xs leading-6 text-slate-600"
                          >
                            {period.planCode}: {period.remainingCredits} از {period.grantedCredits}{" "}
                            · انقضا {dateLabel(period.expiresAtUtc)} · {period.status}
                          </p>
                        ))}
                        {data.activePeriods.length > 0 && (
                          <AdminPagination
                            {...creditPeriodsPagination}
                            onPageChange={creditPeriodsPagination.setPageIndex}
                          />
                        )}
                        <CustomerTopUpRows
                          topUps={creditTopUpsPagination.pageItems}
                          dateLabel={dateLabel}
                        />
                        {(data.topUps?.length ?? 0) > 0 && (
                          <AdminPagination
                            {...creditTopUpsPagination}
                            onPageChange={creditTopUpsPagination.setPageIndex}
                          />
                        )}
                        <p className="text-xs text-muted-foreground">منبع: {data.sourceSystem}</p>
                        {!creditHistory && (
                          <Button
                            size="sm"
                            variant="outline"
                            className="rounded-lg"
                            disabled={creditHistoryLoading || creditSaving}
                            onClick={() => void loadCreditHistory()}
                          >
                            بارگذاری تاریخچه اعتبار
                          </Button>
                        )}
                        {creditHistoryPagination.pageItems.map((entry) => (
                          <div
                            key={`${entry.recordType}:${entry.id}`}
                            className="rounded-lg border border-slate-100 px-3 py-2 text-xs leading-6 text-slate-600"
                          >
                            <p>
                              {dateLabel(entry.occurredAtUtc)} ·{" "}
                              {entry.operationCode === "Billing.ManualAdjustment"
                                ? "افزودن دستی اعتبار"
                                : (entry.entryType ?? entry.operationCode ?? "-")}{" "}
                              ·{" "}
                              <span
                                className={`font-semibold ${entry.credits < 0 ? "text-rose-700" : "text-emerald-700"}`}
                              >
                                {entry.operationCode === "Billing.ManualAdjustment" ? "+" : ""}
                                {entry.credits.toLocaleString("fa-IR")}
                              </span>
                              {entry.allocationSource && ` · ${entry.allocationSource}`} ·{" "}
                              {entry.operationCode === "Billing.ManualAdjustment"
                                ? "ثبت‌شده"
                                : entry.status}
                            </p>
                            {entry.operationCode === "Billing.ManualAdjustment" &&
                              entry.auditDescription && (
                                <p className="mt-1 text-slate-500">
                                  دلیل: {entry.auditDescription}
                                </p>
                              )}
                          </div>
                        ))}
                        {creditHistory?.hasMore && (
                          <Button
                            size="sm"
                            variant="outline"
                            className="rounded-lg"
                            disabled={creditHistoryLoading || creditSaving}
                            onClick={() => void loadCreditHistory()}
                          >
                            دریافت ۱۰ مورد بعدی
                          </Button>
                        )}
                        {creditHistoryRows.length > 0 && (
                          <AdminPagination
                            {...creditHistoryPagination}
                            onPageChange={creditHistoryPagination.setPageIndex}
                          />
                        )}
                      </div>
                    )}
                  </CustomerSection>
                  <CustomerSection title="خریدها" section={customer.purchases}>
                    {(data) => (
                      <div className="space-y-1">
                        <CustomerFields
                          fields={[
                            [
                              "خرید محلی تکمیل‌شده",
                              data.completedLocalPurchaseCount?.toLocaleString("fa-IR") ??
                                "در دسترس نیست",
                            ],
                            ["وضعیت استحقاق بیرونی", data.externalEntitlementsStatus],
                          ]}
                        />
                        {purchaseHistoryPagination.pageItems.map((purchase) => (
                          <p
                            key={purchase.checkoutIntentId}
                            className="rounded-lg border border-slate-100 px-3 py-2 text-xs leading-6 text-slate-600"
                          >
                            {dateLabel(purchase.createdAtUtc)} · {purchase.productDisplayName} ·{" "}
                            {purchase.amount} {purchase.currency} · {purchase.status} ·{" "}
                            {purchase.channel} · {purchase.providerName ?? "بدون ارائه‌دهنده"} ·
                            تطبیق: {purchase.reconciliationState ?? "نامشخص"}
                          </p>
                        ))}
                        <p className="text-xs text-muted-foreground">منبع: {data.sourceSystem}</p>
                        {!purchaseHistory && (
                          <Button
                            size="sm"
                            variant="outline"
                            className="rounded-lg"
                            onClick={() => void loadPurchaseHistory()}
                          >
                            بارگذاری تاریخچه خرید
                          </Button>
                        )}
                        {purchaseHistory?.hasMore && (
                          <Button
                            size="sm"
                            variant="outline"
                            className="rounded-lg"
                            onClick={() => void loadPurchaseHistory()}
                          >
                            دریافت ۱۰ مورد بعدی
                          </Button>
                        )}
                        {purchaseHistoryRows.length > 0 && (
                          <AdminPagination
                            {...purchaseHistoryPagination}
                            onPageChange={purchaseHistoryPagination.setPageIndex}
                          />
                        )}
                      </div>
                    )}
                  </CustomerSection>
                  <p className="text-xs text-muted-foreground">
                    زمان مبنای پاسخ: {dateLabel(customer.asOfUtc)} · نشست‌های نوسازی شاخص حضور
                    آنلاین نیستند.
                  </p>
                </div>
              ) : !detailLoading && !error ? (
                <p className="text-sm text-muted-foreground">جزئیات بارگذاری نشد.</p>
              ) : null}
            </TabsContent>
            <TabsContent value="chat-history" className="m-0">
              <AdminCustomerChatHistory userId={userId} />
            </TabsContent>
          </div>
        </Tabs>
        {actionDialog}
      </DialogContent>
    </Dialog>
  );
}

function CustomerFields({ fields }: { fields: ReadonlyArray<readonly [string, React.ReactNode]> }) {
  return (
    <dl className="grid gap-2 sm:grid-cols-2 lg:grid-cols-3">
      {fields.map(([label, value]) => (
        <div key={label} className="min-w-0 rounded-lg bg-slate-50 px-3 py-2">
          <dt className="text-xs text-slate-600">{label}</dt>
          <dd className="mt-1 font-medium text-slate-900 [overflow-wrap:anywhere]">{value}</dd>
        </div>
      ))}
    </dl>
  );
}

function CustomerSection<T>({
  title,
  section,
  action,
  children,
}: {
  title: string;
  action?: React.ReactNode;
  section: { status: string; data: T | null; reason?: string | null };
  children: (data: T) => React.ReactNode;
}) {
  return (
    <section className="space-y-3 rounded-xl border border-slate-200 p-4">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h3 className="font-semibold">{title}</h3>
        {action}
      </div>
      {section.status === "available" && section.data ? (
        children(section.data)
      ) : (
        <p className="text-muted-foreground">
          {section.status === "not_authorized"
            ? "دسترسی به این بخش ندارید."
            : `داده در دسترس نیست${section.reason ? ` (${section.reason})` : ""}.`}
        </p>
      )}
    </section>
  );
}

const statusLabel = (status: string) =>
  ({ enabled: "فعال", disabled: "غیرفعال", locked: "قفل‌شده" })[status] ?? status;
const sourceLabel = (source: string) =>
  ({ native: "Native", tahlilapp: "TahlilApp", unknown: "نامشخص" })[source] ?? source;
const dateLabel = (value: string | null) =>
  value ? new Date(value).toLocaleString("fa-IR") : "نامشخص";

function RolesPanel({ user }: { user: AuthUser }) {
  const { ask, dialog: actionDialog } = useAdminDialog();
  const [roles, setRoles] = useState<AdminRole[]>([]);
  const [permissions, setPermissions] = useState<string[]>([]);
  const [error, setError] = useState<string | null>(null);
  const pagination = useAdminPagination(roles);
  const permissionsPagination = useAdminPagination(permissions);
  const manage = hasPermission(user, adminPermissions.rolesManage);
  const managePermissions = hasPermission(user, adminPermissions.permissionsManage);
  async function load() {
    try {
      setRoles(await adminApi.roles());
      if (hasPermission(user, adminPermissions.permissionsRead))
        setPermissions(await adminApi.permissions());
    } catch (e) {
      setError(showError(e));
    }
  }
  useEffect(() => {
    void load();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps -- load the initial admin snapshot once
  async function create() {
    const form = await ask({
      title: "ایجاد نقش جدید",
      description: "نامی روشن انتخاب کنید تا مدیران بتوانند سطح دسترسی این نقش را تشخیص دهند.",
      confirmLabel: "ایجاد نقش",
      fields: [
        { name: "name", label: "نام نقش", required: true },
        { name: "reason", label: "دلیل ایجاد", type: "textarea", required: true },
      ],
    });
    const name = form?.name.trim();
    const reason = form?.reason.trim();
    if (!name || !reason) return;
    try {
      await adminApi.createRole(name, reason);
      await load();
    } catch (e) {
      setError(showError(e));
    }
  }
  async function toggle(role: AdminRole) {
    const form = await ask({
      title: role.isEnabled ? "غیرفعال‌سازی نقش" : "فعال‌سازی نقش",
      description: `وضعیت نقش «${role.name}» تغییر می‌کند.`,
      confirmLabel: role.isEnabled ? "غیرفعال‌سازی" : "فعال‌سازی",
      danger: role.isEnabled,
      fields: [{ name: "reason", label: "دلیل تغییر", type: "textarea", required: true }],
    });
    const reason = form?.reason.trim();
    if (!reason) return;
    try {
      await adminApi.updateRole(role.roleId, role.name, !role.isEnabled, reason);
      await load();
    } catch (e) {
      setError(showError(e));
    }
  }
  async function rename(role: AdminRole) {
    const form = await ask({
      title: "تغییر نام نقش",
      confirmLabel: "ذخیره نام",
      fields: [
        { name: "name", label: "نام نقش", initialValue: role.name, required: true },
        { name: "reason", label: "دلیل تغییر", type: "textarea", required: true },
      ],
    });
    const name = form?.name.trim();
    const reason = form?.reason.trim();
    if (!name || !reason) return;
    try {
      await adminApi.updateRole(role.roleId, name, role.isEnabled, reason);
      await load();
    } catch (e) {
      setError(showError(e));
    }
  }
  async function savePermissions(role: AdminRole) {
    const form = await ask({
      title: "تنظیم مجوزهای نقش",
      description:
        "موارد علامت‌خورده به نقش داده می‌شوند؛ برای پس‌گرفتن دسترسی، علامت را بردارید. عنوان فارسی و توضیح هر مورد، محدوده دسترسی را روشن می‌کند.",
      confirmLabel: "ذخیره مجوزها",
      fields: [
        {
          name: "permissions",
          label: "مجوزهای فعال",
          type: "multiselect",
          initialValue: role.permissions.join(", "),
          choices: permissions.map((permission) => ({
            value: permission,
            label: permissionCopy(permission).label,
            description: `${permissionCopy(permission).description} کد: ${permission}`,
          })),
        },
        { name: "reason", label: "دلیل تغییر", type: "textarea", required: true },
      ],
    });
    if (!form) return;
    const reason = form.reason.trim();
    if (!reason) return;
    try {
      await adminApi.setRolePermissions(role.roleId, splitCsv(form.permissions), reason);
      await load();
    } catch (e) {
      setError(showError(e));
    }
  }
  return (
    <Panel title="نقش‌ها و مجوزها">
      <Message error={error} />
      {manage && (
        <Button className="mb-4 rounded-xl" onClick={() => void create()}>
          <Plus className="ml-2 size-4" /> نقش جدید
        </Button>
      )}
      <div className="overflow-x-auto rounded-xl border border-slate-100">
        <Table className="admin-table">
          <TableHeader>
            <TableRow>
              <TableHead>نقش</TableHead>
              <TableHead>وضعیت</TableHead>
              <TableHead>مجوزها</TableHead>
              <TableHead />
            </TableRow>
          </TableHeader>
          <TableBody>
            {pagination.pageItems.map((role) => (
              <TableRow key={role.roleId}>
                <TableCell>{role.name}</TableCell>
                <TableCell>{role.isEnabled ? "فعال" : "غیرفعال"}</TableCell>
                <TableCell className="max-w-xl">
                  {role.permissions.length ? (
                    <div className="flex flex-wrap gap-1.5">
                      {role.permissions.map((permission) => (
                        <span
                          key={permission}
                          title={`${permissionCopy(permission).description} · ${permission}`}
                          className="inline-flex max-w-full flex-col rounded-lg border border-slate-200 bg-slate-50 px-2.5 py-1.5"
                        >
                          <span className="text-xs font-medium text-slate-700">
                            {permissionCopy(permission).label}
                          </span>
                          <code dir="ltr" className="mt-0.5 text-left text-[10px] text-slate-400">
                            {permission}
                          </code>
                        </span>
                      ))}
                    </div>
                  ) : (
                    <span className="text-xs text-slate-400">بدون مجوز</span>
                  )}
                </TableCell>
                <TableCell className="space-x-2 space-x-reverse">
                  {manage && (
                    <>
                      <Button size="sm" variant="outline" onClick={() => void rename(role)}>
                        تغییر نام
                      </Button>
                      <Button size="sm" variant="outline" onClick={() => void toggle(role)}>
                        تغییر وضعیت
                      </Button>
                    </>
                  )}
                  {managePermissions && (
                    <Button size="sm" variant="outline" onClick={() => void savePermissions(role)}>
                      تنظیم مجوز
                    </Button>
                  )}
                </TableCell>
              </TableRow>
            ))}
          </TableBody>
        </Table>
      </div>
      {!roles.length && (
        <p className="py-8 text-center text-sm text-slate-500">نقشی برای نمایش وجود ندارد.</p>
      )}
      <AdminPagination {...pagination} onPageChange={pagination.setPageIndex} />
      {permissions.length > 0 && (
        <section className="mt-5 border-t border-slate-100 pt-4">
          <h3 className="mb-3 text-xs font-semibold text-slate-600">کاتالوگ مجوزها</h3>
          <div className="grid gap-2 sm:grid-cols-2">
            {permissionsPagination.pageItems.map((permission) => (
              <div
                key={permission}
                className="rounded-xl border border-slate-200 bg-slate-50/80 p-3"
              >
                <p className="text-sm font-semibold text-slate-800">
                  {permissionCopy(permission).label}
                </p>
                <p className="mt-1 text-xs leading-5 text-slate-500">
                  {permissionCopy(permission).description}
                </p>
                <code dir="ltr" className="mt-2 block text-left text-[10px] text-slate-400">
                  {permission}
                </code>
              </div>
            ))}
          </div>
          <AdminPagination
            {...permissionsPagination}
            onPageChange={permissionsPagination.setPageIndex}
          />
        </section>
      )}
      {actionDialog}
    </Panel>
  );
}

function TenantsPanel({ user }: { user: AuthUser }) {
  const { ask, dialog: actionDialog } = useAdminDialog();
  const [tenants, setTenants] = useState<AdminTenant[]>([]);
  const [tenant, setTenant] = useState<AdminTenant | null>(null);
  const [members, setMembers] = useState<AdminTenantMember[]>([]);
  const [error, setError] = useState<string | null>(null);
  const tenantPagination = useAdminPagination(tenants);
  const memberPagination = useAdminPagination(members, 20);
  const manage = hasPermission(user, adminPermissions.tenantsManage);
  async function loadTenants() {
    try {
      const rows = await adminApi.tenants();
      setTenants(rows);
      if (!tenant && rows[0]) void select(rows[0]);
    } catch (e) {
      setError(showError(e));
    }
  }
  async function select(row: AdminTenant) {
    setTenant(row);
    memberPagination.setPageIndex(0);
    try {
      setMembers(await adminApi.tenantMembers(row.tenantId));
    } catch (e) {
      setError(showError(e));
    }
  }
  useEffect(() => {
    void loadTenants();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps -- load the initial admin snapshot once
  async function add() {
    if (!tenant) return;
    const form = await ask({
      title: "افزودن عضو به مستأجر",
      description: `شناسه کاربر را برای «${tenant.name}» وارد کنید.`,
      confirmLabel: "افزودن عضو",
      fields: [
        { name: "userId", label: "شناسه کاربر", dir: "ltr", required: true },
        { name: "reason", label: "دلیل افزودن", type: "textarea", required: true },
      ],
    });
    const id = form?.userId.trim();
    const reason = form?.reason.trim();
    if (!id || !reason) return;
    try {
      await adminApi.setTenantMember(tenant.tenantId, id, false, reason);
      await select(tenant);
    } catch (e) {
      setError(showError(e));
    }
  }
  async function remove(member: AdminTenantMember) {
    if (!tenant) return;
    const memberLabel = member.displayName?.trim() || member.email || member.userId;
    const form = await ask({
      title: "حذف عضویت",
      description: `دسترسی ${memberLabel} به «${tenant.name}» حذف می‌شود.`,
      confirmLabel: "حذف عضویت",
      danger: true,
      fields: [{ name: "reason", label: "دلیل حذف", type: "textarea", required: true }],
    });
    const reason = form?.reason.trim();
    if (!reason) return;
    try {
      await adminApi.removeTenantMember(tenant.tenantId, member.userId, reason);
      await select(tenant);
    } catch (e) {
      setError(showError(e));
    }
  }
  async function makeDefault(member: AdminTenantMember) {
    if (!tenant) return;
    const memberLabel = member.displayName?.trim() || member.email || member.userId;
    const form = await ask({
      title: "تغییر مستأجر پیش‌فرض",
      description: `«${tenant.name}» برای ${memberLabel} به‌عنوان مستأجر پیش‌فرض ثبت می‌شود.`,
      confirmLabel: "ثبت به‌عنوان پیش‌فرض",
      fields: [{ name: "reason", label: "دلیل تغییر", type: "textarea", required: true }],
    });
    const reason = form?.reason.trim();
    if (!reason) return;
    try {
      await adminApi.setTenantMember(tenant.tenantId, member.userId, true, reason);
      await select(tenant);
    } catch (e) {
      setError(showError(e));
    }
  }
  return (
    <div className="grid gap-4 lg:grid-cols-[.4fr_.6fr]">
      <Panel title="مستاجران">
        <div className="space-y-1">
          {tenantPagination.pageItems.map((row) => (
            <Button
              key={row.tenantId}
              variant={tenant?.tenantId === row.tenantId ? "default" : "ghost"}
              className="w-full justify-start rounded-xl px-3"
              onClick={() => void select(row)}
            >
              {row.name}
            </Button>
          ))}
        </div>
        {!tenants.length && (
          <p className="py-8 text-center text-sm text-slate-500">مستأجری برای نمایش وجود ندارد.</p>
        )}
        <AdminPagination {...tenantPagination} onPageChange={tenantPagination.setPageIndex} />
      </Panel>
      <Panel title="اعضای مستاجر">
        <Message error={error} />
        {manage && (
          <Button className="mb-4 rounded-xl" onClick={() => void add()}>
            <Plus className="ml-2 size-4" /> افزودن عضو
          </Button>
        )}
        <div className="overflow-x-auto rounded-xl border border-slate-100">
          <Table className="admin-table">
            <TableHeader>
              <TableRow>
                <TableHead>کاربر</TableHead>
                <TableHead>TahlilApp</TableHead>
                <TableHead>پیش‌فرض</TableHead>
                <TableHead />
              </TableRow>
            </TableHeader>
            <TableBody>
              {memberPagination.pageItems.map((member) => (
                <TableRow key={member.userId}>
                  <TableCell>
                    <div className="font-medium text-slate-800">
                      {member.displayName?.trim() || member.email || member.userId}
                    </div>
                    {member.displayName?.trim() && member.email && (
                      <div className="text-xs text-slate-500">{member.email}</div>
                    )}
                    {!member.email && member.displayName?.trim() && (
                      <div className="font-mono text-xs text-slate-500" dir="ltr">
                        {member.userId}
                      </div>
                    )}
                  </TableCell>
                  <TableCell>
                    {member.isTahlilAppConnected ? (
                      <span className="rounded-full bg-emerald-50 px-2.5 py-1 text-xs font-medium text-emerald-700">
                        متصل
                      </span>
                    ) : (
                      <span className="text-slate-400">—</span>
                    )}
                  </TableCell>
                  <TableCell>{member.isDefault ? "بله" : "خیر"}</TableCell>
                  <TableCell>
                    {manage && (
                      <div className="flex gap-2">
                        {!member.isDefault && (
                          <Button
                            size="sm"
                            variant="outline"
                            onClick={() => void makeDefault(member)}
                          >
                            پیش‌فرض
                          </Button>
                        )}
                        <Button size="sm" variant="destructive" onClick={() => void remove(member)}>
                          حذف
                        </Button>
                      </div>
                    )}
                  </TableCell>
                </TableRow>
              ))}
            </TableBody>
          </Table>
        </div>
        {!members.length && (
          <p className="py-8 text-center text-sm text-slate-500">
            عضوی برای این مستأجر ثبت نشده است.
          </p>
        )}
        <AdminPagination {...memberPagination} onPageChange={memberPagination.setPageIndex} />
      </Panel>
      {actionDialog}
    </div>
  );
}

type CreditAttempts = Map<string, { key: string; pending: boolean }>;

function creditGrantMessage(result: AdminCreditAdjustment, amount: number, showBalance: boolean) {
  const quantity = amount.toLocaleString("fa-IR");
  const message = result.alreadyApplied
    ? `ثبت ${quantity} اعتبار تأیید شد.`
    : `${quantity} اعتبار به حساب افزوده شد.`;
  return showBalance
    ? `${message} مانده جدید: ${result.updatedBalance.toLocaleString("fa-IR")}`
    : message;
}

function useManualCreditGrant(
  ask: ReturnType<typeof useAdminDialog>["ask"],
  attempts: CreditAttempts,
) {
  const [saving, setSaving] = useState(false);
  const busy = useRef(false);

  async function grant(
    accountId: string,
    onGranted: (result: AdminCreditAdjustment, amount: number) => Promise<void>,
  ) {
    if (busy.current) return;
    busy.current = true;
    try {
      const form = await ask({
        title: "افزودن اعتبار به مشتری",
        description:
          "اعتبار به مانده مشتری افزوده می‌شود. مقدار و دلیل در تاریخچه مالی و ممیزی ثبت می‌شوند.",
        confirmLabel: "افزودن اعتبار",
        fields: [
          {
            name: "amount",
            label: "مقدار اعتبار",
            type: "number",
            min: "1",
            required: true,
            placeholder: "مثلاً ۲۵۰",
          },
          { name: "reason", label: "دلیل افزودن اعتبار", type: "textarea", required: true },
        ],
      });
      if (!form) return;
      const amount = Number(form.amount);
      const reason = form.reason.trim();
      if (!Number.isSafeInteger(amount) || amount <= 0 || !reason) {
        throw new Error("مقدار اعتبار باید عدد صحیح و بزرگ‌تر از صفر باشد و دلیل را هم وارد کنید.");
      }

      const fingerprint = JSON.stringify([accountId.trim().toLowerCase(), amount, reason]);
      const attempt = attempts.get(fingerprint) ?? {
        key: `admin-ui-credit-${crypto.randomUUID()}`,
        pending: false,
      };
      if (attempt.pending) throw new Error("این درخواست افزودن اعتبار در حال ثبت است.");
      attempts.set(fingerprint, attempt);
      attempt.pending = true;
      setSaving(true);
      let result: AdminCreditAdjustment;
      try {
        result = await adminApi.adjustCredits(accountId, amount, reason, attempt.key);
      } finally {
        attempt.pending = false;
      }
      attempts.delete(fingerprint);
      await onGranted(result, amount);
    } finally {
      busy.current = false;
      setSaving(false);
    }
  }

  return { grant, saving };
}

function BillingPanel({
  user,
  creditAttempts,
}: {
  user: AuthUser;
  creditAttempts: CreditAttempts;
}) {
  const { ask, dialog: actionDialog } = useAdminDialog();
  const [plans, setPlans] = useState<AdminPlan[]>([]);
  const [customerId, setCustomerId] = useState("");
  const currentBillingAccount = useRef(customerId);
  const { grant, saving: creditSaving } = useManualCreditGrant(ask, creditAttempts);
  const [customerSearch, setCustomerSearch] = useState("");
  const [customerDirectory, setCustomerDirectory] = useState<AdminUserDirectoryPage | null>(null);
  const [customerSearchCursors, setCustomerSearchCursors] = useState<(string | null)[]>([null]);
  const [customerSearchPage, setCustomerSearchPage] = useState(0);
  const [customerSearchLoading, setCustomerSearchLoading] = useState(false);
  const [customerLookupLoading, setCustomerLookupLoading] = useState(false);
  const [selectedCustomer, setSelectedCustomer] = useState<AdminUserDirectoryItem | null>(null);
  const [subscription, setSubscription] = useState<AdminSubscription | null>(null);
  const [ledger, setLedger] = useState<AdminUsageLedger[]>([]);
  const [topUpReconciliation, setTopUpReconciliation] =
    useState<TahlilAppTopUpReconciliation | null>(null);
  const [topUpReconciliationLoading, setTopUpReconciliationLoading] = useState(false);
  const [topUpReconciliationError, setTopUpReconciliationError] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [success, setSuccess] = useState<string | null>(null);
  const [featureDialogOpen, setFeatureDialogOpen] = useState(false);
  const [featureDialogReadOnly, setFeatureDialogReadOnly] = useState(false);
  const [featurePlan, setFeaturePlan] = useState<AdminPlan | null>(null);
  const [featureRows, setFeatureRows] = useState<AdminCapability[]>([]);
  const [featureReason, setFeatureReason] = useState("");
  const [featureLoading, setFeatureLoading] = useState(false);
  const [featureSaving, setFeatureSaving] = useState(false);
  const [featureError, setFeatureError] = useState<string | null>(null);
  const plansPagination = useAdminPagination(plans);
  const ledgerPagination = useAdminPagination(ledger);
  const featureRowsPagination = useAdminPagination(featureRows);
  const canLookupCustomer =
    hasPermission(user, adminPermissions.subscriptionsRead) ||
    hasPermission(user, adminPermissions.subscriptionsManage) ||
    hasPermission(user, adminPermissions.usageLedgerRead) ||
    hasPermission(user, adminPermissions.creditsAdjust);
  const canSearchCustomers = hasPermission(user, adminPermissions.usersRead) && canLookupCustomer;
  async function loadPlans() {
    if (hasPermission(user, adminPermissions.plansRead))
      try {
        setPlans(await adminApi.plans());
      } catch (e) {
        setError(showError(e));
      }
  }
  async function loadTopUpReconciliation() {
    if (!hasPermission(user, adminPermissions.billingAuditRead)) return;
    setTopUpReconciliationLoading(true);
    setTopUpReconciliationError(null);
    try {
      setTopUpReconciliation(await adminApi.tahlilAppTopUpReconciliation());
    } catch (e) {
      setTopUpReconciliationError(showError(e));
    } finally {
      setTopUpReconciliationLoading(false);
    }
  }
  useEffect(() => {
    void loadPlans();
    void loadTopUpReconciliation();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps -- load the initial admin snapshot once
  async function loadCustomerSearchPage(cursor: string | null, searchTerm = customerSearch) {
    const term = searchTerm.trim();
    if (!term) return;
    setCustomerSearchLoading(true);
    setError(null);
    try {
      setCustomerDirectory(await adminApi.userDirectory({ pageSize: 10, cursor, search: term }));
    } catch (e) {
      setCustomerDirectory(null);
      setError(showError(e));
    } finally {
      setCustomerSearchLoading(false);
    }
  }
  function searchCustomers() {
    const term = customerSearch.trim();
    if (!term) return;
    setCustomerDirectory(null);
    setCustomerSearchCursors([null]);
    setCustomerSearchPage(0);
    setSelectedCustomer(null);
    currentBillingAccount.current = "";
    setCustomerId("");
    setSubscription(null);
    setLedger([]);
    setSuccess(null);
    void loadCustomerSearchPage(null, term);
  }
  function nextCustomerSearchPage() {
    const cursor = customerDirectory?.nextCursor;
    if (!cursor) return;
    const nextPage = customerSearchPage + 1;
    setCustomerSearchCursors((cursors) => [...cursors.slice(0, nextPage), cursor]);
    setCustomerSearchPage(nextPage);
    void loadCustomerSearchPage(cursor);
  }
  function previousCustomerSearchPage() {
    if (customerSearchPage === 0) return;
    const previousPage = customerSearchPage - 1;
    setCustomerSearchPage(previousPage);
    void loadCustomerSearchPage(customerSearchCursors[previousPage] ?? null);
  }
  async function lookup(accountId = customerId) {
    const normalizedAccountId = accountId.trim();
    if (!normalizedAccountId) return;
    currentBillingAccount.current = normalizedAccountId;
    setCustomerId(normalizedAccountId);
    setError(null);
    setCustomerLookupLoading(true);
    try {
      const [nextSubscription, nextLedger] = await Promise.all([
        hasPermission(user, adminPermissions.subscriptionsRead)
          ? adminApi.subscription(normalizedAccountId)
          : Promise.resolve(null),
        hasPermission(user, adminPermissions.usageLedgerRead)
          ? adminApi.ledger(normalizedAccountId)
          : Promise.resolve([] as AdminUsageLedger[]),
      ]);
      if (currentBillingAccount.current !== normalizedAccountId) return;
      setSubscription(nextSubscription);
      setLedger(nextLedger);
    } catch (e) {
      if (currentBillingAccount.current === normalizedAccountId) setError(showError(e));
    } finally {
      if (currentBillingAccount.current === normalizedAccountId) setCustomerLookupLoading(false);
    }
  }
  async function selectCustomer(item: AdminUserDirectoryItem) {
    setSelectedCustomer(item);
    setSubscription(null);
    setLedger([]);
    const accountId = item.customerAccountId ?? item.subscription.data?.customerAccountId;
    if (!accountId) {
      currentBillingAccount.current = "";
      setCustomerId("");
      setCustomerLookupLoading(false);
      setError("برای این کاربر حساب مالی پیدا نشد یا دسترسی لازم برای بازیابی آن را ندارید.");
      return;
    }
    await lookup(accountId);
  }
  const manualLookupForm = (
    <form
      className="grid gap-2 sm:grid-cols-[minmax(0,1fr)_auto]"
      onSubmit={(event) => {
        event.preventDefault();
        void lookup();
      }}
    >
      <Input
        dir="ltr"
        aria-label="شناسه حساب مشتری"
        value={customerId}
        onChange={(event) => {
          currentBillingAccount.current = event.target.value;
          setCustomerId(event.target.value);
          setCustomerLookupLoading(false);
          setSelectedCustomer(null);
          setSubscription(null);
          setLedger([]);
        }}
        placeholder="شناسه حساب مشتری"
        className="rounded-xl border-slate-200 bg-white"
      />
      <Button
        type="submit"
        disabled={!customerId.trim() || customerLookupLoading}
        className="rounded-xl"
      >
        {customerLookupLoading ? (
          <LoaderCircle className="ml-2 size-4 animate-spin" />
        ) : (
          <RefreshCw className="ml-2 size-4" />
        )}
        بازیابی با شناسه
      </Button>
    </form>
  );
  async function addCredits() {
    const accountId = customerId;
    setError(null);
    setSuccess(null);
    try {
      await grant(accountId, async (result, amount) => {
        if (currentBillingAccount.current !== accountId) return;
        setSuccess(creditGrantMessage(result, amount, true));
        ledgerPagination.setPageIndex(0);
        await lookup(accountId);
      });
    } catch (reason) {
      if (currentBillingAccount.current === accountId) setError(showError(reason));
    }
  }
  async function changeSubscription() {
    if (!subscription) return;
    const form = await ask({
      title: "تغییر اشتراک مشتری",
      description: "طرح جدید را انتخاب کنید. گزینه بدون اشتراک، طرح فعلی را حذف می‌کند.",
      confirmLabel: "ثبت اشتراک",
      fields: [
        {
          name: "planCode",
          label: "طرح اشتراک",
          type: "select",
          initialValue: subscription.planCode ?? "",
          choices: [
            { value: "", label: "بدون اشتراک" },
            ...plans.map((plan) => ({ value: plan.code, label: `${plan.name} (${plan.code})` })),
          ],
        },
        { name: "reason", label: "دلیل تغییر", type: "textarea", required: true },
      ],
    });
    if (!form) return;
    const planCode = form.planCode;
    const reason = form.reason.trim();
    if (!reason) return;
    try {
      setSubscription(
        await adminApi.setSubscription(customerId, {
          planCode: planCode || null,
          effectiveFrom: null,
          effectiveTo: null,
          expectedRevision: subscription.revision,
          reason,
        }),
      );
      setSuccess("اشتراک ثبت شد.");
    } catch (e) {
      setError(showError(e));
    }
  }
  async function editIncludedCredits(plan: AdminPlan) {
    const form = await ask({
      title: "ویرایش اعتبار طرح",
      description: `اعتبار پایه طرح «${plan.name}» را تغییر دهید. نسخه سیاست قیمت‌گذاری و دلیل تغییر برای ممیزی ثبت می‌شوند.`,
      confirmLabel: "ذخیره تغییرات",
      fields: [
        {
          name: "includedCredits",
          label: "اعتبار طرح",
          type: "number",
          min: "0",
          initialValue: String(plan.includedCredits),
          required: true,
        },
        {
          name: "pricingPolicyVersion",
          label: "نسخه سیاست قیمت‌گذاری",
          dir: "ltr",
          initialValue: plan.pricingPolicyVersion,
          required: true,
        },
        { name: "reason", label: "دلیل تغییر", type: "textarea", required: true },
      ],
    });
    if (!form) return;
    const includedCredits = Number(form.includedCredits);
    const pricingPolicyVersion = form.pricingPolicyVersion.trim();
    const reason = form.reason.trim();
    if (
      !Number.isFinite(includedCredits) ||
      includedCredits < 0 ||
      !pricingPolicyVersion ||
      !reason
    )
      return;
    try {
      await adminApi.updatePlanIncludedCredits(plan.code, {
        includedCredits,
        pricingPolicyVersion,
        reason,
      });
      setSuccess("اعتبار طرح به‌روزرسانی شد.");
      await loadPlans();
    } catch (e) {
      setError(showError(e));
    }
  }
  async function viewCapabilities(plan: AdminPlan) {
    try {
      const rows = await adminApi.capabilities(plan.code);
      setFeaturePlan(plan);
      setFeatureRows(rows);
      setFeatureReason("");
      setFeatureError(null);
      setFeatureLoading(false);
      setFeatureDialogReadOnly(true);
      setFeatureDialogOpen(true);
    } catch (e) {
      setError(showError(e));
    }
  }
  async function editCapabilities(plan: AdminPlan) {
    setFeaturePlan(plan);
    setFeatureRows([]);
    setFeatureReason("");
    setFeatureError(null);
    setFeatureDialogReadOnly(false);
    setFeatureDialogOpen(true);
    setFeatureLoading(true);
    try {
      setFeatureRows(await adminApi.capabilities(plan.code));
    } catch (e) {
      setFeatureError(showError(e));
    } finally {
      setFeatureLoading(false);
    }
  }
  function updateCapability(index: number, patch: Partial<AdminCapability>) {
    setFeatureRows((rows) =>
      rows.map((row, rowIndex) => (rowIndex === index ? { ...row, ...patch } : row)),
    );
  }
  async function publishCapabilities() {
    if (!featurePlan) return;
    const capabilities = featureRows.map((row) => ({
      ...row,
      capabilityCode: row.capabilityCode.trim(),
      policyVersion: row.policyVersion.trim(),
      limit: row.limit == null ? null : Number(row.limit),
    }));
    if (
      capabilities.some(
        (row) =>
          !row.capabilityCode ||
          !row.policyVersion ||
          (row.limit != null && (!Number.isFinite(row.limit) || row.limit < 0)),
      )
    ) {
      setFeatureError(
        "برای هر قابلیت، کد و نسخه سیاست را وارد کنید و حد را صفر یا بیشتر قرار دهید.",
      );
      return;
    }
    if (new Set(capabilities.map((row) => row.capabilityCode)).size !== capabilities.length) {
      setFeatureError("کد هر قابلیت باید یکتا باشد.");
      return;
    }
    if (!featureReason.trim()) {
      setFeatureError("ثبت دلیل انتشار الزامی است.");
      return;
    }
    setFeatureSaving(true);
    setFeatureError(null);
    try {
      await adminApi.publishCapabilities(featurePlan.code, capabilities, featureReason.trim());
      setSuccess("نسخه قابلیت‌های طرح منتشر شد.");
      setFeatureDialogOpen(false);
    } catch (e) {
      setFeatureError(showError(e));
    } finally {
      setFeatureSaving(false);
    }
  }
  return (
    <>
      <div className="space-y-4">
        {hasPermission(user, adminPermissions.billingAuditRead) && (
          <TahlilAppTopUpReconciliationPanel />
        )}
        <Panel title="طرح‌ها">
          <Message error={error} success={success} />
          <div className="overflow-x-auto rounded-xl border border-slate-100">
            <Table className="admin-table">
              <TableHeader>
                <TableRow>
                  <TableHead>کد</TableHead>
                  <TableHead>نام</TableHead>
                  <TableHead>اعتبار</TableHead>
                  <TableHead />
                </TableRow>
              </TableHeader>
              <TableBody>
                {plansPagination.pageItems.map((plan) => (
                  <TableRow key={plan.code}>
                    <TableCell>
                      <code
                        dir="ltr"
                        className="rounded-md bg-slate-100 px-2 py-1 text-xs text-slate-700"
                      >
                        {plan.code}
                      </code>
                    </TableCell>
                    <TableCell className="font-medium">{plan.name}</TableCell>
                    <TableCell>
                      {plan.quotaMode === "Unlimited"
                        ? "نامحدود"
                        : plan.includedCredits.toLocaleString("fa-IR")}
                    </TableCell>
                    <TableCell>
                      <div className="flex flex-wrap gap-2">
                        <Button
                          size="sm"
                          variant="outline"
                          className="rounded-lg"
                          onClick={() => void viewCapabilities(plan)}
                        >
                          <Layers3 className="ml-1.5 size-3.5" /> قابلیت‌ها
                        </Button>
                        {hasPermission(user, adminPermissions.plansManage) && (
                          <>
                            {plan.quotaMode === "Finite" && (
                              <Button
                                className="rounded-lg"
                                size="sm"
                                variant="outline"
                                onClick={() => void editIncludedCredits(plan)}
                              >
                                ویرایش اعتبار
                              </Button>
                            )}
                            <Button
                              className="rounded-lg"
                              size="sm"
                              variant="outline"
                              onClick={() => void editCapabilities(plan)}
                            >
                              انتشار قابلیت
                            </Button>
                          </>
                        )}
                      </div>
                    </TableCell>
                  </TableRow>
                ))}
              </TableBody>
            </Table>
          </div>
          {!plans.length && (
            <p className="py-8 text-center text-sm text-slate-500">طرحی برای نمایش وجود ندارد.</p>
          )}
          <AdminPagination {...plansPagination} onPageChange={plansPagination.setPageIndex} />
        </Panel>
        <Panel title="حساب مشتری">
          {canSearchCustomers ? (
            <div className="mb-5 space-y-4 rounded-2xl border border-slate-200 bg-slate-50/70 p-4 sm:p-5">
              <div className="flex flex-col justify-between gap-3 sm:flex-row sm:items-end">
                <div>
                  <h3 className="text-sm font-semibold text-slate-900">جست‌وجوی مشتری</h3>
                  <p className="mt-1 text-xs leading-6 text-slate-500">
                    با ایمیل، نام، نام خانوادگی یا نام کامل جست‌وجو کنید.
                  </p>
                </div>
                <form
                  className="grid w-full gap-2 sm:max-w-xl sm:grid-cols-[minmax(0,1fr)_auto]"
                  onSubmit={(event) => {
                    event.preventDefault();
                    searchCustomers();
                  }}
                >
                  <Input
                    value={customerSearch}
                    onChange={(event) => setCustomerSearch(event.target.value)}
                    aria-label="جست‌وجوی مشتری بر اساس ایمیل یا نام"
                    placeholder="ایمیل یا نام و نام خانوادگی کاربر"
                    autoComplete="off"
                    className="rounded-xl border-slate-200 bg-white"
                  />
                  <Button
                    type="submit"
                    disabled={!customerSearch.trim() || customerSearchLoading}
                    className="rounded-xl"
                  >
                    {customerSearchLoading ? (
                      <LoaderCircle className="ml-2 size-4 animate-spin" />
                    ) : (
                      <Search className="ml-2 size-4" />
                    )}
                    جست‌وجو
                  </Button>
                </form>
              </div>
              {customerSearchLoading && (
                <div className="flex items-center gap-2 text-xs text-slate-500" role="status">
                  <LoaderCircle className="size-4 animate-spin" /> در حال جست‌وجوی مشتریان…
                </div>
              )}
              {customerDirectory && (
                <>
                  <div className="overflow-x-auto rounded-xl border border-slate-200 bg-white">
                    {customerDirectory.items.length ? (
                      <Table className="admin-table">
                        <TableHeader>
                          <TableRow>
                            <TableHead>مشتری</TableHead>
                            <TableHead>وضعیت</TableHead>
                            <TableHead>اشتراک و اعتبار</TableHead>
                            <TableHead />
                          </TableRow>
                        </TableHeader>
                        <TableBody>
                          {customerDirectory.items.map((item) => {
                            const statusLabel =
                              item.status === "enabled"
                                ? "فعال"
                                : item.status === "locked"
                                  ? "قفل‌شده"
                                  : "غیرفعال";
                            return (
                              <TableRow key={item.userId}>
                                <TableCell>
                                  <div className="min-w-48">
                                    <div className="font-medium text-slate-800">
                                      {item.displayName || "نام ثبت نشده"}
                                    </div>
                                    <div
                                      dir="ltr"
                                      className="mt-1 text-left text-xs text-slate-500"
                                    >
                                      {item.email || item.userId}
                                    </div>
                                  </div>
                                </TableCell>
                                <TableCell>
                                  <span
                                    className={`inline-flex rounded-full px-2.5 py-1 text-xs font-medium ${
                                      item.status === "enabled"
                                        ? "bg-emerald-50 text-emerald-700"
                                        : "bg-slate-100 text-slate-600"
                                    }`}
                                  >
                                    {statusLabel}
                                  </span>
                                </TableCell>
                                <TableCell>
                                  <div className="space-y-1 text-xs text-slate-600">
                                    {item.subscription.data?.planCode && (
                                      <div>
                                        طرح: {item.subscription.data.planCode} · سهمیه:{" "}
                                        {item.subscription.data.creditQuotaMode === "Unlimited"
                                          ? "نامحدود"
                                          : "محدود"}
                                      </div>
                                    )}
                                    {item.credits.data?.spendableCredits != null && (
                                      <div>
                                        اعتبار قابل استفاده:{" "}
                                        {item.credits.data.spendableCredits.toLocaleString("fa-IR")}
                                      </div>
                                    )}
                                    {!item.subscription.data?.planCode &&
                                      item.credits.data?.spendableCredits == null &&
                                      "—"}
                                  </div>
                                </TableCell>
                                <TableCell>
                                  <Button
                                    size="sm"
                                    variant="outline"
                                    className="rounded-lg"
                                    disabled={customerLookupLoading}
                                    aria-label={`بازیابی حساب ${item.displayName || item.email || item.userId}`}
                                    onClick={() => void selectCustomer(item)}
                                  >
                                    بازیابی حساب
                                  </Button>
                                </TableCell>
                              </TableRow>
                            );
                          })}
                        </TableBody>
                      </Table>
                    ) : (
                      <div className="px-4 py-8 text-center">
                        <p className="text-sm font-medium text-slate-700">مشتری‌ای پیدا نشد</p>
                        <p className="mt-1 text-xs text-slate-500">
                          املای ایمیل یا نام را بررسی کنید و دوباره جست‌وجو کنید.
                        </p>
                      </div>
                    )}
                  </div>
                  {customerDirectory.items.length > 0 && (
                    <div className="flex flex-wrap items-center justify-between gap-3 text-xs text-slate-500">
                      <span>صفحه {customerSearchPage + 1} · حداکثر ۱۰ نتیجه در هر صفحه</span>
                      <div className="flex items-center gap-2">
                        <Button
                          size="sm"
                          variant="outline"
                          className="h-8 rounded-lg px-2.5"
                          disabled={customerSearchPage === 0 || customerSearchLoading}
                          onClick={previousCustomerSearchPage}
                        >
                          <ChevronRight className="ml-1 size-4" /> قبلی
                        </Button>
                        <Button
                          size="sm"
                          variant="outline"
                          className="h-8 rounded-lg px-2.5"
                          disabled={!customerDirectory.hasMore || customerSearchLoading}
                          onClick={nextCustomerSearchPage}
                        >
                          بعدی <ChevronLeft className="mr-1 size-4" />
                        </Button>
                      </div>
                    </div>
                  )}
                </>
              )}
              <details className="border-t border-slate-200 pt-3">
                <summary className="cursor-pointer text-xs font-medium text-slate-600 hover:text-slate-900">
                  ورود مستقیم شناسه حساب
                </summary>
                <div className="mt-3">{manualLookupForm}</div>
              </details>
            </div>
          ) : (
            canLookupCustomer && <div className="mb-5">{manualLookupForm}</div>
          )}
          {selectedCustomer && (
            <div className="mb-5 flex flex-wrap items-center justify-between gap-3 rounded-xl border border-emerald-200 bg-emerald-50/70 p-4">
              <div>
                <div className="text-sm font-semibold text-slate-900">
                  {selectedCustomer.displayName || "نام ثبت نشده"}
                </div>
                <div dir="ltr" className="mt-1 text-left text-xs text-slate-600">
                  {selectedCustomer.email || selectedCustomer.userId}
                </div>
              </div>
              <div className="flex flex-wrap items-center gap-2">
                {customerId && (
                  <code
                    dir="ltr"
                    className="rounded-lg bg-white px-2.5 py-1.5 text-[11px] text-slate-600"
                  >
                    {customerId}
                  </code>
                )}
                {customerLookupLoading && (
                  <span className="flex items-center gap-1.5 text-xs text-slate-500">
                    <LoaderCircle className="size-4 animate-spin" /> در حال بازیابی
                  </span>
                )}
              </div>
            </div>
          )}
          {subscription && (
            <div className="mb-5 flex flex-wrap items-center justify-between gap-4 rounded-xl border border-slate-100 bg-slate-50/80 p-4">
              <div className="grid gap-4 text-sm sm:grid-cols-3">
                <div>
                  <span className="block text-xs text-slate-500">طرح فعال</span>
                  <span className="mt-1 block font-semibold text-slate-800">
                    {subscription.planCode ?? "بدون طرح"}
                  </span>
                  <span className="mt-1 block text-xs text-slate-500">
                    سهمیه: {subscription.creditQuotaMode === "Unlimited" ? "نامحدود" : "محدود"}
                  </span>
                  {subscription.subscriptionExpiresAtUtc && (
                    <span className="mt-1 block text-xs text-slate-500">
                      تا {dateLabel(subscription.subscriptionExpiresAtUtc)}
                    </span>
                  )}
                </div>
                <div>
                  <span className="block text-xs text-slate-500">نوع حساب</span>
                  <span className="mt-1 block font-semibold text-slate-800">
                    {subscription.accountType}
                  </span>
                </div>
                <div>
                  <span className="block text-xs text-slate-500">نسخه اشتراک</span>
                  <span className="mt-1 block font-semibold text-slate-800">
                    {subscription.revision.toLocaleString("fa-IR")}
                  </span>
                </div>
              </div>
              {hasPermission(user, adminPermissions.subscriptionsManage) && (
                <Button
                  className="rounded-xl"
                  size="sm"
                  variant="outline"
                  onClick={() => void changeSubscription()}
                >
                  تغییر اشتراک
                </Button>
              )}
            </div>
          )}
          {hasPermission(user, adminPermissions.creditsAdjust) && customerId && (
            <Button
              className="mb-4 rounded-xl"
              disabled={creditSaving}
              onClick={() => void addCredits()}
            >
              {creditSaving ? (
                <LoaderCircle className="ml-2 size-4 animate-spin" />
              ) : (
                <Plus className="ml-2 size-4" />
              )}
              افزودن اعتبار
            </Button>
          )}
          <div className="overflow-x-auto rounded-xl border border-slate-100">
            <Table className="admin-table">
              <TableHeader>
                <TableRow>
                  <TableHead>زمان</TableHead>
                  <TableHead>عملیات</TableHead>
                  <TableHead>اعتبار</TableHead>
                  <TableHead>وضعیت</TableHead>
                </TableRow>
              </TableHeader>
              <TableBody>
                {ledgerPagination.pageItems.map((row) => {
                  const isManualCreditGrant = row.operationCode === "Billing.ManualAdjustment";
                  return (
                    <TableRow key={row.id}>
                      <TableCell>{new Date(row.occurredAt).toLocaleString("fa-IR")}</TableCell>
                      <TableCell>
                        <div className="font-medium">
                          {isManualCreditGrant ? "افزودن دستی اعتبار" : row.operationCode}
                        </div>
                        {row.creditQuotaMode === "Unlimited" && (
                          <div className="mt-1 text-xs text-slate-500">
                            نامحدود · تا {dateLabel(row.subscriptionExpiresAtUtc)}
                          </div>
                        )}
                        {isManualCreditGrant && row.auditDescription && (
                          <div className="mt-1 max-w-md whitespace-normal text-xs leading-5 text-slate-500">
                            دلیل: {row.auditDescription}
                          </div>
                        )}
                      </TableCell>
                      <TableCell
                        className={
                          row.credits < 0
                            ? "font-semibold text-rose-700"
                            : "font-semibold text-emerald-700"
                        }
                      >
                        {isManualCreditGrant ? "+" : ""}
                        {row.credits.toLocaleString("fa-IR")}
                      </TableCell>
                      <TableCell>
                        {isManualCreditGrant ? "ثبت‌شده" : (row.completionStatus ?? row.entryType)}
                      </TableCell>
                    </TableRow>
                  );
                })}
              </TableBody>
            </Table>
          </div>
          {!ledger.length && (
            <p className="py-8 text-center text-sm text-slate-500">
              پس از جست‌وجوی حساب، سوابق اعتبار اینجا نمایش داده می‌شود.
            </p>
          )}
          <AdminPagination {...ledgerPagination} onPageChange={ledgerPagination.setPageIndex} />
        </Panel>
      </div>
      <Dialog
        open={featureDialogOpen}
        onOpenChange={(open) => {
          if (!featureSaving) setFeatureDialogOpen(open);
        }}
      >
        <DialogContent
          dir="rtl"
          className="light scheme-light max-h-[92vh] overflow-y-auto rounded-2xl border-slate-200 p-0 text-right shadow-2xl sm:max-w-3xl"
        >
          <DialogHeader className="border-b border-slate-100 px-6 py-5 text-right">
            <DialogTitle className="text-base font-bold text-slate-900">
              {featureDialogReadOnly ? "قابلیت‌های طرح" : "انتشار قابلیت‌های طرح"}
              {featurePlan ? ` · ${featurePlan.name}` : ""}
            </DialogTitle>
            <DialogDescription className="pt-1 leading-6 text-slate-500">
              {featureDialogReadOnly
                ? "قابلیت‌ها و محدودیت‌های تعریف‌شده برای این طرح."
                : "قابلیت‌ها را ساختاریافته ویرایش کنید و نسخه جدید را همراه با دلیل انتشار ثبت کنید."}
            </DialogDescription>
          </DialogHeader>
          <div className="space-y-4 px-5 py-5 sm:px-6">
            {featureLoading ? (
              <Loading active />
            ) : featureRows.length ? (
              <div className="space-y-3">
                {featureRowsPagination.pageItems.map((row, index) => {
                  const rowIndex = featureRowsPagination.pageIndex * 10 + index;
                  return (
                    <section
                      key={`${rowIndex}-${row.capabilityCode}`}
                      className="grid gap-3 rounded-xl border border-slate-200 bg-slate-50/70 p-4 sm:grid-cols-2 xl:grid-cols-[minmax(0,1.2fr)_minmax(0,1fr)_minmax(120px,.7fr)_auto]"
                    >
                      <label className="text-xs font-medium text-slate-600">
                        کد قابلیت
                        <Input
                          dir="ltr"
                          disabled={featureDialogReadOnly}
                          value={row.capabilityCode}
                          onChange={(event) =>
                            updateCapability(rowIndex, { capabilityCode: event.target.value })
                          }
                          className="mt-1.5 rounded-lg bg-white text-left"
                          placeholder="feature.code"
                        />
                      </label>
                      <label className="text-xs font-medium text-slate-600">
                        نسخه سیاست
                        <Input
                          dir="ltr"
                          disabled={featureDialogReadOnly}
                          value={row.policyVersion}
                          onChange={(event) =>
                            updateCapability(rowIndex, { policyVersion: event.target.value })
                          }
                          className="mt-1.5 rounded-lg bg-white text-left"
                          placeholder="v1"
                        />
                      </label>
                      <label className="text-xs font-medium text-slate-600">
                        سقف استفاده
                        <Input
                          type="number"
                          min="0"
                          dir="ltr"
                          disabled={featureDialogReadOnly}
                          value={row.limit ?? ""}
                          onChange={(event) =>
                            updateCapability(rowIndex, {
                              limit: event.target.value === "" ? null : Number(event.target.value),
                            })
                          }
                          className="mt-1.5 rounded-lg bg-white"
                          placeholder="بدون محدودیت"
                        />
                      </label>
                      <div className="flex items-center justify-between gap-3 sm:col-span-2 xl:col-span-1 xl:justify-center">
                        <label className="flex items-center gap-2 text-xs font-medium text-slate-600">
                          <Switch
                            disabled={featureDialogReadOnly}
                            checked={row.isEnabled}
                            onCheckedChange={(checked) =>
                              updateCapability(rowIndex, { isEnabled: checked })
                            }
                          />
                          {row.isEnabled ? "فعال" : "غیرفعال"}
                        </label>
                        {!featureDialogReadOnly && (
                          <Button
                            type="button"
                            size="icon"
                            variant="ghost"
                            className="size-8 rounded-lg text-rose-600 hover:bg-rose-50"
                            aria-label="حذف قابلیت"
                            onClick={() =>
                              setFeatureRows((rows) =>
                                rows.filter((_, currentIndex) => currentIndex !== rowIndex),
                              )
                            }
                          >
                            <X className="size-4" />
                          </Button>
                        )}
                      </div>
                    </section>
                  );
                })}
              </div>
            ) : (
              <div className="rounded-xl border border-dashed border-slate-300 bg-slate-50 px-4 py-8 text-center text-sm text-slate-500">
                {featureDialogReadOnly
                  ? "قابلیتی برای این طرح ثبت نشده است."
                  : "هنوز قابلیتی اضافه نشده است."}
              </div>
            )}
            {featureRows.length > 10 && (
              <AdminPagination
                {...featureRowsPagination}
                onPageChange={featureRowsPagination.setPageIndex}
              />
            )}
            {!featureDialogReadOnly && !featureLoading && (
              <Button
                type="button"
                variant="outline"
                className="w-full rounded-xl border-dashed"
                onClick={() =>
                  setFeatureRows((rows) => [
                    ...rows,
                    {
                      capabilityCode: "",
                      policyVersion: featurePlan?.pricingPolicyVersion ?? "",
                      isEnabled: true,
                      limit: null,
                    },
                  ])
                }
              >
                <Plus className="ml-2 size-4" /> افزودن قابلیت
              </Button>
            )}
            {!featureDialogReadOnly && (
              <label className="block text-sm font-medium text-slate-700">
                دلیل انتشار
                <Textarea
                  value={featureReason}
                  onChange={(event) => {
                    setFeatureReason(event.target.value);
                    setFeatureError(null);
                  }}
                  className="mt-1.5 min-h-20 rounded-xl border-slate-200"
                  placeholder="دلیل تغییر نسخه قابلیت‌های این طرح را بنویسید"
                />
              </label>
            )}
            {featureError && (
              <p role="alert" className="rounded-lg bg-rose-50 p-3 text-sm text-rose-700">
                {featureError}
              </p>
            )}
          </div>
          <DialogFooter className="gap-2 border-t border-slate-100 bg-slate-50/70 px-6 py-4 sm:space-x-0">
            {featureDialogReadOnly ? (
              <Button
                type="button"
                className="rounded-xl"
                onClick={() => setFeatureDialogOpen(false)}
              >
                بستن
              </Button>
            ) : (
              <>
                <Button
                  type="button"
                  variant="outline"
                  className="rounded-xl"
                  onClick={() => setFeatureDialogOpen(false)}
                >
                  انصراف
                </Button>
                <Button
                  type="button"
                  className="rounded-xl"
                  disabled={featureLoading || featureSaving}
                  onClick={() => void publishCapabilities()}
                >
                  {featureSaving && <LoaderCircle className="ml-2 size-4 animate-spin" />}
                  انتشار نسخه
                </Button>
              </>
            )}
          </DialogFooter>
        </DialogContent>
      </Dialog>
      {actionDialog}
    </>
  );
}

function AuditsPanel({ user }: { user: AuthUser }) {
  const [security, setSecurity] = useState<AdminAudit[]>([]);
  const [billing, setBilling] = useState<AdminAudit[]>([]);
  const [error, setError] = useState<string | null>(null);
  const rows = [...security, ...billing].sort((a, b) => b.occurredAt.localeCompare(a.occurredAt));
  const pagination = useAdminPagination(rows);
  async function load() {
    try {
      if (hasPermission(user, adminPermissions.securityAuditRead))
        setSecurity(await adminApi.securityAudits());
      if (hasPermission(user, adminPermissions.billingAuditRead))
        setBilling(await adminApi.billingAudits());
    } catch (e) {
      setError(showError(e));
    }
  }
  useEffect(() => {
    void load();
  }, []); // eslint-disable-line react-hooks/exhaustive-deps -- load the initial admin snapshot once
  return (
    <Panel title="رویدادهای ممیزی">
      <div className="mb-4 flex items-center justify-between gap-3">
        <Message error={error} />
        <Button
          size="sm"
          variant="outline"
          className="mr-auto rounded-xl"
          onClick={() => void load()}
        >
          <RefreshCw className="ml-2 size-4" /> تازه‌سازی
        </Button>
      </div>
      <AuditTable rows={pagination.pageItems} />
      {!rows.length && (
        <p className="py-8 text-center text-sm text-slate-500">رویدادی برای نمایش وجود ندارد.</p>
      )}
      <AdminPagination {...pagination} onPageChange={pagination.setPageIndex} />
    </Panel>
  );
}
function AuditTable({ rows }: { rows: AdminAudit[] }) {
  return (
    <div className="overflow-x-auto rounded-xl border border-slate-100">
      <Table className="admin-table">
        <TableHeader>
          <TableRow>
            <TableHead>زمان</TableHead>
            <TableHead>عملیات</TableHead>
            <TableHead>هدف</TableHead>
            <TableHead>دلیل</TableHead>
            <TableHead>شناسه همبستگی</TableHead>
            <TableHead>شواهد</TableHead>
          </TableRow>
        </TableHeader>
        <TableBody>
          {rows.map((row) => (
            <TableRow key={row.auditId ?? row.id}>
              <TableCell>{new Date(row.occurredAt).toLocaleString("fa-IR")}</TableCell>
              <TableCell>{row.actionCode}</TableCell>
              <TableCell>
                {row.targetType}: {row.targetId}
              </TableCell>
              <TableCell>{row.reason ?? "-"}</TableCell>
              <TableCell className="max-w-40 truncate mono text-xs">{row.correlationId}</TableCell>
              <TableCell className="max-w-64 truncate text-xs">
                {row.before || row.after || "-"}
              </TableCell>
            </TableRow>
          ))}
        </TableBody>
      </Table>
    </div>
  );
}
