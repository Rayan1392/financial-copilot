import { useEffect, useState } from "react";
import { useNavigate, Link } from "@tanstack/react-router";
import {
  adminPermissions,
  hasPermission,
} from "@/integrations/financial-copilot/admin-permissions";
import { getAuthenticatedUser, type AuthUser } from "@/integrations/financial-copilot/auth";
import { ShieldAlert } from "lucide-react";
import { DataManagementShell } from "./data-management-shell";

type GuardState =
  | { status: "loading" }
  | { status: "unauthenticated" }
  | { status: "denied"; user: AuthUser }
  | { status: "ready"; user: AuthUser };

export function DataManagementGuard({
  children,
}: {
  children: (user: AuthUser) => React.ReactNode;
}) {
  const navigate = useNavigate();
  const [state, setState] = useState<GuardState>({ status: "loading" });

  useEffect(() => {
    getAuthenticatedUser().then((user) => {
      if (!user) {
        setState({ status: "unauthenticated" });
        return;
      }
      if (!hasPermission(user, adminPermissions.dataSyncManage)) {
        setState({ status: "denied", user });
        return;
      }
      setState({ status: "ready", user });
    });
  }, []);

  useEffect(() => {
    if (state.status === "unauthenticated") navigate({ to: "/auth" });
  }, [state.status, navigate]);

  if (state.status === "loading" || state.status === "unauthenticated") {
    return (
      <div
        role="status"
        aria-label="در حال بارگذاری"
        className="min-h-screen flex items-center justify-center bg-background"
      >
        <div className="flex gap-1.5">
          <div className="size-2 rounded-full bg-emerald animate-bounce [animation-delay:0ms]" />
          <div className="size-2 rounded-full bg-emerald animate-bounce [animation-delay:150ms]" />
          <div className="size-2 rounded-full bg-emerald animate-bounce [animation-delay:300ms]" />
        </div>
      </div>
    );
  }

  if (state.status === "denied") {
    return (
      <div
        dir="rtl"
        className="light scheme-light flex min-h-screen items-center justify-center bg-slate-50 px-4 text-slate-900"
      >
        <div className="w-full max-w-sm rounded-2xl border border-slate-200 bg-white p-8 text-center shadow-sm">
          <div className="mx-auto mb-5 flex size-12 items-center justify-center rounded-2xl bg-rose-50 text-rose-600 ring-1 ring-rose-600/15">
            <ShieldAlert aria-hidden="true" className="size-6" />
          </div>
          <h1 className="mb-2 text-lg font-bold">دسترسی به عملیات داده ندارید</h1>
          <p className="mb-6 text-sm leading-6 text-slate-500">
            برای این بخش مجوز مدیریت همگام‌سازی داده لازم است{" "}
            <code dir="ltr" className="rounded bg-slate-100 px-1 py-0.5 text-xs">
              data.sync.manage
            </code>
            . از مدیر سامانه بخواهید آن را به نقش شما بدهد.
          </p>
          <Link
            to="/admin"
            className="inline-flex h-10 items-center rounded-lg bg-slate-900 px-4 text-sm font-medium text-white hover:bg-slate-800"
          >
            بازگشت به پنل مدیریت
          </Link>
        </div>
      </div>
    );
  }

  return <DataManagementShell email={state.user.email}>{children(state.user)}</DataManagementShell>;
}
