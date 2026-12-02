import { Activity, ArrowUpLeft, type LucideIcon } from "lucide-react";

// The admin console's dark sidebar, shared by /admin and the «عملیات داده» pages (change 037 look, change 055 reuse).
// On lg it fills its column: brand header and account card stay put, only the menu scrolls (BUG-092).
// Below lg it is a block above the page and its menus are horizontal scrolling rows.

/** Icon, label and optional trailing tag or external mark of a sidebar item. */
export function SidebarItemContent({
  icon: Icon,
  label,
  active = false,
  tag,
  external = false,
}: {
  icon: LucideIcon;
  label: string;
  active?: boolean;
  tag?: string;
  external?: boolean;
}) {
  return (
    <>
      <Icon
        aria-hidden="true"
        className={`size-[18px] shrink-0 ${active ? "text-emerald-300" : "text-slate-400 group-hover:text-slate-200"}`}
      />
      <span className="min-w-0 flex-1 lg:truncate">{label}</span>
      {tag && (
        <span className="shrink-0 rounded-md bg-white/[0.08] px-1.5 py-0.5 text-[10px] font-medium text-slate-300">
          {tag}
        </span>
      )}
      {external && (
        <ArrowUpLeft
          aria-hidden="true"
          className="hidden size-3.5 shrink-0 text-slate-500 group-hover:text-slate-300 lg:block"
        />
      )}
    </>
  );
}

export function SidebarGroupHeading({
  first,
  children,
}: {
  first: boolean;
  children: React.ReactNode;
}) {
  return (
    <p
      className={`hidden px-3 pb-1.5 text-[11px] font-semibold text-slate-400 lg:block ${first ? "pt-1" : "pt-4"}`}
    >
      {children}
    </p>
  );
}

export function AdminSidebar({
  subtitle,
  email,
  children,
}: {
  subtitle: string;
  email: string;
  children: React.ReactNode;
}) {
  return (
    <aside className="flex min-w-0 flex-col bg-[#111c2f] px-4 py-4 text-white lg:h-full lg:min-h-0 lg:overflow-hidden lg:p-0">
      <div className="flex shrink-0 items-center gap-3 px-2 pb-4 lg:border-b lg:border-white/[0.06] lg:px-6 lg:py-4">
        <div className="flex size-9 shrink-0 items-center justify-center rounded-xl bg-emerald-400 text-[#10243a] shadow-lg shadow-emerald-950/30">
          <Activity className="size-5" />
        </div>
        <div className="min-w-0">
          <p className="truncate text-sm font-bold tracking-tight">Financial Copilot</p>
          <p className="mt-0.5 text-xs text-slate-400">{subtitle}</p>
        </div>
      </div>

      <div
        data-testid="admin-sidebar-menu"
        className="min-w-0 lg:min-h-0 lg:flex-1 lg:overflow-y-auto lg:overscroll-contain lg:px-3 lg:py-3 lg:[scrollbar-color:rgb(255_255_255/0.18)_transparent] lg:[scrollbar-width:thin]"
      >
        {children}
      </div>

      <div className="hidden shrink-0 border-t border-white/[0.06] px-4 py-2.5 lg:block">
        <div className="flex items-center gap-3 rounded-xl px-2 py-1.5">
          <div className="flex size-8 shrink-0 items-center justify-center rounded-full bg-slate-700 text-xs font-bold text-slate-100">
            {email.slice(0, 1).toLocaleUpperCase()}
          </div>
          <div className="min-w-0">
            <p className="text-xs font-semibold text-slate-100">مدیر پنل</p>
            <p className="mt-0.5 truncate text-[11px] text-slate-400" dir="ltr">
              {email}
            </p>
          </div>
        </div>
      </div>
    </aside>
  );
}
