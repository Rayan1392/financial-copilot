import { describe, expect, it } from "vitest";
import type { FundAdminSummary } from "@/integrations/financial-copilot/fund-portfolio-admin-client";
import type {
  CodalFetchItem,
  CodalFetchRunView,
} from "@/integrations/financial-copilot/fund-portfolio-codal-client";
import {
  codalStates,
  isListRun,
  filterFunds,
  nextSort,
  pageCount,
  pageNumbers,
  sortFunds,
} from "../funds-table";

// Change 179 «funds-table-redesign».

const fund = (id: string, symbol: string, months = 1, last = "2026-11-21"): FundAdminSummary => ({
  fund: {
    fundId: id,
    nameInReports: `صندوق سرمايه گذاري ${symbol}`,
    officialName: null,
    symbol,
    tradingInstrumentId: null,
    aliases: [],
  },
  monthsOnFile: months,
  lastPeriodEnd: last,
  lastPeriodEndJalali: "1405/08/30",
  unresolvedLinesInLastReport: 0,
});

const item = (
  fundId: string,
  period: string,
  outcome: CodalFetchItem["outcome"],
): CodalFetchItem => ({
  id: `${fundId}-${period}-${outcome}`,
  tracingNo: 1,
  attachmentId: "a",
  codalSymbol: "x",
  attachmentDescription: "d",
  periodEndJalali: period,
  isCorrection: false,
  fundId,
  fundSymbol: null,
  outcome,
  message: null,
  reportId: null,
  revision: null,
  unresolvedCount: null,
  letterUrl: null,
  createdAtUtc: "2026-12-04T10:00:00Z",
});

const view = (
  run: Partial<CodalFetchRunView["run"]>,
  items: CodalFetchItem[] = [],
): CodalFetchRunView => ({
  run: {
    id: "run-1",
    status: "Running",
    requestedBy: "admin",
    fundId: null,
    monthsBack: 1,
    createdAtUtc: "",
    startedAtUtc: null,
    finishedAtUtc: null,
    failureMessage: null,
    lettersSeen: 0,
    attachmentsSeen: 0,
    ...run,
  },
  items,
});

describe("funds table", () => {
  it("searches symbol and name, ignoring Arabic ی/ک and spaces", () => {
    const funds = [fund("1", "داریوش"), fund("2", "کهکشان"), fund("3", "ویستا")];
    expect(filterFunds(funds, " كهكشان ").map((f) => f.fund.fundId)).toEqual(["2"]);
    expect(filterFunds(funds, "سرمايه").length).toBe(3);
    expect(filterFunds(funds, "").length).toBe(3);
  });

  it("sorts by a column in both directions, ties by symbol", () => {
    const funds = [fund("1", "ب", 3), fund("2", "الف", 3), fund("3", "پ", 1)];
    const byMonths = nextSort({ key: "symbol", direction: "asc" }, "months");
    expect(byMonths).toEqual({ key: "months", direction: "desc" });
    expect(sortFunds(funds, byMonths).map((f) => f.fund.symbol)).toEqual(["الف", "ب", "پ"]);
    expect(sortFunds(funds, nextSort(byMonths, "months")).map((f) => f.fund.symbol)).toEqual([
      "پ",
      "الف",
      "ب",
    ]);
  });

  it("counts pages and shows gaps", () => {
    expect(pageCount(0, 10)).toBe(1);
    expect(pageCount(42, 10)).toBe(5);
    expect(pageNumbers(1, 5)).toEqual([1, 2, 3, 4, 5]);
    expect(pageNumbers(6, 12)).toEqual([1, null, 5, 6, 7, null, 12]);
    expect(pageNumbers(1, 12)).toEqual([1, 2, 3, 4, null, 12]);
    expect(pageNumbers(12, 12)).toEqual([1, null, 9, 10, 11, 12]);
  });

  it("marks the fund being read, the ones done, and the ones still queued", () => {
    // Ordinal order of the Codal symbols: داریوش < رویین < ویستا.
    const funds = [
      fund("d", "داریوش"),
      fund("food", "سورنافود"),
      fund("royin", "رویین"),
      fund("v", "ویستا"),
      fund("none", "بی‌کدال"),
    ];
    const symbols = new Map<string, string | null>([
      ["d", "داریوش"],
      ["food", "رویین"],
      ["royin", "رویین"],
      ["v", "ویستا"],
      ["none", null],
    ]);
    const states = codalStates(
      view(
        {
          currentCodalSymbol: "رویین",
          currentPeriodEndJalali: "1405/08/30",
          symbolsTotal: 3,
          symbolsDone: 1,
        },
        [],
      ),
      funds,
      symbols,
    );
    expect(states.get("d")).toEqual({ kind: "nothingNew" });
    expect(states.get("food")).toEqual({ kind: "current", periodEndJalali: "1405/08/30" });
    expect(states.get("royin")?.kind).toBe("current");
    expect(states.get("v")).toEqual({ kind: "queued" });
    expect(states.get("none")).toEqual({ kind: "noCodalSymbol" });
  });

  it("after the run, shows each fund's newest month and outcome", () => {
    const funds = [fund("d", "داریوش"), fund("v", "ویستا")];
    const symbols = new Map<string, string | null>([
      ["d", "داریوش"],
      ["v", "ویستا"],
    ]);
    const states = codalStates(
      view({ status: "Succeeded", symbolsTotal: 2, symbolsDone: 2 }, [
        item("d", "1405/07/30", "MonthExists"),
        item("d", "1405/08/30", "Imported"),
      ]),
      funds,
      symbols,
    );
    const done = states.get("d");
    expect(done?.kind).toBe("done");
    if (done?.kind === "done") {
      expect(done.item.periodEndJalali).toBe("1405/08/30");
      expect(done.months).toBe(2);
    }
    expect(states.get("v")).toEqual({ kind: "nothingNew" });
  });

  it("a one-fund run leaves the other funds out, and a stopped run marks unread funds", () => {
    const funds = [fund("d", "داریوش"), fund("v", "ویستا")];
    const symbols = new Map<string, string | null>([
      ["d", "داریوش"],
      ["v", "ویستا"],
    ]);
    expect(codalStates(view({ fundId: "v" }), funds, symbols).get("d")).toEqual({
      kind: "outOfScope",
    });
    const stopped = codalStates(
      view({ status: "Failed", symbolsTotal: 2, symbolsDone: 1 }),
      funds,
      symbols,
    );
    expect(stopped.get("d")).toEqual({ kind: "nothingNew" });
    expect(stopped.get("v")).toEqual({ kind: "notReached" });
  });

  it("a run over Codal's list marks skipped funds as already received and the others by the run's end", () => {
    const funds = [fund("d", "داریوش"), fund("v", "ویستا"), fund("a", "آتش")];
    const symbols = new Map<string, string | null>([
      ["d", "داریوش"],
      ["v", "ویستا"],
      ["a", "آتش"],
    ]);
    const items = [item("d", "1405/08/30", "AlreadyStored")];
    const running = codalStates(
      view(
        { currentCodalSymbol: "آتش", currentPeriodEndJalali: "1405/08/30", pagesRead: 1 },
        items,
      ),
      funds,
      symbols,
    );
    expect(running.get("a")?.kind).toBe("current");
    expect(running.get("v")).toEqual({ kind: "queued" });
    const d = running.get("d");
    expect(d?.kind === "done" && d.item.outcome).toBe("AlreadyStored");

    const finished = codalStates(
      view({ status: "Succeeded", pagesRead: 2 }, items),
      funds,
      symbols,
    );
    expect(finished.get("v")).toEqual({ kind: "nothingNew" });
    expect(isListRun(view({ status: "Succeeded" }).run)).toBe(true);
    expect(isListRun(view({ symbolsTotal: 3 }).run)).toBe(false);
  });
});
