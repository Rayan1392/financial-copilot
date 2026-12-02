import type { PracticePosition } from "@/lib/option-practice.functions";
import { sellProceeds } from "./cost";

/** Change 174 broker-style-terminal (requirement 20): the figures of one row of the open positions. */
export interface PositionFigures {
  /** Rial per share, fee included: cost ÷ (contracts × size). */
  averagePrice: number;
  /** End-of-day value; null without a price. */
  value: number | null;
  /** End-of-day value − cost. */
  profit: number | null;
  /**
   * OQ-267: what a sale of every contract at the latest trade price would leave after its fee, less the cost. Only shown;
   * it enters no balance, total or record.
   */
  estimate: number | null;
}

export function positionFigures(position: PracticePosition, tradeFeeRate: number): PositionFigures {
  const shares = position.quantity * position.contractSize;
  return {
    averagePrice: shares > 0 ? position.cost / shares : 0,
    value: position.value,
    profit: position.value === null ? null : position.value - position.cost,
    estimate:
      position.latestPrice === null
        ? null
        : sellProceeds(
            position.quantity,
            position.latestPrice,
            position.contractSize,
            tradeFeeRate,
          ) - position.cost,
  };
}

/** A column's sum over its known values only, and how many rows it leaves out (AC-05). */
export interface ColumnSum {
  total: number | null;
  leftOut: number;
}

export function sumOf(values: readonly (number | null)[]): ColumnSum {
  const known = values.filter((value): value is number => value !== null);
  return {
    total: known.length === 0 ? null : known.reduce((sum, value) => sum + value, 0),
    leftOut: values.length - known.length,
  };
}
