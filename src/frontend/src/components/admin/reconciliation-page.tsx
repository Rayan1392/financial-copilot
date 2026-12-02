import { Construction, GitCompare } from "lucide-react";
import { PageHeader } from "./data-ops-ui";

// Change 055 data-operations-redesign: placeholder page, in Persian.

const plannedMeasures = ["پوشش منابع", "تعارض‌ها", "دوره‌های ناقص", "دادهٔ کهنه"];

export function ReconciliationPage() {
  return (
    <div dir="rtl" className="space-y-6">
      <PageHeader
        icon={GitCompare}
        title="تطبیق داده‌ها"
        description="پوشش هر منبع به تفکیک مجموعه‌داده، سال و شرکت؛ تعارض‌ها، دوره‌های ناقص و دادهٔ کهنه."
      />

      <div className="flex flex-col items-center justify-center gap-4 rounded-2xl border border-dashed border-slate-300 bg-white/60 p-10 text-center">
        <div className="rounded-2xl bg-slate-100 p-4 text-slate-500">
          <Construction aria-hidden="true" className="size-8" />
        </div>
        <div>
          <h2 className="text-sm font-bold text-slate-800">در نسخه‌های بعدی</h2>
          <p className="mt-1 max-w-md text-xs leading-6 text-slate-500">
            این گزارش‌ها به مدل‌های خواندنی تازه‌ای در سرور نیاز دارند که پوشش، تعارض و کهنگی داده
            را از همهٔ منابع جمع کنند. پس از آن‌که رابط مستقیم TSETMC (فاز ۳ مشخصهٔ ۰۵۴) مقایسهٔ
            موازی را بیاورد اضافه می‌شوند.
          </p>
        </div>
        <div className="mt-2 grid w-full max-w-lg grid-cols-2 gap-3 sm:grid-cols-4">
          {plannedMeasures.map((label) => (
            <div key={label} className="rounded-xl border border-dashed border-slate-300 p-3">
              <p className="text-xs text-slate-500">{label}</p>
              <p className="mt-1 text-lg font-bold text-slate-300">—</p>
            </div>
          ))}
        </div>
      </div>
    </div>
  );
}
