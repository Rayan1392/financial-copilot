// Item classes of the shared admin sidebar (`admin-sidebar.tsx`), kept apart so that file only exports components.

/** One-line item; below lg the items form a scrolling row. */
const sidebarItemBase =
  "group relative flex min-w-max items-center gap-3 rounded-lg px-3 py-2.5 text-right text-sm transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald-300/70 lg:h-9 lg:w-full lg:min-w-0 lg:py-0";

export function sidebarItemClass(active: boolean) {
  return `${sidebarItemBase} ${
    active
      ? "bg-emerald-400/[0.12] font-semibold text-white lg:before:absolute lg:before:inset-y-2 lg:before:start-0 lg:before:w-[3px] lg:before:rounded-full lg:before:bg-emerald-300"
      : "text-slate-300 hover:bg-white/[0.06] hover:text-white"
  }`;
}
