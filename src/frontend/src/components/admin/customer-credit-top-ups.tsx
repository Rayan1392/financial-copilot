import type { AdminCustomerTopUp } from "@/integrations/financial-copilot/admin-client";
import { topUpStatusLabel } from "@/components/admin/customer-credit-top-ups-format";

/** One line per purchased TahlilApp top-up on the admin user credit card. */
export function CustomerTopUpRows({
  topUps,
  dateLabel,
}: {
  topUps: readonly AdminCustomerTopUp[];
  dateLabel: (value: string | null) => string;
}) {
  return (
    <>
      {topUps.map((topUp) => (
        <p
          key={topUp.id}
          className="rounded-lg bg-emerald-50/60 px-3 py-2 text-xs leading-6 text-slate-600"
        >
          شارژ تحلیل‌اپ: {topUp.remainingCredits.toLocaleString("fa-IR")} از{" "}
          {topUp.grantedCredits.toLocaleString("fa-IR")} · خرید {dateLabel(topUp.purchasedAtUtc)} ·
          انقضا {dateLabel(topUp.expiresAtUtc)}
          {topUp.invoiceId && (
            <>
              {" "}
              · فاکتور <bdi>{topUp.invoiceId}</bdi>
            </>
          )}{" "}
          · {topUpStatusLabel(topUp.status)}
        </p>
      ))}
    </>
  );
}
