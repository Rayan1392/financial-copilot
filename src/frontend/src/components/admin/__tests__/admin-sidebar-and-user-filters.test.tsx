import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { AdminPage } from "../admin-page";

// Change 037 admin-sidebar-and-user-filters: BUG-094 sidebar layout and the collapsible user filters.

vi.mock("@tanstack/react-router", () => ({
  Link: ({ children, to, ...props }: { children: React.ReactNode; to: string }) => (
    <a href={to} {...props}>
      {children}
    </a>
  ),
}));

const api = vi.hoisted(() => ({ userDirectory: vi.fn() }));
vi.mock("@/integrations/financial-copilot/admin-client", async (importOriginal) => {
  const actual =
    await importOriginal<typeof import("@/integrations/financial-copilot/admin-client")>();
  return {
    ...actual,
    adminApi: new Proxy(api as Record<string, unknown>, {
      get: (target, key: string) => target[key] ?? (() => new Promise(() => {})),
    }),
  };
});

const emptyPage = { items: [], nextCursor: null, hasMore: false, asOfUtc: "2026-12-02T10:00:00Z" };
const defaultQuery = { pageSize: 10, cursor: null, status: "any" };

function user(permissions: string[]) {
  return { userId: "admin", email: "admin@example.test", tenantId: "t", roles: [], permissions };
}

const allPermissions = [
  "admin.users.read",
  "admin.roles.read",
  "admin.tenants.read",
  "admin.plans.read",
  "admin.security-audit.read",
  "data.sync.manage",
];

beforeEach(() => {
  api.userDirectory.mockReset();
  api.userDirectory.mockResolvedValue(emptyPage);
});

describe("admin sidebar (BUG-094)", () => {
  it("keeps every menu inside one scrolling region between the header and the account card", () => {
    render(<AdminPage user={user(allPermissions)} />);

    const menu = screen.getByTestId("admin-sidebar-menu");
    expect(menu.className).toContain("lg:overflow-y-auto");
    expect(menu.className).toContain("lg:flex-1");
    expect(menu.closest("aside")?.className).toContain("lg:overflow-hidden");
    expect(within(menu).getByRole("navigation", { name: "منوی پنل مدیریت" })).toBeInTheDocument();
    expect(within(menu).getByRole("navigation", { name: "مدیریت داده" })).toBeInTheDocument();
  });

  it("shows only the groups that hold a permitted item", () => {
    const { unmount } = render(<AdminPage user={user(allPermissions)} />);
    for (const heading of ["کاربران و پشتیبانی", "دسترسی و سازمان", "مالی و ممیزی", "مدیریت داده"])
      expect(screen.getByText(heading)).toBeInTheDocument();
    unmount();

    render(<AdminPage user={user(["admin.users.read"])} />);
    expect(screen.getByText("کاربران و پشتیبانی")).toBeInTheDocument();
    expect(screen.queryByText("دسترسی و سازمان")).toBeNull();
    expect(screen.queryByText("مالی و ممیزی")).toBeNull();
    expect(screen.queryByText("مدیریت داده")).toBeNull();
  });

  it("marks the active tab and keeps the description as a tooltip", () => {
    render(<AdminPage user={user(allPermissions)} />);

    const users = screen.getByRole("button", { name: "کاربران" });
    expect(users).toHaveAttribute("aria-current", "page");
    expect(users).toHaveAttribute("title", "جست‌وجو و مدیریت حساب‌ها");

    fireEvent.click(screen.getByRole("button", { name: "نقش‌ها و مجوزها" }));
    expect(screen.getByRole("button", { name: "نقش‌ها و مجوزها" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(users).not.toHaveAttribute("aria-current");
  });
});

describe("user directory filters", () => {
  async function renderUsers() {
    render(<AdminPage user={user(["admin.users.read"])} />);
    await waitFor(() => expect(api.userDirectory).toHaveBeenCalledWith(defaultQuery));
    return screen.getByRole("button", { name: /^فیلترها/ });
  }

  it("starts with the filter panel closed and toggles it", async () => {
    const toggle = await renderUsers();

    expect(toggle).toHaveAttribute("aria-expanded", "false");
    expect(screen.queryByRole("region", { name: "فیلترهای کاربران" })).toBeNull();
    expect(screen.queryByRole("combobox", { name: "وضعیت حساب" })).toBeNull();

    fireEvent.click(toggle);
    expect(toggle).toHaveAttribute("aria-expanded", "true");
    const panel = screen.getByRole("region", { name: "فیلترهای کاربران" });
    expect(toggle).toHaveAttribute("aria-controls", panel.id);
    expect(within(panel).getByRole("combobox", { name: "وضعیت حساب" })).toBeInTheDocument();
    expect(within(panel).getByLabelText("ثبت‌نام از")).toBeInTheDocument();

    fireEvent.click(toggle);
    expect(screen.queryByRole("region", { name: "فیلترهای کاربران" })).toBeNull();
  });

  it("counts an applied filter, lists it as a chip and removes it from page 1", async () => {
    const toggle = await renderUsers();
    fireEvent.click(toggle);
    fireEvent.change(screen.getByRole("combobox", { name: "وضعیت حساب" }), {
      target: { value: "locked" },
    });
    fireEvent.change(screen.getByRole("combobox", { name: "منبع جذب" }), {
      target: { value: "tahlilapp" },
    });
    fireEvent.click(screen.getByRole("button", { name: "اعمال فیلترها" }));

    await waitFor(() =>
      expect(api.userDirectory).toHaveBeenLastCalledWith({
        ...defaultQuery,
        status: "locked",
        acquisitionSource: "tahlilapp",
      }),
    );
    // Applying from the panel closes it; the chips still say what is active.
    expect(screen.queryByRole("region", { name: "فیلترهای کاربران" })).toBeNull();
    expect(toggle).toHaveAccessibleName(/۲ فیلتر فعال/);
    const chips = within(screen.getByRole("group", { name: "فیلترهای فعال" }));
    expect(chips.getByRole("button", { name: "حذف فیلتر منبع جذب: تحلیل‌اپ" })).toBeInTheDocument();

    fireEvent.click(chips.getByRole("button", { name: "حذف فیلتر وضعیت: قفل‌شده" }));
    await waitFor(() =>
      expect(api.userDirectory).toHaveBeenLastCalledWith({
        ...defaultQuery,
        acquisitionSource: "tahlilapp",
      }),
    );
    expect(toggle).toHaveAccessibleName(/۱ فیلتر فعال/);
    expect(screen.queryByRole("button", { name: /حذف فیلتر وضعیت/ })).toBeNull();
  });

  it("clears every panel filter but keeps the search text", async () => {
    const toggle = await renderUsers();
    fireEvent.change(screen.getByRole("searchbox", { name: "جست‌وجوی کاربر" }), {
      target: { value: "sara" },
    });
    fireEvent.click(toggle);
    fireEvent.change(screen.getByRole("combobox", { name: "حساب متصل" }), {
      target: { value: "telegram" },
    });
    fireEvent.click(screen.getByRole("button", { name: "اعمال فیلترها" }));
    await waitFor(() =>
      expect(api.userDirectory).toHaveBeenLastCalledWith({
        ...defaultQuery,
        search: "sara",
        linkedProvider: "telegram",
      }),
    );

    fireEvent.click(screen.getByRole("button", { name: "پاک کردن همه" }));
    await waitFor(() =>
      expect(api.userDirectory).toHaveBeenLastCalledWith({ ...defaultQuery, search: "sara" }),
    );
    expect(screen.queryByRole("group", { name: "فیلترهای فعال" })).toBeNull();
    expect(toggle).toHaveAccessibleName("فیلترها");
  });

  it("searches with Enter without opening the panel", async () => {
    await renderUsers();
    const search = screen.getByRole("searchbox", { name: "جست‌وجوی کاربر" });
    fireEvent.change(search, { target: { value: "ali@example.test" } });
    fireEvent.submit(search.closest("form")!);

    await waitFor(() =>
      expect(api.userDirectory).toHaveBeenLastCalledWith({
        ...defaultQuery,
        search: "ali@example.test",
      }),
    );
    expect(screen.queryByRole("group", { name: "فیلترهای فعال" })).toBeNull();
  });
});
