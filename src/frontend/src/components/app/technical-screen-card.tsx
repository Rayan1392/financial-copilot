import { ScreenerTable } from "@/components/app/screener-table";
import { ScreenPager } from "@/components/app/screen-pager";
import { useScreenPaging } from "@/components/app/use-screen-paging";
import type { ScreenPage } from "@/lib/chat/screen-paging";
import { buildTechnicalScreenModel } from "@/lib/chat/technical-screen-model";
import type { TechnicalScreenCard as CardData } from "@/lib/chat/technical-screen";
import { toPersianDigits } from "@/lib/format/persian";

/*
 * Feature 199 phase 1 G2, Feature 210: the technical screen list in chat, in the same table shell as the other filter
 * answers. Header with the screen date and the conditions, one row per symbol (technical summary and the explain-why
 * line of each condition; a tap asks for the symbol's technical overview), ten rows with «X نماد بعدی», the count of
 * thinly traded symbols left out, the disclaimer and the guide link. Nothing scrolls sideways.
 */

export function TechnicalScreenCard({
  data,
  onAsk,
  screenPage,
}: {
  data: CardData;
  onAsk?: (question: string) => void;
  screenPage?: ScreenPage;
}) {
  const paging = useScreenPaging(screenPage, (result) => result.technicalScreen?.rows ?? []);
  const shown =
    paging.appended.length > 0 ? { ...data, rows: [...data.rows, ...paging.appended] } : data;
  const model = buildTechnicalScreenModel(shown);

  return (
    <ScreenerTable
      model={model}
      showFollow={false}
      onAskSymbol={onAsk ? (symbol) => onAsk(`وضعیت تکنیکال ${symbol}`) : undefined}
      footer={
        <div className="space-y-1.5">
          {data.rows.length === 0 && (
            <p className="text-sm text-muted-foreground">هیچ نمادی همهٔ شرط‌ها را ندارد.</p>
          )}
          {data.rows.length === 0 && data.emptyHint && (
            <p className="text-sm text-muted-foreground font-fanum">{data.emptyHint}</p>
          )}
          {screenPage ? (
            <ScreenPager paging={paging} />
          ) : (
            data.total > data.rows.length && (
              <p className="font-fanum">
                {toPersianDigits(String(data.rows.length))} نماد اول از{" "}
                {toPersianDigits(String(data.total))} نماد نشان داده شده است.
              </p>
            )
          )}
          <p>
            {data.disclaimer}{" "}
            <a href="/technical-guide" className="text-emerald underline-offset-2 hover:underline">
              روش محاسبه و محدودیت‌ها
            </a>
          </p>
        </div>
      }
    />
  );
}
