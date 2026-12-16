import { useState } from "react";
import { describe, expect, it, vi } from "vitest";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { NewChatHome } from "../new-chat-home";
import { ComposerFinePrint, PromptInput } from "../prompt-input";
import {
  FUNDS_EXPERIMENTAL_NOTE,
  catalogFixture,
  fundHolders,
  ranking,
} from "@/lib/chat/__tests__/question-catalog-fixture";
import type { QuestionCatalog } from "@/lib/chat/question-catalog";

const HEADLINE = "دربارهٔ هر سهم، صندوق یا کل بازار بپرس";
const OPEN_CATALOG = "همهٔ پرسش‌ها";
const TITLE = "پرسش‌هایی که الان پاسخ می‌دهم";

function Composer() {
  const [value, setValue] = useState("");
  return (
    <textarea
      aria-label="پرسش شما"
      value={value}
      onChange={(event) => setValue(event.target.value)}
    />
  );
}

function renderHome(
  props: { catalog?: QuestionCatalog; failed?: boolean; disabled?: boolean } = {
    catalog: catalogFixture,
  },
) {
  const onSelect = vi.fn();
  const onRetry = vi.fn();
  render(
    <NewChatHome
      catalog={props.catalog}
      failed={props.failed ?? false}
      onRetry={onRetry}
      disabled={props.disabled ?? false}
      onSelect={onSelect}
      composer={<Composer />}
    />,
  );
  return { onSelect, onRetry };
}

// Feature 213: the headline is text; «همهٔ پرسش‌ها» under it opens the catalog.
const headline = () => screen.getByRole("button", { name: OPEN_CATALOG });
const rows = () =>
  screen
    .queryAllByTestId("question-topic")
    .flatMap((topic) => within(topic).getAllByRole("button"));

// Feature 183, AC-08 to AC-11.
describe("the empty new-chat page", () => {
  it("shows the headline, the size of the catalog, the composer and one chip per topic", () => {
    renderHome();

    expect(screen.getByRole("heading", { level: 1, name: HEADLINE })).toBeInTheDocument();
    expect(headline()).toHaveAttribute("aria-expanded", "false");
    expect(screen.getByTestId("question-catalog-summary")).toHaveTextContent(
      "۷ پرسش در ۴ موضوع۲ پرسش تازه در ۱۴ روز اخیر",
    );
    expect(screen.getByRole("textbox", { name: "پرسش شما" })).toBeInTheDocument();
    const chips = within(screen.getByRole("navigation", { name: "موضوع‌ها" })).getAllByRole(
      "button",
    );
    expect(chips.map((chip) => chip.textContent)).toEqual([
      "صندوق‌هاتازهآزمایشی",
      "ارزش‌گذاری",
      "تولید و فروش",
      "اختیار معامله",
    ]);
    // Closed: no question row, and nothing of the old card grid.
    expect(rows()).toHaveLength(0);
    expect(screen.queryByTestId("starter-card-grid")).not.toBeInTheDocument();
  });

  it("opens the catalog in place from the headline and moves the focus to its title", () => {
    renderHome();

    fireEvent.click(headline());

    const title = screen.getByRole("heading", { level: 1, name: TITLE });
    expect(title).toHaveFocus();
    expect(screen.getByRole("button", { name: "بستن" })).toHaveAttribute("aria-expanded", "true");
    expect(screen.getAllByTestId("question-topic")).toHaveLength(4);
    expect(rows()).toHaveLength(7);
    expect(screen.getByRole("navigation", { name: "پرش به موضوع" })).toBeInTheDocument();
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  // Change capability-questions: «همهٔ پرسش‌ها» under a help answer opens the catalog on this page.
  it("opens the catalog when asked from a help answer", () => {
    const props = {
      catalog: catalogFixture,
      failed: false,
      onRetry: vi.fn(),
      disabled: false,
      onSelect: vi.fn(),
      composer: <Composer />,
    };
    const { rerender } = render(<NewChatHome {...props} openRequest={0} />);
    expect(rows()).toHaveLength(0);

    rerender(<NewChatHome {...props} openRequest={1} />);

    expect(screen.getByRole("heading", { level: 1, name: TITLE })).toHaveFocus();
    expect(rows()).toHaveLength(7);
  });

  // Change funds-experimental-mark.
  it("marks an experimental topic «آزمایشی» on its chip and its section, with the reason under the title", () => {
    renderHome();

    const fundsChip = screen.getByRole("button", { name: /صندوق‌ها/ });
    expect(within(fundsChip).getByTestId("topic-experimental-mark")).toHaveTextContent("آزمایشی");
    // «تازه» stays on the chip: the two marks do not replace each other.
    expect(fundsChip).toHaveTextContent("تازه");
    expect(screen.getAllByTestId("topic-experimental-mark")).toHaveLength(1);

    fireEvent.click(headline());

    const sections = screen.getAllByTestId("question-topic");
    const funds = sections.find((section) => within(section).queryByText(FUNDS_EXPERIMENTAL_NOTE));
    expect(funds).toBeDefined();
    expect(within(funds!).getByTestId("topic-experimental-mark")).toHaveTextContent("آزمایشی");
    expect(screen.getAllByTestId("topic-experimental-mark")).toHaveLength(1);
  });

  it("opens on the chosen topic from a chip", () => {
    renderHome();

    fireEvent.click(screen.getByRole("button", { name: "تولید و فروش" }));

    expect(screen.getByRole("heading", { level: 2, name: "تولید و فروش" })).toHaveFocus();
  });

  it("closes with «بستن» and with Escape, and returns the focus to the headline", () => {
    renderHome();

    fireEvent.click(headline());
    fireEvent.click(screen.getByRole("button", { name: "بستن" }));
    expect(rows()).toHaveLength(0);
    expect(headline()).toHaveFocus();

    fireEvent.click(headline());
    fireEvent.keyDown(screen.getByRole("heading", { level: 1, name: TITLE }), { key: "Escape" });
    expect(rows()).toHaveLength(0);
    expect(headline()).toHaveFocus();
  });

  it("keeps the catalog open on Escape inside the composer, and keeps the typed text", () => {
    renderHome();
    const composer = screen.getByRole("textbox", { name: "پرسش شما" });

    fireEvent.change(composer, { target: { value: "فولاد" } });
    fireEvent.click(headline());
    fireEvent.keyDown(screen.getByRole("textbox", { name: "پرسش شما" }), { key: "Escape" });

    expect(rows()).toHaveLength(7);
    expect(screen.getByRole("textbox", { name: "پرسش شما" })).toHaveValue("فولاد");
  });

  it("draws the slot, the detail, «نمونه» and «تازه» as text", () => {
    renderHome();
    fireEvent.click(headline());
    const [funds, valuation, sales] = screen.getAllByTestId("question-topic");

    // The whole topic is new, so the mark sits on the topic, not on each row.
    expect(within(funds).getAllByTestId("question-new-mark")).toHaveLength(1);
    expect(
      within(funds)
        .getAllByTestId("question-slot")
        .map((slot) => slot.textContent),
    ).toEqual(["نماد", "صندوق"]);
    expect(within(valuation).getByTestId("question-detail")).toHaveTextContent(
      "P/E · P/S · قیمت تعادلی",
    );
    expect(within(sales).getAllByTestId("question-example-mark")).toHaveLength(1);
    expect(within(sales).queryByTestId("question-new-mark")).not.toBeInTheDocument();
  });

  it("hands the selected question to the page and marks the rows that open the symbol picker", () => {
    const { onSelect } = renderHome();
    fireEvent.click(headline());

    const symbolRow = screen.getByRole("button", { name: /کدام صندوق‌ها نماد دارند؟/ });
    const directRow = screen.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ });
    expect(symbolRow).toHaveAttribute("aria-haspopup", "dialog");
    expect(directRow).not.toHaveAttribute("aria-haspopup");

    fireEvent.click(symbolRow);
    fireEvent.click(directRow);

    expect(onSelect.mock.calls.map(([question]) => question)).toEqual([fundHolders, ranking]);
  });

  it("disables rows and chips while a question is being sent", () => {
    renderHome({ catalog: catalogFixture, disabled: true });

    expect(screen.getByRole("button", { name: "ارزش‌گذاری" })).toBeDisabled();
    fireEvent.click(headline());
    expect(rows().every((row) => (row as HTMLButtonElement).disabled)).toBe(true);
  });

  it("shows only the headline and the composer while the catalog is loading", () => {
    renderHome({});

    expect(headline()).toBeInTheDocument();
    expect(screen.getByRole("textbox", { name: "پرسش شما" })).toBeInTheDocument();
    expect(screen.queryByTestId("question-catalog-summary")).not.toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "موضوع‌ها" })).not.toBeInTheDocument();

    fireEvent.click(headline());
    expect(screen.getByRole("status")).toHaveTextContent("در حال بارگذاری فهرست پرسش‌ها…");
  });

  it("offers a retry when the catalog failed, and leaves the composer usable", () => {
    const { onRetry } = renderHome({ failed: true });

    fireEvent.click(headline());

    expect(screen.getByRole("alert")).toHaveTextContent("فهرست پرسش‌ها بارگذاری نشد.");
    fireEvent.click(screen.getByRole("button", { name: "تلاش دوباره" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
    expect(screen.getByRole("textbox", { name: "پرسش شما" })).toBeEnabled();
  });
});

describe("the composer of the empty page", () => {
  it("selects the example of a seeded question, so typing replaces it", () => {
    render(
      <PromptInput
        variant="inline"
        initialValue="پرتفوی اهرم"
        initialSelection={{ start: 7, end: 11 }}
        onSubmit={() => {}}
      />,
    );

    const field = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(field).toHaveFocus();
    expect(field.value.slice(field.selectionStart, field.selectionEnd)).toBe("اهرم");
  });

  it("places the caret at the end of a seed without a selection", () => {
    render(<PromptInput initialValue="روند فروش فولاد" onSubmit={() => {}} />);

    const field = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(field.selectionStart).toBe("روند فروش فولاد".length);
    expect(field.selectionEnd).toBe("روند فروش فولاد".length);
  });

  it("leaves the fine print to the page in the inline variant", () => {
    const { unmount } = render(<PromptInput variant="inline" onSubmit={() => {}} />);
    expect(screen.queryByText(/توصیه سرمایه‌گذاری نیستند/)).not.toBeInTheDocument();
    unmount();

    render(<ComposerFinePrint />);
    expect(screen.getByText(/توصیه سرمایه‌گذاری نیستند/)).toBeInTheDocument();
  });

  it("sends the typed question from the inline composer", () => {
    const onSubmit = vi.fn();
    render(<PromptInput variant="inline" onSubmit={onSubmit} />);

    fireEvent.change(screen.getByRole("textbox"), {
      target: { value: " کدام صندوق‌ها فولاد دارند؟ " },
    });
    fireEvent.click(screen.getByRole("button", { name: "ارسال" }));

    expect(onSubmit).toHaveBeenCalledWith("کدام صندوق‌ها فولاد دارند؟");
  });
});
