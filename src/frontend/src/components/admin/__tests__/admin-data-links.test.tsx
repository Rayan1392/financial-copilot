import { render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { AdminPage } from "../admin-page";

// BUG-091: the redesigned admin sidebar lost the links to the data pages.

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children, to, ...props }: { children: React.ReactNode; to: string }) => (
    <a href={to} {...props}>
      {children}
    </a>
  ),
}));

// Admin calls stay pending; this test only reads the sidebar.
vi.mock("@/integrations/financial-copilot/admin-client", async (importOriginal) => {
  const actual =
    await importOriginal<typeof import("@/integrations/financial-copilot/admin-client")>();
  return {
    ...actual,
    adminApi: new Proxy({}, { get: () => () => new Promise(() => {}) }),
  };
});

function user(permissions: string[]) {
  return { userId: "admin", email: "admin@example.test", tenantId: "t", roles: [], permissions };
}

describe("admin sidebar data links", () => {
  it("lists the data pages for a data admin", () => {
    render(<AdminPage user={user(["admin.users.read", "data.sync.manage"])} />);

    const links = within(screen.getByRole("navigation", { name: "مدیریت داده" }));
    expect(links.getByRole("link", { name: /نمای کلی داده‌ها/ })).toHaveAttribute(
      "href",
      "/admin/data",
    );
    expect(links.getByRole("link", { name: /پرتفوی صندوق‌ها/ })).toHaveAttribute(
      "href",
      "/admin/fund-portfolio",
    );
    expect(links.getByRole("link", { name: /سهامداران عمده/ })).toHaveAttribute(
      "href",
      "/admin/data/shareholders",
    );
    expect(links.getByRole("link", { name: /دریافت تولید و فروش ماهانه/ })).toHaveAttribute(
      "href",
      "/admin/getCompanyId",
    );
  });

  it("shows only the monthly report page to a backfill operator", () => {
    render(<AdminPage user={user(["admin.users.read", "noavaran.monthly-backfill.execute"])} />);

    const links = within(screen.getByRole("navigation", { name: "مدیریت داده" }));
    expect(links.getAllByRole("link")).toHaveLength(1);
    expect(links.getByRole("link", { name: /دریافت تولید و فروش ماهانه/ })).toBeInTheDocument();
  });

  it("has no data menu without a data permission", () => {
    render(<AdminPage user={user(["admin.users.read"])} />);

    expect(screen.queryByRole("navigation", { name: "مدیریت داده" })).toBeNull();
  });
});
