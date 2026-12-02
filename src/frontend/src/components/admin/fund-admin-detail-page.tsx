import { Link } from "@tanstack/react-router";
import { useCallback, useEffect, useState } from "react";
import {
  fundPortfolioAdminApi,
  type FundAdminDetail,
  type FundInstrumentRef,
} from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import { jalaliMonthLabel, persianCount } from "@/lib/format/fund-portfolio";
import { toPersianNumerals } from "@/lib/format/persian";
import { FundInstrumentPicker } from "./fund-instrument-picker";

// Feature 179 — /admin/fund-portfolio/$fundId: the fund's symbol, official name and the names users type, and its reports.

export function FundAdminDetailPage({ fundId }: { fundId: string }) {
  const [detail, setDetail] = useState<FundAdminDetail | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [instrument, setInstrument] = useState<FundInstrumentRef | null>(null);
  const [officialName, setOfficialName] = useState("");
  const [aliases, setAliases] = useState("");
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  const load = useCallback(() => {
    fundPortfolioAdminApi
      .fund(fundId)
      .then((value) => {
        setDetail(value);
        setOfficialName(value.summary.fund.officialName ?? "");
        setAliases(
          value.summary.fund.aliases
            .filter((alias) => alias !== value.summary.fund.symbol)
            .join("، "),
        );
        setInstrument(null);
      })
      .catch((caught) =>
        setError(caught instanceof Error ? caught.message : "صندوق بارگذاری نشد."),
      );
  }, [fundId]);

  useEffect(() => load(), [load]);

  const save = async () => {
    setSaving(true);
    setMessage(null);
    try {
      await fundPortfolioAdminApi.updateFund(fundId, {
        tradingInstrumentId: instrument?.tradingInstrumentId ?? null,
        officialName: officialName.trim() || null,
        aliases: aliases
          .split(/[،,]/u)
          .map((alias) => alias.trim())
          .filter(Boolean),
      });
      setMessage("ذخیره شد.");
      load();
    } catch (caught) {
      setMessage(caught instanceof Error ? caught.message : "ذخیره نشد.");
    } finally {
      setSaving(false);
    }
  };

  if (error) return <p className="text-sm text-destructive">{error}</p>;
  if (!detail) return <p className="text-sm text-muted-foreground">در حال بارگذاری…</p>;
  const fund = detail.summary.fund;

  return (
    <div dir="rtl" className="space-y-6">
      <div className="flex items-center gap-2 text-sm">
        <Link to="/admin/fund-portfolio" className="text-muted-foreground hover:text-foreground">
          پرتفوی صندوق‌ها
        </Link>
        <span className="text-muted-foreground">/</span>
        <h1 className="font-bold">{fund.symbol ?? fund.nameInReports}</h1>
      </div>

      <section
        className="space-y-3 rounded-xl border border-border bg-surface/60 p-4 text-xs"
        aria-label="مشخصات صندوق"
      >
        <h2 className="text-sm font-semibold">مشخصات</h2>
        <div className="grid gap-3 md:grid-cols-[10rem_1fr]">
          <span className="text-muted-foreground">نام در گزارش‌ها</span>
          <span>{fund.nameInReports}</span>
          <span className="text-muted-foreground">نماد</span>
          <div className="flex flex-wrap items-center gap-2">
            <strong>{fund.symbol ?? "—"}</strong>
            <span className="text-muted-foreground">تغییر به:</span>
            <FundInstrumentPicker kind="fund" value={instrument} onChange={setInstrument} />
          </div>
          <label htmlFor="fund-official-name" className="text-muted-foreground">
            نام رسمی
          </label>
          <input
            id="fund-official-name"
            value={officialName}
            onChange={(event) => setOfficialName(event.target.value)}
            className="rounded-lg border border-border bg-background px-2 py-1"
          />
          <label htmlFor="fund-aliases" className="text-muted-foreground">
            نام‌هایی که کاربر تایپ می‌کند
          </label>
          <div className="space-y-1">
            <input
              id="fund-aliases"
              value={aliases}
              onChange={(event) => setAliases(event.target.value)}
              placeholder="با «،» جدا کنید؛ نماد خودش همیشه پذیرفته می‌شود"
              className="w-full rounded-lg border border-border bg-background px-2 py-1"
            />
            <p className="text-[11px] text-muted-foreground">
              هر نام فقط برای یک صندوق؛ ۱ تا ۴۰ نویسه و نه فقط عدد.
            </p>
          </div>
        </div>
        <div className="flex items-center gap-3">
          <button
            type="button"
            disabled={saving}
            onClick={() => void save()}
            className="rounded-lg bg-primary px-4 py-2 text-xs font-medium text-primary-foreground disabled:opacity-50"
          >
            ذخیره
          </button>
          {message && <span role="status">{message}</span>}
        </div>
      </section>

      <section
        className="rounded-xl border border-border bg-surface/60 p-4"
        aria-label="گزارش‌های ثبت‌شده"
      >
        <h2 className="mb-3 text-sm font-semibold">گزارش‌های ثبت‌شده</h2>
        {detail.reports.length === 0 ? (
          <p className="text-xs text-muted-foreground">گزارشی ثبت نشده است.</p>
        ) : (
          <div className="overflow-x-auto">
            <table className="w-full text-xs">
              <thead className="text-muted-foreground">
                <tr>
                  <th className="px-2 py-1.5 text-right font-normal">ماه</th>
                  <th className="px-2 py-1.5 text-right font-normal">نسخه</th>
                  <th className="px-2 py-1.5 text-right font-normal">ردیف‌ها</th>
                  <th className="px-2 py-1.5 text-right font-normal">بی‌نماد</th>
                  <th className="px-2 py-1.5 text-right font-normal">هشدارها</th>
                  <th className="px-2 py-1.5 text-right font-normal">فایل</th>
                  <th className="px-2 py-1.5 text-right font-normal">ثبت</th>
                </tr>
              </thead>
              <tbody>
                {detail.reports.map((report) => (
                  <tr
                    key={report.reportId}
                    className={
                      report.isActive
                        ? "border-t border-border"
                        : "border-t border-border text-muted-foreground"
                    }
                  >
                    <td className="px-2 py-1.5">{jalaliMonthLabel(report.periodEndJalali)}</td>
                    <td className="px-2 py-1.5">
                      {toPersianNumerals(report.revision)} ·{" "}
                      {report.isActive ? "فعال" : "کنار گذاشته"}
                    </td>
                    <td className="px-2 py-1.5">{persianCount(report.lineCount)}</td>
                    <td className="px-2 py-1.5">{persianCount(report.unresolvedCount)}</td>
                    <td className="px-2 py-1.5">{persianCount(report.issueCount)}</td>
                    <td
                      className="max-w-[14rem] truncate px-2 py-1.5"
                      title={report.originalFileName}
                    >
                      {report.originalFileName}
                    </td>
                    <td className="px-2 py-1.5">
                      {toPersianNumerals(
                        new Date(report.importedAtUtc).toLocaleDateString("fa-IR-u-nu-latn"),
                      )}
                    </td>
                  </tr>
                ))}
              </tbody>
            </table>
          </div>
        )}
        <p className="mt-2 text-[11px] text-muted-foreground">
          فایل جدید برای همان ماه نسخهٔ قبلی را کنار می‌گذارد ولی پاکش نمی‌کند. همان فایل دوباره:
          «قبلاً ثبت شده».
        </p>
      </section>
    </div>
  );
}
