import { formatNumber } from "@/lib/format/persian";
import type { ReactNode } from "react";

/** Feature 174: what the sections of the practice page share. */
export const BUTTON =
  "inline-flex min-h-11 items-center justify-center rounded-lg bg-emerald px-4 text-sm font-semibold text-primary-foreground transition hover:brightness-110 focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-60";
export const SECONDARY =
  "inline-flex min-h-11 items-center justify-center rounded-lg border border-border bg-background px-4 text-sm font-semibold text-foreground transition hover:bg-accent focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring disabled:opacity-60";
export const INPUT =
  "min-h-11 w-full min-w-0 rounded-lg border border-border bg-background px-3 text-sm focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";
export const ROW = "min-w-0 space-y-1 rounded-lg border border-border px-3 py-2 text-sm leading-7";

export function Section({ title, children }: { title: string; children: ReactNode }) {
  return (
    <section
      aria-label={title}
      className="min-w-0 space-y-3 rounded-2xl border border-border bg-surface p-4"
    >
      <h2 className="text-base font-bold">{title}</h2>
      {children}
    </section>
  );
}

export function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <label className="flex min-w-0 flex-1 basis-40 flex-col gap-1 text-sm">
      <span>{label}</span>
      {children}
    </label>
  );
}

export function Figure({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-muted-foreground">{label}</dt>
      <dd className="font-semibold break-words">{children}</dd>
    </div>
  );
}

/** Profit and loss look the same: a sign, never a colour or a celebration. */
export function Signed({ amount }: { amount: number }) {
  const sign = amount > 0 ? "+" : amount < 0 ? "−" : "";
  return (
    <>
      <bdi dir="ltr">
        {sign}
        {formatNumber(Math.abs(amount))}
      </bdi>{" "}
      ریال
    </>
  );
}

export interface PracticeNotice {
  text: string;
  failed: boolean;
}

export function Notice({ notice }: { notice: PracticeNotice | null }) {
  return notice ? (
    <p
      role={notice.failed ? "alert" : "status"}
      className={notice.failed ? "text-sm leading-7 text-destructive" : "text-sm leading-7"}
    >
      {notice.text}
    </p>
  ) : null;
}
