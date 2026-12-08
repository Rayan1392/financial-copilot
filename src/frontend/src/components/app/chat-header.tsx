import { Link, type LinkProps } from "@tanstack/react-router";
import { useEffect, useState } from "react";
import {
  Binoculars,
  BookOpenText,
  DeviceMobile,
  FileMagnifyingGlass,
  GearSix,
  House,
  Moon,
  Newspaper,
  Question,
  Sun,
  type Icon,
} from "@phosphor-icons/react";
import { HeaderAccount } from "@/components/app/header-account";
import { HeaderHint, HeaderHintProvider } from "@/components/app/header-hint";
import { SapioMark } from "@/components/app/sapio-mark";
import { useTheme } from "@/components/app/theme-toggle";
import {
  adminPermissions,
  canAccessAdmin,
  hasPermission,
} from "@/integrations/financial-copilot/admin-permissions";
import {
  getStoredAuthenticatedUser,
  subscribeToAuthChanges,
} from "@/integrations/financial-copilot/auth";
import { useExperienceSwitch } from "@/lib/experience/use-experience-switch";
import { MARKET_GUIDE_TITLE } from "@/lib/market-guide/catalog";
import { PRODUCT_GUIDE_TITLE } from "@/lib/product-guide/guide";

/*
 * Icon-only header buttons, sized by the header's own width (container queries, not the viewport):
 * 44px with a 24px icon from 48rem, 40px/22px from 42rem, and 36px/20px below that, where both side
 * panels squeeze the header to ~416px at a 1024px viewport and an admin sees nine buttons.
 */
const ITEM_BASE =
  "group relative flex size-9 shrink-0 items-center justify-center rounded-2xl transition-colors duration-150 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/50 @2xl:size-10 @3xl:size-11";
const ITEM_IDLE = "text-muted-foreground hover:bg-surface-2 hover:text-foreground";
const ITEM_ACTIVE = "bg-emerald-soft text-emerald ring-1 ring-inset ring-emerald/25";
const ICON_CLASS =
  "size-5 shrink-0 transition-transform duration-200 ease-out group-hover:-translate-y-0.5 @2xl:size-[22px] @3xl:size-6";

/** Small dot under the active icon, so the current page reads without colour alone. */
function ActiveDot() {
  return (
    <span
      aria-hidden="true"
      data-testid="header-active-dot"
      className="absolute inset-x-0 bottom-1 mx-auto size-1 rounded-full bg-emerald"
    />
  );
}

/**
 * One header destination: an icon with its name as the accessible name (aria-label) and as the hover
 * and focus hint. TanStack sets aria-current="page" on the active link; the active one gets the filled
 * icon, the tinted background and a dot.
 */
function HeaderNavLink({
  to,
  label,
  icon: IconComponent,
  search,
  exact = false,
}: {
  to: LinkProps["to"];
  label: string;
  icon: Icon;
  search?: LinkProps["search"];
  exact?: boolean;
}) {
  return (
    <HeaderHint label={label}>
      <Link
        to={to}
        search={search}
        activeOptions={{ exact, includeSearch: false }}
        className={ITEM_BASE}
        inactiveProps={{ className: ITEM_IDLE }}
        activeProps={{ className: ITEM_ACTIVE }}
        aria-label={label}
      >
        {({ isActive }) => (
          <>
            <IconComponent
              aria-hidden="true"
              weight={isActive ? "fill" : "duotone"}
              className={ICON_CLASS}
            />
            {isActive && <ActiveDot />}
          </>
        )}
      </Link>
    </HeaderHint>
  );
}

function HeaderIconButton({
  label,
  icon: IconComponent,
  onClick,
  iconClassName = "",
}: {
  label: string;
  icon: Icon;
  onClick: () => void;
  iconClassName?: string;
}) {
  return (
    <HeaderHint label={label}>
      <button
        type="button"
        onClick={onClick}
        className={`${ITEM_BASE} ${ITEM_IDLE}`}
        aria-label={label}
      >
        <IconComponent
          aria-hidden="true"
          weight="duotone"
          className={`${ICON_CLASS} ${iconClassName}`}
        />
      </button>
    </HeaderHint>
  );
}

function GroupDivider() {
  return <span aria-hidden="true" className="mx-1 hidden h-6 w-px bg-hairline @2xl:block" />;
}

/**
 * Desktop top bar. Where the conversation sidebar is shown (md and up inside the app layout) the
 * brand lives only in the sidebar; the header shows it only where no sidebar exists.
 */
export function ChatHeader({ withSidebar = false }: { withSidebar?: boolean }) {
  const [showAdmin, setShowAdmin] = useState(false);
  const [showMonthlyBackfill, setShowMonthlyBackfill] = useState(false);
  const { switchToMobile } = useExperienceSwitch();
  const { theme, toggleTheme } = useTheme();

  useEffect(() => {
    const updateAccess = () => {
      const user = getStoredAuthenticatedUser();
      setShowAdmin(canAccessAdmin(user));
      setShowMonthlyBackfill(
        hasPermission(user, adminPermissions.noavaranMonthlyBackfillExecute) ||
          hasPermission(user, adminPermissions.dataSyncManage),
      );
    };
    updateAccess();
    return subscribeToAuthChanges(updateAccess);
  }, []);

  return (
    <header className="@container h-16 border-b border-hairline flex items-center justify-between gap-2 px-3 sm:gap-3 xl:px-6 flex-shrink-0">
      <div className="flex min-w-0 items-center gap-4">
        <HeaderAccount />
        <Link
          to="/chat"
          data-testid="header-brand"
          className={`min-h-11 shrink-0 items-center gap-2 rounded-xl px-2 text-foreground transition hover:bg-emerald-soft/50 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-emerald/40 ${withSidebar ? "flex md:hidden" : "flex"}`}
          aria-label="ساپیو"
        >
          <SapioMark className="size-8 text-emerald" />
          <span className="hidden text-base font-bold sm:inline">ساپیو</span>
        </Link>
      </div>
      <HeaderHintProvider delayDuration={250} skipDelayDuration={400}>
        <div className="flex shrink-0 items-center gap-0 @3xl:gap-1">
          <nav
            aria-label="ناوبری اصلی"
            className="flex items-center gap-0 rounded-[1.25rem] border border-hairline bg-surface/60 p-0.5 @2xl:gap-0.5 @2xl:p-1 @3xl:gap-1"
          >
            <HeaderNavLink to="/chat" exact label="خانه" icon={House} />
            <HeaderNavLink to="/followed-symbols" label="دیده‌بان" icon={Binoculars} />
            <HeaderNavLink to="/disclosures" label="اطلاعیه‌های کدال" icon={Newspaper} />
            <GroupDivider />
            <HeaderNavLink
              to="/market-guide"
              search={{ source: "desktop" }}
              label={MARKET_GUIDE_TITLE}
              icon={BookOpenText}
            />
            <HeaderNavLink
              to="/guide"
              search={{ source: "desktop" }}
              label={PRODUCT_GUIDE_TITLE}
              icon={Question}
            />
            {(showMonthlyBackfill || showAdmin) && <GroupDivider />}
            {showMonthlyBackfill && (
              <HeaderNavLink
                to="/getCompanyId"
                label="دریافت تولید و فروش"
                icon={FileMagnifyingGlass}
              />
            )}
            {showAdmin && <HeaderNavLink to="/admin" label="پنل مدیریت" icon={GearSix} />}
          </nav>
          <GroupDivider />
          <HeaderIconButton label="نسخه موبایل" icon={DeviceMobile} onClick={switchToMobile} />
          <HeaderIconButton
            label={theme === "dark" ? "تغییر به تم روشن" : "تغییر به تم تیره"}
            icon={theme === "dark" ? Sun : Moon}
            onClick={toggleTheme}
            iconClassName={theme === "dark" ? "group-hover:rotate-45" : "group-hover:-rotate-12"}
          />
        </div>
      </HeaderHintProvider>
    </header>
  );
}
