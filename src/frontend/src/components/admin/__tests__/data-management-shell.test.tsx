import { render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";

const router = vi.hoisted(() => ({ pathname: "/admin/data" }));

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children, to, ...props }: { children: React.ReactNode; to: string }) => (
    <a href={to} {...props}>
      {children}
    </a>
  ),
  useRouterState: ({
    select,
  }: {
    select: (state: { location: { pathname: string } }) => unknown;
  }) => select({ location: { pathname: router.pathname } }),
}));

const { DataManagementShell } = await import("../data-management-shell");

function renderShell(pathname: string) {
  router.pathname = pathname;
  return render(
    <DataManagementShell email="admin@example.com">
      <p>محتوای صفحه</p>
    </DataManagementShell>,
  );
}

describe("DataManagementShell (change 055)", () => {
  it("shows the grouped menu, the back item and the getCompanyId link", () => {
    renderShell("/admin/data");

    const menu = screen.getByRole("navigation", { name: "منوی عملیات داده" });
    expect(within(menu).getByRole("link", { name: "بازگشت به پنل مدیریت" })).toHaveAttribute(
      "href",
      "/admin",
    );
    for (const group of ["منابع داده", "ورود دستی", "پایش"])
      expect(within(menu).getByText(group)).toBeInTheDocument();
    expect(within(menu).getByRole("link", { name: /پل StockMarketDB/ })).toHaveTextContent("موقت");
    expect(within(menu).getByRole("link", { name: /تطبیق داده‌ها/ })).toHaveTextContent("به‌زودی");
    expect(within(menu).getByRole("link", { name: /دریافت تولید و فروش ماهانه/ })).toHaveAttribute(
      "href",
      "/admin/getCompanyId",
    );
    expect(within(menu).getByRole("link", { name: "نمای کلی" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(screen.getByText("محتوای صفحه")).toBeInTheDocument();
    expect(screen.getByText("admin@example.com")).toBeInTheDocument();
  });

  it("marks the current page and shows it in the breadcrumb", () => {
    renderShell("/admin/data/cyclicalwaves-v2");

    const menu = screen.getByRole("navigation", { name: "منوی عملیات داده" });
    expect(within(menu).getByRole("link", { name: "CyclicalWaves v2" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(menu).getByRole("link", { name: "نمای کلی" })).not.toHaveAttribute(
      "aria-current",
    );

    const crumbs = screen.getByRole("navigation", { name: "مسیر صفحه" });
    expect(within(crumbs).getByRole("link", { name: "عملیات داده" })).toHaveAttribute(
      "href",
      "/admin/data",
    );
    expect(within(crumbs).getByText("CyclicalWaves v2")).toHaveAttribute("aria-current", "page");
  });

  it("marks the monthly report page as the current page of the console", () => {
    renderShell("/admin/getCompanyId");
    const menu = screen.getByRole("navigation", { name: "منوی عملیات داده" });
    expect(within(menu).getByRole("link", { name: "دریافت تولید و فروش ماهانه" })).toHaveAttribute(
      "aria-current",
      "page",
    );
  });

  it("keeps the fund-portfolio item active on its detail and report pages", () => {
    renderShell("/admin/fund-portfolio/123");
    const menu = screen.getByRole("navigation", { name: "منوی عملیات داده" });
    expect(within(menu).getByRole("link", { name: "پرتفوی صندوق‌ها" })).toHaveAttribute(
      "aria-current",
      "page",
    );
  });
});
