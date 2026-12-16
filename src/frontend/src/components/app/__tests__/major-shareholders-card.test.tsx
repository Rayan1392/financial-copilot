import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { AssistantChatBlock } from "@/lib/chat.functions";
import { renderNodeToPngBlob } from "@/lib/chat/answer-image";
import { AnswerActions } from "../answer-actions";
import { AnswerSharePicture } from "../answer-share-frame";
import { MajorShareholdersCard } from "../major-shareholders-card";
import { NO_CHANGE_FOR_PICTURE, majorShareholdersPictures } from "../major-shareholders-pictures";
import { MajorShareholdersPoster } from "../major-shareholders-poster";
import { MessageList } from "../message-list";
import {
  bought,
  changeSet,
  manyChanges,
  shareholdersCard,
  sold,
  unchangedCard,
} from "./major-shareholders-fixtures";

// Feature 182: the major shareholders card, its Instagram pictures and the choice between its pictures. The capture
// library is replaced; everything else is real.
vi.mock("@/lib/chat/answer-image", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/chat/answer-image")>()),
  renderNodeToPngBlob: vi.fn(),
}));
vi.mock("@/components/app/follow-symbol-button", () => ({ FollowSymbolButton: () => null }));
vi.mock("@/lib/chat.functions", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/chat.functions")>()),
  chargeAnswerPicture: vi.fn(async () => ({ ok: true, insufficientCredit: false })),
}));

const draw = vi.mocked(renderNodeToPngBlob);
const png = new Blob(["png"], { type: "image/png" });

class FakeClipboardItem {
  constructor(readonly items: Record<string, Promise<Blob>>) {}
}

function stubClipboard() {
  const write = vi.fn(async ([item]: FakeClipboardItem[]) => {
    await item.items["image/png"];
  });
  vi.stubGlobal("ClipboardItem", FakeClipboardItem);
  Object.defineProperty(navigator, "clipboard", {
    value: { write, writeText: vi.fn().mockResolvedValue(undefined) },
    configurable: true,
  });
  return write;
}

const press = (element: HTMLElement) =>
  act(async () => {
    fireEvent.click(element);
  });

beforeEach(() => {
  draw.mockImplementation(async (node) => {
    await node;
    return png;
  });
});

afterEach(() => {
  vi.unstubAllGlobals();
  draw.mockReset();
  for (const key of ["share", "canShare", "clipboard"] as const) {
    delete (navigator as unknown as Record<string, unknown>)[key];
  }
});

describe("MajorShareholdersCard", () => {
  it("opens on the list of the answer, with each holder's change on its row", () => {
    render(<MajorShareholdersCard data={shareholdersCard()} />);

    expect(screen.getByRole("heading", { name: "سهامداران عمدهٔ فولاد" })).toBeInTheDocument();
    expect(screen.getByTestId("major-shareholders-as-of").parentElement).toHaveTextContent(
      /^فولاد مبارکه اصفهان · پس از معاملات ۱۱ آذر ۱۴۰۵$/,
    );
    expect(
      screen.getByRole("img", { name: "۴ سهامدار بالای یک درصد ۳۳٫۴۹٪ شرکت را دارند" }),
    ).toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "همهٔ سهامداران (۴)" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(screen.getByRole("tab", { name: "تغییرها (۴)" })).toHaveAttribute(
      "aria-selected",
      "false",
    );

    const rows = within(screen.getByTestId("major-shareholders-rows")).getAllByRole("listitem");
    expect(rows).toHaveLength(5);
    expect(rows[0]).toHaveTextContent("سرمایه‌گذاری توسعهٔ معادن");
    expect(rows[0]).toHaveTextContent("۱۷٫۲٪");
    expect(rows[0]).toHaveTextContent("۱۳٫۷۶ میلیارد سهم");
    expect(rows[1]).toHaveTextContent("خرید ۱۲٫۵ میلیون سهم");
    expect(rows[2]).toHaveTextContent("فروش ۴۸ میلیون سهم");
    expect(rows[3]).toHaveTextContent("ورود به فهرست");
    // The holder that left the list is last.
    expect(rows[4]).toHaveTextContent("سرمایه‌گذاری قدیمی");
    expect(rows[4]).toHaveTextContent("زیر ۱٪");
    expect(rows[4]).toHaveTextContent("خروج از فهرست");
    expect(screen.queryByTestId("major-shareholders-table")).not.toBeInTheDocument();
  });

  it("shows who bought, sold, entered and left under «تغییرها», with words next to the colours", async () => {
    const onViewChange = vi.fn();
    render(<MajorShareholdersCard data={shareholdersCard()} onViewChange={onViewChange} />);

    await press(screen.getByRole("tab", { name: "تغییرها (۴)" }));

    expect(onViewChange).toHaveBeenCalledWith("changes");
    expect(screen.getByText("نسبت به فهرست ۱۰ آذر ۱۴۰۵")).toBeInTheDocument();
    const ups = within(screen.getByTestId("major-shareholders-group-up"));
    expect(ups.getByRole("heading", { name: /خرید و ورود/ })).toBeInTheDocument();
    expect(ups.getByText("ورود به فهرست · اکنون ۱٫۰۸٪")).toBeInTheDocument();
    expect(ups.getByText("خرید · ۸٫۲۹٪ ← ۸٫۳۱٪")).toBeInTheDocument();
    expect(ups.getByText("+۱۲٫۵")).toBeInTheDocument();
    expect(ups.getByText(/میلیون سهم · ≈ ۶٫۲ میلیارد تومان/)).toBeInTheDocument();
    const downs = within(screen.getByTestId("major-shareholders-group-down"));
    expect(downs.getByRole("heading", { name: /فروش و خروج/ })).toBeInTheDocument();
    expect(downs.getByText("خروج از فهرست · آخرین ثبت ۱٫۰۳٪")).toBeInTheDocument();
    expect(downs.getByText("−۴۸")).toBeInTheDocument();
    expect(screen.getByText("ارزش‌ها تقریبی و با قیمت پایانی است.")).toBeInTheDocument();

    const tiles = within(screen.getByTestId("major-shareholders-tiles"));
    expect(tiles.getByText("۱ سهامدار · حدود ۶٫۲ میلیارد تومان")).toBeInTheDocument();
    expect(tiles.getByText("از ۱٪ بالاتر رفت")).toBeInTheDocument();
    expect(tiles.getByText("به زیر ۱٪ رسید")).toBeInTheDocument();
  });

  it("offers the periods the answer has and switches between them", async () => {
    const onWindowChange = vi.fn();
    render(
      <MajorShareholdersCard
        data={shareholdersCard({ view: "changes" })}
        onWindowChange={onWindowChange}
      />,
    );

    const periods = within(screen.getByRole("group", { name: "بازهٔ تغییر" }));
    expect(periods.getAllByRole("button").map((button) => button.textContent)).toEqual([
      "آخرین تغییر",
      "۳۰ روز",
    ]);
    expect(periods.getByRole("button", { name: "آخرین تغییر" })).toHaveAttribute(
      "aria-pressed",
      "true",
    );

    await press(periods.getByRole("button", { name: "۳۰ روز" }));

    expect(onWindowChange).toHaveBeenCalledWith("d30");
    expect(periods.getByRole("button", { name: "۳۰ روز" })).toHaveAttribute("aria-pressed", "true");
    expect(screen.getByText("نسبت به فهرست ۱۱ آبان ۱۴۰۵")).toBeInTheDocument();
    expect(screen.getByText("+۳۰")).toBeInTheDocument();
    expect(screen.queryByTestId("major-shareholders-group-down")).not.toBeInTheDocument();
    // Without a price on file the period has no value, and the value note goes with it.
    expect(screen.queryByText("ارزش‌ها تقریبی و با قیمت پایانی است.")).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "تغییرها (۱)" })).toBeInTheDocument();
  });

  it("moves between the two views with the arrow keys", () => {
    render(<MajorShareholdersCard data={shareholdersCard()} />);

    fireEvent.keyDown(screen.getByRole("tablist", { name: "نمای کارت" }), { key: "ArrowLeft" });

    expect(screen.getByRole("tab", { name: "تغییرها (۴)" })).toHaveAttribute(
      "aria-selected",
      "true",
    );
    expect(screen.getByRole("tabpanel")).toContainElement(
      screen.getByTestId("major-shareholders-changes"),
    );
  });

  it("is a table where the card is wide", () => {
    render(<MajorShareholdersCard data={shareholdersCard()} layout="table" />);

    const table = within(screen.getByTestId("major-shareholders-table"));
    expect(table.getAllByRole("columnheader").map((cell) => cell.textContent)).toEqual([
      "#",
      "سهامدار",
      "درصد",
      "تعداد سهم",
      "تغییر",
      "ارزش تقریبی",
    ]);
    const rows = table.getAllByRole("row");
    expect(rows).toHaveLength(6);
    expect(rows[1]).toHaveTextContent("بدون تغییر");
    expect(rows[2]).toHaveTextContent("۶٫۲ میلیارد تومان");
    expect(rows[5]).toHaveTextContent("قبلاً ۸۲۴ میلیون سهم");
    expect(screen.queryByTestId("major-shareholders-rows")).not.toBeInTheDocument();
  });

  it("says since when a share with one stored list is tracked", () => {
    render(<MajorShareholdersCard data={shareholdersCard({ view: "changes", changeSets: [] })} />);

    expect(
      screen.getByText("فهرست این نماد از ۲۷ مهر ۱۴۰۵ پایش می‌شود و تا امروز تغییری نداشته است."),
    ).toBeInTheDocument();
    expect(screen.queryByTestId("major-shareholders-tiles")).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "تغییرها (۰)" })).toBeInTheDocument();
  });

  it("reads a capital change in percentage points, without «خرید» or «فروش»", () => {
    const capital = changeSet({
      capitalChanged: true,
      priceDate: null,
      items: [
        { ...bought, sharesDelta: null, percentDelta: 0.5, valueToman: null },
        { ...sold, sharesDelta: null, percentDelta: -0.5, valueToman: null },
      ],
      bought: { holders: 1, shares: null, valueToman: null },
      sold: { holders: 1, shares: null, valueToman: null },
      entered: 0,
      left: 0,
    });
    render(
      <MajorShareholdersCard data={shareholdersCard({ view: "changes", changeSets: [capital] })} />,
    );

    expect(
      screen.getByText(
        "تعداد سهام شرکت در این فاصله تغییر کرده است؛ تغییرها بر پایهٔ درصد مالکیت نشان داده می‌شود.",
      ),
    ).toBeInTheDocument();
    const changes = within(screen.getByTestId("major-shareholders-changes"));
    expect(changes.getByText("افزایش سهم · ۸٫۲۹٪ ← ۸٫۳۱٪")).toBeInTheDocument();
    expect(changes.getByText("+۰٫۵")).toBeInTheDocument();
    expect(changes.getByText("−۰٫۵")).toBeInTheDocument();
    expect(changes.getAllByText("واحد درصد")).toHaveLength(2);
    expect(screen.getByTestId("major-shareholders-card")).not.toHaveTextContent(/خرید|فروش/);
  });

  it("says when a period has no change", () => {
    const quiet = changeSet({
      window: "d7",
      items: [],
      bought: { holders: 0, shares: 0, valueToman: null },
      sold: { holders: 0, shares: 0, valueToman: null },
      entered: 0,
      left: 0,
    });
    render(
      <MajorShareholdersCard
        data={shareholdersCard({ view: "changes", window: "d7", changeSets: [quiet] })}
      />,
    );

    expect(screen.getByText("در ۷ روز اخیر تغییری ثبت نشده است.")).toBeInTheDocument();
  });

  it("shows only the changes, without controls, in the changes picture", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={shareholdersCard()} view="changes" window="latest" />
      </AnswerSharePicture>,
    );

    expect(screen.getByText("تغییر سهامداران عمده — آخرین تغییر")).toBeInTheDocument();
    expect(screen.getByTestId("major-shareholders-group-up")).toBeInTheDocument();
    expect(screen.getByTestId("major-shareholders-tiles")).toBeInTheDocument();
    expect(screen.queryByRole("tablist")).not.toBeInTheDocument();
    expect(screen.queryByRole("group", { name: "بازهٔ تغییر" })).not.toBeInTheDocument();
    expect(screen.queryByTestId("major-shareholders-ownership")).not.toBeInTheDocument();
    expect(screen.queryByTestId("major-shareholders-rows")).not.toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("shows the whole list in the whole-card picture", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={shareholdersCard()} view="list" window="latest" />
      </AnswerSharePicture>,
    );

    expect(screen.getByTestId("major-shareholders-ownership")).toBeInTheDocument();
    expect(screen.getByTestId("major-shareholders-rows")).toBeInTheDocument();
    expect(screen.queryByTestId("major-shareholders-changes")).not.toBeInTheDocument();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});

// BUG-103: the tiles and pills of the list view and of the whole-card picture belong to a period, which they name.
describe("the period of the list view (BUG-103)", () => {
  const period = () => screen.getByTestId("major-shareholders-period");

  it("names the chosen period and its base list in the whole-card picture", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={shareholdersCard()} view="list" window="d30" />
      </AnswerSharePicture>,
    );

    expect(period()).toHaveTextContent(/^تغییرها در ۳۰ روز اخیر · نسبت به فهرست ۱۱ آبان ۱۴۰۵$/);
    // The line comes before the tiles it describes.
    expect(
      period().compareDocumentPosition(screen.getByTestId("major-shareholders-tiles")) &
        Node.DOCUMENT_POSITION_FOLLOWING,
    ).toBeTruthy();
  });

  it("follows the period chosen under «تغییرها» when the list tab opens", async () => {
    render(<MajorShareholdersCard data={shareholdersCard({ view: "changes" })} />);
    expect(screen.queryByTestId("major-shareholders-period")).not.toBeInTheDocument();

    await press(screen.getByRole("button", { name: "۳۰ روز" }));
    await press(screen.getByRole("tab", { name: "همهٔ سهامداران (۴)" }));

    expect(period()).toHaveTextContent("تغییرها در ۳۰ روز اخیر · نسبت به فهرست ۱۱ آبان ۱۴۰۵");
  });

  it("keeps the start of tracking for a partial period", () => {
    const card = shareholdersCard({
      changeSets: [changeSet({ window: "d90", partial: true })],
      window: "d90",
    });
    render(<MajorShareholdersCard data={card} />);

    expect(period()).toHaveTextContent(
      "تغییرها در ۹۰ روز اخیر · نسبت به فهرست ۱۰ آذر ۱۴۰۵، که پایش این نماد از آن شروع شد",
    );
  });

  it("words the latest set by the card's version", () => {
    const { unmount } = render(<MajorShareholdersCard data={shareholdersCard()} />);
    expect(period()).toHaveTextContent(/^آخرین تغییر · نسبت به فهرست ۱۰ آذر ۱۴۰۵$/);
    unmount();

    render(<MajorShareholdersCard data={shareholdersCard({ schemaVersion: 2 })} />);
    expect(period()).toHaveTextContent(
      /^تغییرها در آخرین روز معاملاتی · نسبت به فهرست ۱۰ آذر ۱۴۰۵$/,
    );
  });

  it("names only the session when the latest session brought no change", () => {
    render(<MajorShareholdersCard data={unchangedCard()} />);

    expect(period()).toHaveTextContent(/^تغییرها در آخرین روز معاملاتی$/);
  });

  it("is left to the chips and the title in the changes view", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={shareholdersCard()} view="changes" window="d30" />
      </AnswerSharePicture>,
    );

    expect(screen.queryByTestId("major-shareholders-period")).not.toBeInTheDocument();
    expect(screen.getByText("تغییر سهامداران عمده — ۳۰ روز اخیر")).toBeInTheDocument();
  });

  it("is absent while the share has one stored list", () => {
    render(<MajorShareholdersCard data={shareholdersCard({ changeSets: [] })} />);

    expect(screen.queryByTestId("major-shareholders-period")).not.toBeInTheDocument();
  });
});

// Change 181 «latest-session-date» (BUG-102): version 2 is dated by the latest session; a stored version 1 keeps its words.
describe("a card of version 2", () => {
  it("is dated by the latest session and says since when the list has not changed", () => {
    render(<MajorShareholdersCard data={unchangedCard({ view: "changes" })} />);

    expect(screen.getByTestId("major-shareholders-as-of")).toHaveTextContent(
      "پس از معاملات ۱۲ آذر ۱۴۰۵",
    );
    expect(screen.getByText("بدون تغییر از ۱۱ آذر ۱۴۰۵")).toBeInTheDocument();
    const periods = within(screen.getByRole("group", { name: "بازهٔ تغییر" }));
    expect(periods.getAllByRole("button").map((button) => button.textContent)).toEqual([
      "آخرین روز",
      "۳۰ روز",
    ]);
    // The latest session brought no change: one sentence instead of the base line.
    expect(
      screen.getByText(
        "در آخرین روز معاملاتی (۱۲ آذر ۱۴۰۵) فهرست تغییری نکرد؛ آخرین تغییر در ۱۱ آذر ۱۴۰۵ بود.",
      ),
    ).toBeInTheDocument();
    expect(screen.queryByText(/^نسبت به فهرست/)).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "تغییرها (۰)" })).toBeInTheDocument();
  });

  it("keeps the base line of a period that has changes", async () => {
    render(<MajorShareholdersCard data={unchangedCard({ view: "changes" })} />);

    await press(screen.getByRole("button", { name: "۳۰ روز" }));

    expect(screen.getByText("نسبت به فهرست ۱۱ آبان ۱۴۰۵")).toBeInTheDocument();
    expect(screen.getByText("+۳۰")).toBeInTheDocument();
  });

  it("names the latest trading session in the changes picture, on one line", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={unchangedCard()} view="changes" window="d30" />
      </AnswerSharePicture>,
    );

    expect(screen.getByText("تغییر سهامداران عمده — ۳۰ روز اخیر")).toHaveClass("whitespace-nowrap");
    expect(screen.getByTestId("major-shareholders-as-of")).toHaveClass("whitespace-nowrap");
    expect(screen.getByText("بدون تغییر از ۱۱ آذر ۱۴۰۵")).toHaveClass("whitespace-nowrap");
  });

  it("titles the latest set «آخرین روز معاملاتی» when it has changes", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard
          data={shareholdersCard({ schemaVersion: 2 })}
          view="changes"
          window="latest"
        />
      </AnswerSharePicture>,
    );

    expect(screen.getByText("تغییر سهامداران عمده — آخرین روز معاملاتی")).toBeInTheDocument();
    expect(screen.getByText("نسبت به فهرست ۱۰ آذر ۱۴۰۵")).toBeInTheDocument();
  });

  it("offers no change picture for an unchanged latest session", () => {
    const formats = majorShareholdersPictures(unchangedCard(), "latest");

    expect(formats.filter((format) => format.disabledReason).map((format) => format.id)).toEqual([
      "changes",
      "post",
      "story",
    ]);
  });
});

describe("MajorShareholdersPoster", () => {
  it("is a 4:5 post with the six largest changes and the number left out", () => {
    const set = manyChanges();
    render(<MajorShareholdersPoster data={shareholdersCard()} set={set} format="post" />);

    const poster = screen.getByTestId("major-shareholders-poster-post");
    expect([poster.style.width, poster.style.height]).toEqual(["540px", "675px"]);
    expect(poster).toHaveTextContent("ساپیو");
    expect(poster).toHaveTextContent("تغییر سهامداران عمده · آخرین تغییر");
    expect(poster).toHaveTextContent("فولاد");
    expect(poster).toHaveTextContent("۱۱ آذر ۱۴۰۵");
    expect(poster).toHaveTextContent("منبع: TSETMC · توصیهٔ خرید یا فروش نیست");
    expect(poster).toHaveTextContent("sapioai.ir");
    const rows = within(poster).getAllByRole("listitem");
    expect(rows).toHaveLength(7);
    expect(rows[0]).toHaveTextContent("سهامدار شمارهٔ ۱");
    expect(rows[0]).toHaveTextContent("+۹");
    expect(rows[5]).toHaveTextContent("سهامدار شمارهٔ ۶");
    expect(rows[6]).toHaveTextContent("و ۳ تغییر دیگر در ساپیو");
  });

  it("is a 9:16 story with eight rows and free bands at the top and bottom", () => {
    render(
      <MajorShareholdersPoster data={shareholdersCard()} set={manyChanges()} format="story" />,
    );

    const poster = screen.getByTestId("major-shareholders-poster-story");
    expect([poster.style.width, poster.style.height]).toEqual(["540px", "960px"]);
    // 13% of 960 px.
    expect(poster.style.padding).toBe("125px 38px");
    const rows = within(poster).getAllByRole("listitem");
    expect(rows).toHaveLength(9);
    expect(rows[8]).toHaveTextContent("و ۱ تغییر دیگر در ساپیو");
  });

  it("names the latest trading session and the day of the last change in version 2", () => {
    const card = unchangedCard();
    render(<MajorShareholdersPoster data={card} set={card.changeSets[1]} format="post" />);

    const poster = screen.getByTestId("major-shareholders-poster-post");
    expect(poster).toHaveTextContent("تغییر سهامداران عمده · ۳۰ روز اخیر");
    expect(poster).toHaveTextContent("۱۲ آذر ۱۴۰۵ · بدون تغییر از ۱۱ آذر ۱۴۰۵");
    expect(within(poster).getByText(/^تغییر سهامداران عمده/)).toHaveClass("whitespace-nowrap");
    expect(within(poster).getByText(/بدون تغییر از/)).toHaveClass("whitespace-nowrap");
  });

  it("names every kind of change and leaves out the line when all rows fit", () => {
    render(<MajorShareholdersPoster data={shareholdersCard()} set={changeSet()} format="post" />);

    const poster = screen.getByTestId("major-shareholders-poster-post");
    expect(within(poster).getAllByRole("listitem")).toHaveLength(4);
    expect(poster).toHaveTextContent("ورود به فهرست · ۱٫۰۸٪");
    expect(poster).toHaveTextContent("خرید · ۸٫۲۹٪ ← ۸٫۳۱٪");
    expect(poster).toHaveTextContent("خروج از فهرست · آخرین ثبت ۱٫۰۳٪");
    expect(poster).toHaveTextContent("فروش · ۶٫۹۶٪ ← ۶٫۹٪");
    expect(poster).not.toHaveTextContent("تغییر دیگر");
  });
});

// BUG-098: a picture keeps each element's on-screen size, so a short label that another browser lays out a little wider
// would wrap inside it and spill over the next line. These labels must stay on one line.
describe("one-line labels in the pictures (BUG-098)", () => {
  const oneLine = (elements: Iterable<Element>) => {
    const list = [...elements];
    expect(list.length).toBeGreaterThan(0);
    for (const element of list) expect(element).toHaveClass("whitespace-nowrap");
  };

  it("keeps the legend, tiles, counts, percents and pills of the whole card on one line", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={shareholdersCard()} view="list" window="latest" />
      </AnswerSharePicture>,
    );

    oneLine(screen.getByTestId("major-shareholders-ownership").querySelectorAll("p > span"));
    const tiles = screen.getByTestId("major-shareholders-tiles");
    oneLine(tiles.querySelectorAll("dt"));
    oneLine(tiles.querySelectorAll("dt + dd"));
    const rows = screen.getByTestId("major-shareholders-rows");
    oneLine(rows.querySelectorAll("[title]"));
    oneLine(within(rows).getAllByText(/^[۰-۹٫]+٪$/));
    oneLine([within(rows).getByText("زیر ۱٪"), within(rows).getByText(/^قبلاً/)]);
    oneLine(rows.querySelectorAll(".rounded-full"));
  });

  it("keeps the group headings and the second line of each change on one line", () => {
    render(
      <AnswerSharePicture width={560}>
        <MajorShareholdersCard data={shareholdersCard()} view="changes" window="latest" />
      </AnswerSharePicture>,
    );

    const changes = screen.getByTestId("major-shareholders-changes");
    oneLine(changes.querySelectorAll("h4"));
    oneLine(changes.querySelectorAll("li > p:last-child > span"));
  });

  it("keeps the date, totals, row lines and source of a poster on one line", () => {
    render(<MajorShareholdersPoster data={shareholdersCard()} set={changeSet()} format="post" />);

    const poster = screen.getByTestId("major-shareholders-poster-post");
    oneLine([within(poster).getByText("۱۱ آذر ۱۴۰۵"), within(poster).getByText(/^منبع: TSETMC/)]);
    oneLine([within(poster).getByText("خرید"), within(poster).getByText("فروش")]);
    oneLine(within(poster).getAllByText(/ · /, { selector: "li p" }));
  });
});

describe("the pictures of a major shareholders answer", () => {
  it("offers the changes, the whole card, an Instagram post and a story", () => {
    const formats = majorShareholdersPictures(shareholdersCard(), "latest");

    expect(formats.map((format) => [format.id, format.label])).toEqual([
      ["changes", "فقط تغییرها"],
      ["card", "کل کارت"],
      ["post", "پست اینستاگرام"],
      ["story", "استوری اینستاگرام"],
    ]);
    expect(formats.map((format) => [format.source.width, format.source.height])).toEqual([
      [560, undefined],
      [560, undefined],
      [540, 675],
      [540, 960],
    ]);
    expect(formats.map((format) => format.source.fileName)).toEqual([
      "سهامداران-عمده-فولاد-1405-09-11-تغییرها.png",
      "سهامداران-عمده-فولاد-1405-09-11.png",
      "سهامداران-عمده-فولاد-1405-09-11-پست.png",
      "سهامداران-عمده-فولاد-1405-09-11-استوری.png",
    ]);
    expect(formats.every((format) => format.disabledReason === undefined)).toBe(true);
    // Another period is another picture.
    expect(majorShareholdersPictures(shareholdersCard(), "d30")[0].source.variant).toBe("d30");
  });

  it("offers only the whole card when there is no change to show", () => {
    const formats = majorShareholdersPictures(shareholdersCard({ changeSets: [] }), "latest");

    expect(formats.map((format) => format.disabledReason)).toEqual([
      NO_CHANGE_FOR_PICTURE,
      undefined,
      NO_CHANGE_FOR_PICTURE,
      NO_CHANGE_FOR_PICTURE,
    ]);
  });

  it("asks which picture, then draws the chosen one at its own size", async () => {
    const write = stubClipboard();
    const drawn: { width: string; height: string; poster: boolean; changes: boolean }[] = [];
    draw.mockImplementation(async (node) => {
      const element = await node;
      drawn.push({
        width: element.style.width,
        height: element.style.height,
        poster: element.querySelector("[data-testid='major-shareholders-poster-post']") !== null,
        changes: element.querySelector("[data-testid='major-shareholders-changes']") !== null,
      });
      return png;
    });
    render(
      <AnswerActions
        text="سهامداران عمدهٔ فولاد"
        imageFormats={majorShareholdersPictures(shareholdersCard(), "latest")}
      />,
    );

    const trigger = screen.getByRole("button", { name: "کپی تصویر" });
    expect(trigger).toHaveAttribute("aria-haspopup", "menu");
    await press(trigger);
    const menu = within(screen.getByRole("menu", { name: "قالب تصویر" }));
    expect(menu.getAllByRole("menuitem").map((item) => item.textContent)).toEqual([
      "فقط تغییرهاخلاصه و فهرست تغییرها",
      "کل کارتخلاصه و فهرست کامل سهامداران",
      "پست اینستاگرام۴:۵ · ۱۰۸۰ × ۱۳۵۰ · فقط تغییرها",
      "استوری اینستاگرام۹:۱۶ · ۱۰۸۰ × ۱۹۲۰ · فقط تغییرها",
    ]);

    await press(menu.getByRole("menuitem", { name: /پست اینستاگرام/ }));
    await waitFor(() =>
      expect(screen.getByRole("button", { name: "تصویر کپی شد" })).toBeInTheDocument(),
    );
    expect(drawn).toEqual([{ width: "540px", height: "675px", poster: true, changes: false }]);
    expect(write).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    expect(document.querySelector("[data-share-frame]")).toBeNull();

    // Another format is another picture, drawn again.
    await press(screen.getByRole("button", { name: "تصویر کپی شد" }));
    await press(screen.getByRole("menuitem", { name: /^فقط تغییرها/ }));
    await waitFor(() => expect(drawn).toHaveLength(2));
    expect(drawn[1]).toEqual({ width: "560px", height: "", poster: false, changes: true });
  });

  it("shows why a picture cannot be made, and closes the list with Escape", async () => {
    stubClipboard();
    render(
      <AnswerActions
        text="سهامداران عمدهٔ فولاد"
        imageFormats={majorShareholdersPictures(shareholdersCard({ changeSets: [] }), "latest")}
      />,
    );

    await press(screen.getByRole("button", { name: "کپی تصویر" }));
    const post = screen.getByRole("menuitem", { name: /پست اینستاگرام/ });
    expect(post).toBeDisabled();
    expect(post).toHaveTextContent(NO_CHANGE_FOR_PICTURE);
    expect(screen.getByRole("menuitem", { name: /کل کارت/ })).toBeEnabled();

    fireEvent.keyDown(screen.getByRole("menu"), { key: "Escape" });
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    expect(draw).not.toHaveBeenCalled();
  });

  it("keeps one picture and no list for an answer with a single picture", async () => {
    stubClipboard();
    render(
      <AnswerActions
        text="گیج P/E فجر"
        image={{ content: <p>کارت</p>, width: 800, fileName: "گیج.png" }}
      />,
    );

    const button = screen.getByRole("button", { name: "کپی تصویر" });
    expect(button).not.toHaveAttribute("aria-haspopup");
    await press(button);
    expect(screen.queryByRole("menu")).not.toBeInTheDocument();
    await waitFor(() => expect(draw).toHaveBeenCalledTimes(1));
  });
});

describe("a major shareholders answer in the chat", () => {
  const block = (extra: Partial<AssistantChatBlock>): AssistantChatBlock => ({
    message: "سهامداران عمدهٔ فولاد — پس از معاملات ۱۴۰۵/۰۹/۱۱",
    intent: "MajorShareholders",
    creditsUsed: 1,
    suggestedQuestions: [],
    suggestedActions: [],
    filters: [],
    citations: [],
    ...extra,
  });

  it("shows the card instead of its text, and the pictures follow the view on screen", async () => {
    stubClipboard();
    const drawn: string[] = [];
    draw.mockImplementation(async (node) => {
      const element = await node;
      drawn.push(element.textContent ?? "");
      return png;
    });
    render(
      <MessageList
        messages={[
          {
            id: "m1",
            role: "assistant",
            content: block({ majorShareholders: shareholdersCard({ view: "changes" }) }),
            created_at: "2026-12-03T00:00:00Z",
          },
        ]}
        loading={false}
        streaming={false}
        onSuggested={vi.fn()}
      />,
    );

    expect(screen.getByTestId("major-shareholders-card")).toBeInTheDocument();
    expect(screen.queryByText(/پس از معاملات ۱۴۰۵\/۰۹\/۱۱/)).not.toBeInTheDocument();
    expect(screen.getByRole("tab", { name: "تغییرها (۴)" })).toHaveAttribute(
      "aria-selected",
      "true",
    );

    // The reader looks at the last 30 days; the changes picture is of that period.
    await press(screen.getByRole("button", { name: "۳۰ روز" }));
    await press(screen.getByRole("button", { name: "کپی تصویر" }));
    await press(screen.getByRole("menuitem", { name: /^فقط تغییرها/ }));

    await waitFor(() => expect(drawn).toHaveLength(1));
    expect(drawn[0]).toContain("تغییر سهامداران عمده — ۳۰ روز اخیر");
    expect(drawn[0]).toContain("ساپیو | دستیار هوشمند بازار سرمایه");
  });
});
