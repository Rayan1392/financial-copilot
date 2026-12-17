import { createRoot } from "react-dom/client";
import type { SymbolSnapshotResult } from "@/lib/chat.functions";
import { SymbolSnapshotCard } from "../symbol-snapshot-card";
import "../../../styles.css";

// Feature 156 browser fixture: ?fixture=full|partial|bank. The numbers are illustrative.
const full: SymbolSnapshotResult = {
  symbol: "اخابر",
  companyName: "مخابرات ایران",
  marketName: "بورس اوراق بهادار تهران",
  groupName: "مخابرات",
  introFa: "خلاصهٔ آخرین داده‌های «اخابر». برای جزئیات یکی از گزینه‌های زیر را انتخاب کنید.",
  price: {
    status: "Available",
    latestPrice: 3450,
    marketValueRials: 3450 * 2.6e10,
    dailyChangePercent: -2.1,
    tradingDateJalali: "1405/08/18",
  },
  monthlySales: {
    status: "Available",
    periodLabelFa: "مهر 1405",
    unitLabelFa: "میلیون ریال",
    salesAmount: 123456789,
    monthOverMonthPercent: 4.25,
    yearOverYearPercent: 31.5,
  },
  quarterlyReport: {
    status: "Available",
    periodLabelFa: "فصل دوم 1405",
    isAudited: false,
    // Change «card-v2»: amounts in billion toman, EPS in rials.
    rows: [
      { labelFa: "فروش", unitLabelFa: "میلیارد تومان", value: 98765, yearOverYearPercent: 120.4 },
      { labelFa: "سود (زیان) ناخالص", unitLabelFa: "میلیارد تومان", value: 12346, yearOverYearPercent: -12.75 },
      { labelFa: "سود (زیان) خالص", unitLabelFa: "میلیارد تومان", value: -9877, yearOverYearPercent: null },
      { labelFa: "سود هر سهم پس از کسر مالیات", unitLabelFa: "ریال", value: 1234, yearOverYearPercent: 8 },
    ],
  },
  valuation: {
    status: "Available",
    pe: { current: "7.84", distanceToAveragePercent: "-12.4" },
    ps: { current: "1.9", distanceToAveragePercent: "3.0" },
    equilibrium: { lower: "3200", midpoint: "3550", upper: "3900", position: "UpperHalf" },
  },
};

const gauge = (value: number, label: "Positive" | "Neutral" | "StrongNegative" | "Negative") => ({
  value,
  label,
  showNeedle: true,
  present: 11,
  applicable: 11,
  negative: 3,
  neutral: 2,
  positive: 6,
});

// Change «symbol-card-enrich»: the card with its daily technical gauges.
const technical: SymbolSnapshotResult = {
  ...full,
  technical: {
    status: "Available",
    tradingDateJalali: "1405/08/18",
    summary: gauge(0.35, "Positive"),
    oscillators: gauge(-0.05, "Neutral"),
    movingAverages: gauge(-0.62, "StrongNegative"),
  },
};

const fixtures: Record<string, SymbolSnapshotResult> = {
  full,
  technical,
  picture: technical,
  partial: {
    ...full,
    monthlySales: { status: "NoData", noticeFa: "گزارش ماهانه‌ای برای این نماد ثبت نشده است." },
    price: { status: "Unavailable", noticeFa: "این بخش فعلاً در دسترس نیست." },
  },
  bank: {
    ...full,
    symbol: "وبملت",
    companyName: "بانک ملت",
    quarterlyReport: {
      ...full.quarterlyReport,
      rows: [
        {
          labelFa: "خالص درآمد تسهیلات و سپرده‌گذاری",
          unitLabelFa: "میلیارد تومان",
          value: 12345679,
          yearOverYearPercent: 45.2,
        },
        {
          labelFa: "خالص درآمد کارمزد",
          unitLabelFa: "میلیارد تومان",
          value: 987654,
          yearOverYearPercent: -3.4,
        },
      ],
    },
  },
};

const params = new URLSearchParams(location.search);
const fixture = params.get("fixture") ?? "full";
const data = fixtures[fixture];
if (params.get("theme") === "light") document.documentElement.classList.add("light");
else document.documentElement.classList.add("dark");

createRoot(document.getElementById("root")!).render(
  fixture === "picture" ? (
    <main style={{ width: 560 }} className="bg-background">
      <SymbolSnapshotCard data={data} picture showFollow={false} />
    </main>
  ) : (
    <main className="mx-auto max-w-3xl p-2 sm:p-4">
      <SymbolSnapshotCard data={data} onAskTechnical={() => {}} />
    </main>
  ),
);
