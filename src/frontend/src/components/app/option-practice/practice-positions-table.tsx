import { useRef, type ReactNode } from "react";
import { formatNumber } from "@/lib/format/persian";
import type { PracticeAccount, PracticePosition } from "@/lib/option-practice.functions";
import { day, daysBetween, rial, sideText } from "@/lib/option-practice/format";
import {
  positionFigures,
  sumOf,
  type ColumnSum,
  type PositionFigures,
} from "@/lib/option-practice/positions";
import { PANEL_TEXT, PRACTICE_TEXT } from "@/lib/option-practice/wording";
import { Exercise, REMINDER_DAYS } from "./practice-positions";
import type { TicketController } from "./practice-ticket-state";
import { ROW, SECONDARY, Signed } from "./practice-ui";
import { CARD_WIDTH, below, useWidth } from "./practice-width";

const COLUMNS = [
  PANEL_TEXT.contract,
  PANEL_TEXT.contracts,
  PANEL_TEXT.averagePrice,
  PANEL_TEXT.latestTrade,
  PANEL_TEXT.value,
  PANEL_TEXT.profit,
  PANEL_TEXT.estimate,
  PANEL_TEXT.actions,
] as const;
const TH = "px-2 py-2 text-start align-bottom font-normal";
const TD = "px-2 py-2 text-start align-top tabular-nums";
const NOTE = "block text-xs font-normal text-muted-foreground";

interface Row {
  position: PracticePosition;
  figures: PositionFigures;
}

/**
 * Change 174 broker-style-terminal (requirements 20, 22, 23): the open positions as one table, or as cards below 640px of
 * content width (D4). Each position has its figures and what must stay visible (expiry reminder, missing price, exercise
 * request and its warning). The sum adds known values only and says how many it leaves out; the estimate with the latest
 * trade enters no balance.
 */
export function PositionsTable({
  account,
  tickets,
}: {
  account: PracticeAccount;
  tickets: TicketController;
}) {
  const box = useRef<HTMLDivElement>(null);
  const width = useWidth(box);
  const rows: Row[] = account.positions.map((position) => ({
    position,
    figures: positionFigures(position, account.tradeFeeRate),
  }));
  const sums = {
    value: sumOf(rows.map((row) => row.figures.value)),
    profit: sumOf(rows.map((row) => row.figures.profit)),
    estimate: sumOf(rows.map((row) => row.figures.estimate)),
  };
  return (
    <div ref={box} className="space-y-2">
      {rows.length === 0 ? (
        <p className="text-sm text-muted-foreground">{PRACTICE_TEXT.noPositions}</p>
      ) : (
        <>
          {below(width, CARD_WIDTH) ? (
            <Cards rows={rows} sums={sums} account={account} tickets={tickets} />
          ) : (
            <Table rows={rows} sums={sums} account={account} tickets={tickets} />
          )}
          <p className="text-xs leading-6 text-muted-foreground">{PANEL_TEXT.estimateNote}</p>
        </>
      )}
    </div>
  );
}

interface Sums {
  value: ColumnSum;
  profit: ColumnSum;
  estimate: ColumnSum;
}

interface LayoutProps {
  rows: Row[];
  sums: Sums;
  account: PracticeAccount;
  tickets: TicketController;
}

function Table({ rows, sums, account, tickets }: LayoutProps) {
  return (
    <table className="w-full border-collapse text-sm">
      <caption className="sr-only">{PANEL_TEXT.positions}</caption>
      <thead>
        <tr className="text-xs text-muted-foreground">
          {COLUMNS.map((column) => (
            <th key={column} scope="col" className={TH}>
              {column}
            </th>
          ))}
        </tr>
      </thead>
      {rows.map(({ position, figures }) => (
        <tbody key={position.id} className="border-t border-border">
          <tr>
            <th scope="row" className={`${TD} font-semibold`}>
              {position.contractSymbol}
              <span className={NOTE}>
                <Terms position={position} />
              </span>
            </th>
            <td className={TD}>{formatNumber(position.quantity)}</td>
            <td className={TD}>
              {formatNumber(figures.averagePrice, { maximumFractionDigits: 2 })}
            </td>
            <td className={TD}>
              <Latest position={position} />
            </td>
            <td className={TD}>
              <Value position={position} figures={figures} account={account} />
            </td>
            <td className={TD}>
              {figures.profit === null ? "—" : <Signed amount={figures.profit} />}
            </td>
            <td className={TD}>
              <Estimate position={position} figures={figures} />
            </td>
            <td className={TD}>
              <Close position={position} account={account} tickets={tickets} />
            </td>
          </tr>
          <tr>
            <td colSpan={COLUMNS.length} className="px-2 pb-3 text-sm leading-7">
              <Notes position={position} account={account} />
            </td>
          </tr>
        </tbody>
      ))}
      <tfoot>
        <tr className="border-t-2 border-border font-semibold">
          <th scope="row" colSpan={4} className={`${TD} font-semibold`}>
            {PANEL_TEXT.sum}
          </th>
          <td className={TD}>
            <Sum sum={sums.value} signed={false} />
          </td>
          <td className={TD}>
            <Sum sum={sums.profit} signed />
          </td>
          <td className={TD}>
            <Sum sum={sums.estimate} signed />
          </td>
          <td className={TD} />
        </tr>
      </tfoot>
    </table>
  );
}

/** D4: one card per position with the table's figures under the same names, then a card of the sums. */
function Cards({ rows, sums, account, tickets }: LayoutProps) {
  return (
    <ul aria-label={PANEL_TEXT.positions} className="space-y-3">
      {rows.map(({ position, figures }) => (
        <li key={position.id} className={ROW}>
          <div className="flex items-start justify-between gap-2">
            <h3 className="font-semibold">
              {position.contractSymbol}
              <span className={NOTE}>
                <Terms position={position} />
              </span>
            </h3>
            <Close position={position} account={account} tickets={tickets} />
          </div>
          <dl className="grid grid-cols-2 gap-x-3 gap-y-1">
            <CardFigure label={PANEL_TEXT.contracts}>{formatNumber(position.quantity)}</CardFigure>
            <CardFigure label={PANEL_TEXT.averagePrice}>
              {formatNumber(figures.averagePrice, { maximumFractionDigits: 2 })}
            </CardFigure>
            <CardFigure label={PANEL_TEXT.latestTrade}>
              <Latest position={position} />
            </CardFigure>
            <CardFigure label={PANEL_TEXT.value}>
              <Value position={position} figures={figures} account={account} />
            </CardFigure>
            <CardFigure label={PANEL_TEXT.profit}>
              {figures.profit === null ? "—" : <Signed amount={figures.profit} />}
            </CardFigure>
            <CardFigure label={PANEL_TEXT.estimate}>
              <Estimate position={position} figures={figures} />
            </CardFigure>
          </dl>
          <Notes position={position} account={account} />
        </li>
      ))}
      <li className={ROW}>
        <h3 className="font-semibold">{PANEL_TEXT.sum}</h3>
        <dl className="grid grid-cols-1 gap-y-1 min-[360px]:grid-cols-3 min-[360px]:gap-x-3">
          <CardFigure label={PANEL_TEXT.value}>
            <Sum sum={sums.value} signed={false} />
          </CardFigure>
          <CardFigure label={PANEL_TEXT.profit}>
            <Sum sum={sums.profit} signed />
          </CardFigure>
          <CardFigure label={PANEL_TEXT.estimate}>
            <Sum sum={sums.estimate} signed />
          </CardFigure>
        </dl>
      </li>
    </ul>
  );
}

function CardFigure({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="min-w-0">
      <dt className="text-xs text-muted-foreground">{label}</dt>
      <dd className="font-semibold break-words tabular-nums">{children}</dd>
    </div>
  );
}

function Terms({ position }: { position: PracticePosition }) {
  return (
    <>
      {sideText(position.side)} {position.underlyingSymbol}، اعمال {formatNumber(position.strike)}،
      سررسید {day(position.expiry)}
    </>
  );
}

function Latest({ position }: { position: PracticePosition }) {
  return position.latestPrice === null ? (
    "—"
  ) : (
    <>
      {formatNumber(position.latestPrice)}
      {position.latestTradingDate && (
        <span className={NOTE}>{day(position.latestTradingDate)}</span>
      )}
    </>
  );
}

const oldPriceOf = (position: PracticePosition, account: PracticeAccount) =>
  position.lastPriceDate !== null && position.lastPriceDate !== account.lastProcessedDate;

function Value({
  position,
  figures,
  account,
}: {
  position: PracticePosition;
  figures: PositionFigures;
  account: PracticeAccount;
}) {
  return (
    <>
      {figures.value === null ? "—" : rial(figures.value)}
      {oldPriceOf(position, account) && (
        <span className={NOTE}>
          {PANEL_TEXT.priceOf} {day(position.lastPriceDate!)}
        </span>
      )}
    </>
  );
}

function Estimate({ position, figures }: { position: PracticePosition; figures: PositionFigures }) {
  return figures.estimate === null ? (
    "—"
  ) : (
    <>
      <Signed amount={figures.estimate} />
      {position.latestTradingDate && (
        <span className={NOTE}>
          {PANEL_TEXT.priceOf} {day(position.latestTradingDate)}
        </span>
      )}
    </>
  );
}

/** Requirement 23: the sell ticket, filled with the sellable quantity; nothing is sent from here. */
function Close({
  position,
  account,
  tickets,
}: {
  position: PracticePosition;
  account: PracticeAccount;
  tickets: TicketController;
}) {
  if (daysBetween(account.today, position.expiry) < 0) return "—";
  return position.sellableQuantity > 0 ? (
    <button
      type="button"
      className={`${SECONDARY.replace("min-h-11", "min-h-9 pointer-coarse:min-h-11")} whitespace-nowrap`}
      aria-label={`${PANEL_TEXT.close} ${position.contractSymbol}`}
      onClick={() => tickets.open(position.contractSymbol, "sell", position.side)}
    >
      {PANEL_TEXT.close}
    </button>
  ) : (
    <span className="text-xs text-muted-foreground">{PANEL_TEXT.notSellable}</span>
  );
}

/** Requirement 22: what stays visible beside the figures, not only in a tooltip. */
function Notes({ position, account }: { position: PracticePosition; account: PracticeAccount }) {
  const daysLeft = daysBetween(account.today, position.expiry);
  return (
    <div className="space-y-1 text-sm leading-7">
      {position.lastPriceDate === null && (
        <p className="text-muted-foreground">{PRACTICE_TEXT.noPrice}</p>
      )}
      {oldPriceOf(position, account) && (
        <p className="text-muted-foreground">
          {PRACTICE_TEXT.notCurrent} ({day(position.lastPriceDate!)})
        </p>
      )}
      {daysLeft < 0 ? (
        <p role="note">{PRACTICE_TEXT.awaitingExpiry}</p>
      ) : (
        <>
          {position.sellableQuantity === 0 && (
            <p className="text-muted-foreground">{PRACTICE_TEXT.nothingSellable}</p>
          )}
          <Exercise position={position} soon={daysLeft <= REMINDER_DAYS} />
        </>
      )}
    </div>
  );
}

function Sum({ sum, signed }: { sum: ColumnSum; signed: boolean }) {
  return (
    <>
      {sum.total === null ? "—" : signed ? <Signed amount={sum.total} /> : rial(sum.total)}
      {sum.leftOut > 0 && (
        <span className={NOTE}>
          {formatNumber(sum.leftOut)} {PANEL_TEXT.leftOut}
        </span>
      )}
    </>
  );
}
