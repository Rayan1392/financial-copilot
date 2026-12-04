import { useEffect, useState } from "react";
import { fundPortfolioCodalApi } from "@/integrations/financial-copilot/fund-portfolio-codal-client";

// Change 179 «codal-fetch» — the Codal symbol a fund's portfolio letters are published under, when it is not the fund's
// own symbol (sub-funds of an umbrella fund: «سورنافود» publishes under «رویین»).

export function CodalSymbolEditor({
  fundId,
  fundSymbol,
}: {
  fundId: string;
  fundSymbol: string | null;
}) {
  const [value, setValue] = useState("");
  const [loaded, setLoaded] = useState(false);
  const [saving, setSaving] = useState(false);
  const [message, setMessage] = useState<string | null>(null);

  useEffect(() => {
    let cancelled = false;
    fundPortfolioCodalApi
      .funds()
      .then((funds) => {
        if (cancelled) return;
        setValue(funds.find((item) => item.fundId === fundId)?.codalSymbol ?? "");
        setLoaded(true);
      })
      .catch(() => !cancelled && setLoaded(true));
    return () => {
      cancelled = true;
    };
  }, [fundId]);

  const save = async () => {
    setSaving(true);
    setMessage(null);
    try {
      await fundPortfolioCodalApi.setCodalSymbol(fundId, value.trim() || null);
      setMessage("نماد کدال ذخیره شد.");
    } catch (caught) {
      setMessage(caught instanceof Error ? caught.message : "ذخیره انجام نشد.");
    } finally {
      setSaving(false);
    }
  };

  return (
    <section
      className="space-y-2 rounded-xl border border-border bg-surface/60 p-4 text-xs"
      aria-label="نماد کدال"
    >
      <h2 className="text-sm font-semibold">دریافت از کدال</h2>
      <div className="flex flex-wrap items-center gap-2">
        <label htmlFor="fund-codal-symbol" className="text-muted-foreground">
          نماد کدال
        </label>
        <input
          id="fund-codal-symbol"
          value={value}
          disabled={!loaded}
          maxLength={40}
          onChange={(event) => setValue(event.target.value)}
          placeholder={fundSymbol ?? ""}
          className="w-40 rounded-lg border border-border bg-background px-2 py-1"
        />
        <button
          type="button"
          disabled={saving || !loaded}
          onClick={() => void save()}
          className="rounded-lg border border-border px-3 py-1 disabled:opacity-50"
        >
          ذخیرهٔ نماد کدال
        </button>
        {message && <span role="status">{message}</span>}
      </div>
      <p className="text-[11px] text-muted-foreground">
        خالی یعنی نماد خود صندوق. برای زیرصندوق‌های یک صندوق «بخشی» که گزارششان زیر نماد دیگری منتشر
        می‌شود (مثلاً سورنافود زیر «رویین») نماد کدال را وارد کنید؛ فایل هر زیرصندوق از روی نامش در
        شرح پیوست شناخته می‌شود.
      </p>
    </section>
  );
}
