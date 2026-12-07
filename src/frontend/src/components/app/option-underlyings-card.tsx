import { useId, useState } from "react";
import { useAnswerDensity } from "@/components/app/answer-density";
import { useIsAnswerPicture } from "@/components/app/answer-picture";
import { OptionGuideLink } from "@/components/app/option-guide-link";
import { formatOptionCount } from "@/lib/chat/option-comparison";
import { fillWording } from "@/lib/chat/option-analytics";
import {
  OPTION_UNDERLYINGS,
  OPTION_UNDERLYINGS_COLUMNS,
  OPTION_UNDERLYINGS_VISIBLE_ROWS,
  OPTION_UNDERLYING_CLASS_TEXT,
  underlyingsBookText,
  underlyingsCountsText,
  underlyingsDate,
  underlyingsSymbolSentence,
  underlyingsTitle,
  type OptionUnderlyingsAnalysis,
  type OptionUnderlyingsRow,
} from "@/lib/chat/option-underlyings";
import { toPersianDigits } from "@/lib/format/persian";

/**
 * Feature 188 part A: the underlyings that have listed options, or the facts of one asked symbol. Read-only market
 * counts; no model figure and no ranking words (OQ-193). The order is the server's: put open interest, then symbol.
 */
export function OptionUnderlyingsCard({ data }: { data: OptionUnderlyingsAnalysis }) {
  const compact = useAnswerDensity() === "compact";
  const picture = useIsAnswerPicture();
  const titleId = useId();
  const [showAll, setShowAll] = useState(false);
  const sentence = underlyingsSymbolSentence(data);
  // A picture of the answer is a record of what is on screen; it shows every row and carries no control.
  const visible =
    showAll || picture ? data.rows : data.rows.slice(0, OPTION_UNDERLYINGS_VISIBLE_ROWS);
  const hidden = data.rows.length - visible.length;

  return (
    <section
      aria-labelledby={titleId}
      data-testid="option-underlyings-card"
      className="@container w-full rounded-2xl border border-border bg-card p-4 text-card-foreground sm:p-5"
    >
      <header className="flex flex-col gap-0.5">
        <h3 id={titleId} className="text-sm font-semibold text-foreground">
          {underlyingsTitle(data)}
        </h3>
        {sentence ? (
          <p className="text-sm leading-7 text-foreground" data-testid="underlyings-sentence">
            {toPersianDigits(sentence)}
          </p>
        ) : (
          <>
            <p className="text-xs leading-6 text-muted-foreground" data-testid="underlyings-counts">
              {underlyingsCountsText(data)}
            </p>
            <p className="text-xs leading-6 text-foreground">{OPTION_UNDERLYINGS.order}</p>
          </>
        )}
      </header>

      {compact ? (
        <ul className="mt-3 space-y-2" data-testid="underlyings-rows">
          {visible.map((row) => (
            <li key={row.symbol} className="rounded-xl border border-border p-3 text-xs leading-6">
              <RowFacts row={row} />
            </li>
          ))}
        </ul>
      ) : (
        <div className="mt-3 overflow-x-auto">
          <table className="w-full text-xs leading-6" data-testid="underlyings-rows">
            <thead className="text-muted-foreground">
              <tr>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.symbol}
                </th>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.calls}
                </th>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.puts}
                </th>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.nearest}
                </th>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.farthest}
                </th>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.putOpenInterest}
                </th>
                <th className="px-2 py-1 text-start font-medium">
                  {OPTION_UNDERLYINGS_COLUMNS.putsWithAsk}
                </th>
              </tr>
            </thead>
            <tbody>
              {visible.map((row) => (
                <tr key={row.symbol} className="border-t border-border" data-symbol={row.symbol}>
                  <td className="px-2 py-1">
                    <bdi className="font-medium">{row.symbol}</bdi>{" "}
                    <span className="text-muted-foreground">({classText(row)})</span>
                  </td>
                  <td className="px-2 py-1">{formatOptionCount(row.activeCalls)}</td>
                  <td className="px-2 py-1">{formatOptionCount(row.activePuts)}</td>
                  <td className="px-2 py-1">{underlyingsDate(row.nearestExpiry)}</td>
                  <td className="px-2 py-1">{underlyingsDate(row.farthestExpiry)}</td>
                  <td className="px-2 py-1">{formatOptionCount(row.putOpenInterest)}</td>
                  <td className="px-2 py-1">{formatOptionCount(row.putsWithAsk)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      )}

      {hidden > 0 && (
        <button
          type="button"
          className="mt-2 text-xs font-medium text-emerald underline-offset-4 hover:underline"
          onClick={() => setShowAll(true)}
        >
          {fillWording(OPTION_UNDERLYINGS.showAll, formatOptionCount(data.rows.length))}
        </button>
      )}

      <footer className="mt-4 space-y-1.5 border-t border-border pt-3 text-xs leading-6 text-muted-foreground">
        <p data-testid="underlyings-book">{underlyingsBookText(data)}</p>
        <OptionGuideLink kind="comparison" />
      </footer>
    </section>
  );
}

function classText(row: OptionUnderlyingsRow): string {
  return OPTION_UNDERLYING_CLASS_TEXT[row.underlyingClass] ?? OPTION_UNDERLYING_CLASS_TEXT.Unknown;
}

function RowFacts({ row }: { row: OptionUnderlyingsRow }) {
  return (
    <dl className="grid grid-cols-2 gap-x-3" data-symbol={row.symbol}>
      <dt className="col-span-2 font-medium text-foreground">
        <bdi>{row.symbol}</bdi> <span className="text-muted-foreground">({classText(row)})</span>
      </dt>
      <dt className="text-muted-foreground">{OPTION_UNDERLYINGS_COLUMNS.calls}</dt>
      <dd>{formatOptionCount(row.activeCalls)}</dd>
      <dt className="text-muted-foreground">{OPTION_UNDERLYINGS_COLUMNS.puts}</dt>
      <dd>{formatOptionCount(row.activePuts)}</dd>
      <dt className="text-muted-foreground">{OPTION_UNDERLYINGS_COLUMNS.nearest}</dt>
      <dd>{underlyingsDate(row.nearestExpiry)}</dd>
      <dt className="text-muted-foreground">{OPTION_UNDERLYINGS_COLUMNS.farthest}</dt>
      <dd>{underlyingsDate(row.farthestExpiry)}</dd>
      <dt className="text-muted-foreground">{OPTION_UNDERLYINGS_COLUMNS.putOpenInterest}</dt>
      <dd>{formatOptionCount(row.putOpenInterest)}</dd>
      <dt className="text-muted-foreground">{OPTION_UNDERLYINGS_COLUMNS.putsWithAsk}</dt>
      <dd>{formatOptionCount(row.putsWithAsk)}</dd>
    </dl>
  );
}
