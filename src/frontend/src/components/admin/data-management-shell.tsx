import { Link, useRouterState } from "@tanstack/react-router";
import {
  Activity,
  Archive,
  ArrowRight,
  CandlestickChart,
  ChevronLeft,
  Database,
  Factory,
  GitCompare,
  KeyRound,
  LayoutGrid,
  Link2,
  PieChart,
  Plug,
  Users,
  Warehouse,
  Waves,
  type LucideIcon,
} from "lucide-react";
import { AdminSidebar, SidebarGroupHeading, SidebarItemContent } from "./admin-sidebar";
import { sidebarItemClass } from "./admin-sidebar-styles";

// Change 055 data-operations-redesign: the «عملیات داده» console uses the admin console's dark sidebar (change 037)
// with grouped items. On lg the console fills the screen and only the menu and the page content scroll.

type NavItem = {
  label: string;
  to: string;
  icon: LucideIcon;
  tag?: string;
  /** Opens a page outside this console. */
  external?: boolean;
  /** Other paths that belong to this item (detail pages). */
  alsoActiveOn?: string[];
};

type NavGroup = { id: string; label: string | null; items: NavItem[] };

const navGroups: NavGroup[] = [
  {
    id: "overview",
    label: null,
    items: [{ label: "نمای کلی", to: "/admin/data", icon: LayoutGrid }],
  },
  {
    id: "sources",
    label: "منابع داده",
    items: [
      { label: "ورود آرشیو نواوران", to: "/admin/data/archive", icon: Archive },
      { label: "رابط فعلی نواوران", to: "/admin/data/noavaran", icon: Plug },
      { label: "پل StockMarketDB", to: "/admin/data/stockmarket", icon: Database, tag: "موقت" },
      { label: "CyclicalWaves v2", to: "/admin/data/cyclicalwaves-v2", icon: Waves },
      { label: "سهامداران عمده", to: "/admin/data/shareholders", icon: Users },
      { label: "پوشش داده تکنیکال", to: "/admin/data/technical", icon: CandlestickChart },
      { label: "بورس کالا", to: "/admin/data/ime", icon: Warehouse },
    ],
  },
  {
    id: "manual",
    label: "ورود دستی",
    items: [
      {
        label: "پرتفوی صندوق‌ها",
        to: "/admin/fund-portfolio",
        icon: PieChart,
        alsoActiveOn: ["/admin/data-management/fund-reports"],
      },
      { label: "نگاشت صندوق‌ها", to: "/admin/data/fund-mapping", icon: Link2 },
      {
        label: "دریافت تولید و فروش ماهانه",
        to: "/admin/getCompanyId",
        icon: Factory,
      },
    ],
  },
  {
    id: "data-tools",
    label: "ابزارهای داده",
    items: [
      { label: "ابزارهای داده (MCP)", to: "/admin/data/mcp", icon: KeyRound, tag: "آزمایشی" },
    ],
  },
  {
    id: "monitoring",
    label: "پایش",
    items: [
      { label: "پایش زنده", to: "/admin/data/monitor", icon: Activity },
      {
        label: "تطبیق داده‌ها",
        to: "/admin/data/reconciliation",
        icon: GitCompare,
        tag: "به‌زودی",
      },
    ],
  },
];

const allItems = navGroups.flatMap((group) => group.items);

function isDataNavItemActive(to: string, path: string) {
  const item = allItems.find((candidate) => candidate.to === to);
  if (!item || item.external) return false;
  const normalized = path.length > 1 ? path.replace(/\/+$/, "") : path;
  if (item.to === "/admin/data") return normalized === "/admin/data";
  const prefixes = [item.to, ...(item.alsoActiveOn ?? [])];
  return prefixes.some((prefix) => normalized === prefix || normalized.startsWith(`${prefix}/`));
}

const crumbLink =
  "rounded hover:text-slate-900 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-500/40";

export function DataManagementShell({
  email,
  children,
}: {
  email: string;
  children: React.ReactNode;
}) {
  const currentPath = useRouterState({ select: (state) => state.location.pathname });
  const activeItem = allItems.find((item) => isDataNavItemActive(item.to, currentPath));
  const subPage = activeItem && activeItem.to !== "/admin/data" ? activeItem : undefined;

  return (
    <div
      dir="rtl"
      className="light scheme-light min-h-screen bg-slate-50 text-slate-900 lg:grid lg:h-dvh lg:grid-cols-[280px_minmax(0,1fr)] lg:overflow-hidden"
    >
      <AdminSidebar subtitle="عملیات داده" email={email}>
        <nav
          aria-label="منوی عملیات داده"
          className="flex gap-1 overflow-x-auto pb-1 lg:block lg:overflow-visible lg:pb-0"
        >
          <Link to="/admin" className={sidebarItemClass(false)}>
            <SidebarItemContent icon={ArrowRight} label="بازگشت به پنل مدیریت" />
          </Link>
          <div
            aria-hidden="true"
            className="hidden lg:my-2 lg:block lg:border-t lg:border-white/[0.06]"
          />
          {navGroups.map((group, index) => (
            // Below lg the groups dissolve into one horizontal row; on desktop each has its own heading.
            <div key={group.id} className="contents lg:block">
              {group.label && (
                <SidebarGroupHeading first={index === 0}>{group.label}</SidebarGroupHeading>
              )}
              <div className="contents lg:flex lg:flex-col lg:gap-0.5">
                {group.items.map((item) => {
                  const active = item === activeItem;
                  return (
                    <Link
                      key={item.to}
                      to={item.to}
                      aria-current={active ? "page" : undefined}
                      title={item.external ? `${item.label} (صفحهٔ جداگانه)` : undefined}
                      className={sidebarItemClass(active)}
                    >
                      <SidebarItemContent
                        icon={item.icon}
                        label={item.label}
                        active={active}
                        tag={item.tag}
                        external={item.external}
                      />
                    </Link>
                  );
                })}
              </div>
            </div>
          ))}
        </nav>
      </AdminSidebar>

      <div className="min-w-0 lg:overflow-y-auto">
        <header className="border-b border-slate-200/80 bg-white/90 px-4 py-3 backdrop-blur sm:px-7 lg:sticky lg:top-0 lg:z-10 lg:px-10">
          <nav aria-label="مسیر صفحه" className="mx-auto max-w-[1500px]">
            <ol className="flex flex-wrap items-center gap-1.5 text-xs text-slate-500">
              <li>
                <Link to="/admin" className={crumbLink}>
                  مدیریت
                </Link>
              </li>
              <li aria-hidden="true">
                <ChevronLeft className="size-3.5 text-slate-300" />
              </li>
              <li>
                {subPage ? (
                  <Link to="/admin/data" className={crumbLink}>
                    عملیات داده
                  </Link>
                ) : (
                  <span aria-current="page" className="font-semibold text-slate-900">
                    عملیات داده
                  </span>
                )}
              </li>
              {subPage && (
                <>
                  <li aria-hidden="true">
                    <ChevronLeft className="size-3.5 text-slate-300" />
                  </li>
                  <li aria-current="page" className="font-semibold text-slate-900">
                    {subPage.label}
                  </li>
                </>
              )}
            </ol>
          </nav>
        </header>
        <main className="mx-auto w-full max-w-[1500px] min-w-0 p-4 sm:p-7 lg:px-10 lg:py-8">
          {children}
        </main>
      </div>
    </div>
  );
}
