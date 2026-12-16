import { createRoot } from "react-dom/client";
import { parseImeProductPriceCard } from "@/lib/chat/ime-product-price";
import { AnswerPictureContext } from "../answer-picture";
import { ImeProductPriceCard } from "../ime-product-price-card";
import "../../../styles.css";

// Feature 214 browser fixture: ?theme=dark|light&picture=1. The numbers are illustrative.
const figures = (
  segment: string,
  value: number,
  share: number | null,
  price: number | null,
  change: number | null,
  competition: number | null,
  ratio: number | null,
  tons: number,
  extra: Record<string, unknown> = {},
) => ({
  segment,
  valueBillionToman: value,
  sharePercent: share,
  soldQuantity: tons,
  offeredQuantity: tons * 1.2,
  quantityUnit: "تن",
  lastPrice: price,
  priceUnit: "تومان بر تن",
  monthChangePercent: change,
  competitionPercent: competition,
  demandToSupply: ratio,
  lastTradeDateFa: value > 0 ? "۲۵ آذر ۱۴۰۵" : null,
  unsoldOffers: 0,
  lastOfferDateFa: "۲۵ آذر ۱۴۰۵",
  ...extra,
});

const json = {
  mode: "CompanyProducts",
  symbol: "شاراک",
  companyName: "پتروشیمی شازند",
  fromLabelFa: "۲۶ شهریور ۱۴۰۵",
  toLabelFa: "۲۵ آذر ۱۴۰۵",
  disclaimerFa: "قیمت معاملات بورس کالا؛ فروش خارج از بورس و قراردادهای بلندمدت در آن نیست.",
  companyProducts: {
    days: 90,
    previousValueBillionToman: 23517,
    changePercent: 18,
    exportSharePercent: 0,
    forwardSharePercent: 6,
    totals: [
      { segment: "All", valueBillionToman: 27750, soldOfOfferedPercent: 84, products: 4 },
      { segment: "Cash", valueBillionToman: 24420, soldOfOfferedPercent: 82, products: 4 },
      { segment: "Credit", valueBillionToman: 1665, soldOfOfferedPercent: 90, products: 1 },
      { segment: "Forward", valueBillionToman: 1665, soldOfOfferedPercent: 100, products: 1 },
    ],
    products: [
      {
        key: "پلی اتیلن",
        label: "پلی اتیلن سنگین لوله CRP100B",
        grades: [],
        segments: [
          figures("All", 23820, 85.8, 68_400_000, 4.1, 12, 1.6, 354200),
          figures("Cash", 20490, 83.9, 68_400_000, 4.1, 12, 1.6, 300000),
          figures("Credit", 1665, 100, 71_900_000, 2.2, 6, 1.2, 25000),
          figures("Forward", 1665, 100, 64_000_000, null, 0, 1, 29200),
        ],
      },
      {
        key: "تری اتانول",
        label: "تری اتانول آمین",
        grades: [
          {
            name: "تری اتانول آمین TEAB",
            figures: figures("All", 1874, 6.8, 91_800_000, -2, 4, 1.2, 20300),
          },
          {
            name: "تری اتانول آمین TEAKG",
            figures: figures("All", 962, 3.5, 90_100_000, -2.8, 1, 0.9, 10600),
          },
        ],
        segments: [
          figures("All", 2836, 10.2, 91_200_000, -2.3, 3, 1.1, 30900),
          figures("Cash", 2836, 11.6, 91_200_000, -2.3, 3, 1.1, 30900),
        ],
      },
      {
        key: "منو اتانول",
        label: "منو اتانول آمین",
        grades: [],
        segments: [
          figures("All", 1094, 3.9, 74_800_000, 0.9, 0, 0.8, 14600),
          figures("Cash", 1094, 4.5, 74_800_000, 0.9, 0, 0.8, 14600),
        ],
      },
      {
        key: "پروپیلن",
        label: "پروپیلن گلایکول",
        grades: [],
        segments: [
          figures("All", 0, null, null, null, null, 0, 0, {
            unsoldOffers: 3,
            lastOfferDateFa: "۱۸ آذر ۱۴۰۵",
          }),
          figures("Cash", 0, null, null, null, null, 0, 0, {
            unsoldOffers: 3,
            lastOfferDateFa: "۱۸ آذر ۱۴۰۵",
          }),
        ],
      },
    ],
  },
};

const params = new URLSearchParams(location.search);
document.documentElement.classList.add(params.get("theme") === "light" ? "light" : "dark");
const card = parseImeProductPriceCard(json)!;
const picture = params.get("picture") === "1";

createRoot(document.getElementById("root")!).render(
  <main className={picture ? "w-[560px] p-2" : "mx-auto max-w-3xl p-2 sm:p-4"}>
    <AnswerPictureContext.Provider value={picture}>
      <ImeProductPriceCard data={card} onAsk={() => undefined} />
    </AnswerPictureContext.Provider>
  </main>,
);
