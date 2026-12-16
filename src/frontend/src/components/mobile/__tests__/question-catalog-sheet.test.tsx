import { useState, type ReactNode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { beforeAll, describe, expect, it, vi } from "vitest";
import {
  FUNDS_EXPERIMENTAL_NOTE,
  catalogFixture,
} from "@/lib/chat/__tests__/question-catalog-fixture";
import type { QuestionCatalog } from "@/lib/chat/question-catalog";

// Server functions are plain async functions here; useServerFn just returns them.
vi.mock("@tanstack/react-start", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@tanstack/react-start")>()),
  useServerFn: (fn: unknown) => fn,
}));
vi.mock("@/lib/metadata.functions", () => ({ searchSymbolMetadata: vi.fn() }));
// The vaul drawer is not what these tests are about; render the sheet's title and content in place while it is open.
vi.mock("@/components/mobile/bottom-sheet", () => ({
  BottomSheet: ({
    open,
    title,
    description,
    children,
  }: {
    open: boolean;
    title: string;
    description?: string;
    children: ReactNode;
  }) =>
    open ? (
      <div role="dialog" aria-label={title}>
        {description && <p data-testid="sheet-description">{description}</p>}
        {children}
      </div>
    ) : null,
}));

const { QuestionCatalogSheet } = await import("../question-catalog-sheet");
const { MobileComposer } = await import("../mobile-composer");
const { QuestionHeadline } = await import("../question-headline");
const { useComposerSeed } = await import("@/lib/chat/use-composer-seed");

const TITLE = "پرسش‌هایی که الان پاسخ می‌دهم";

beforeAll(() => {
  // cmdk measures its list and scrolls the highlighted row into view; jsdom has neither.
  globalThis.ResizeObserver ??= class {
    observe() {}
    unobserve() {}
    disconnect() {}
  };
  Element.prototype.scrollIntoView ??= () => {};
});

function renderSheet(
  props: {
    catalog?: QuestionCatalog;
    failed?: boolean;
    disabled?: boolean;
    watchlistSymbols?: string[];
  } = { catalog: catalogFixture },
) {
  const onAsk = vi.fn();
  const onPrefill = vi.fn();
  const onRetry = vi.fn();
  const onOpenChange = vi.fn();
  const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
  function Host() {
    const [open, setOpen] = useState(true);
    return (
      <QueryClientProvider client={client}>
        <QuestionCatalogSheet
          open={open}
          onOpenChange={(next) => {
            onOpenChange(next);
            setOpen(next);
          }}
          catalog={props.catalog}
          failed={props.failed ?? false}
          onRetry={onRetry}
          watchlistSymbols={props.watchlistSymbols ?? []}
          disabled={props.disabled ?? false}
          onAsk={onAsk}
          onPrefill={onPrefill}
        />
      </QueryClientProvider>
    );
  }
  render(<Host />);
  return { onAsk, onPrefill, onRetry, onOpenChange };
}

const rows = () =>
  screen
    .queryAllByTestId("question-topic")
    .flatMap((topic) => within(topic).getAllByRole("button"));

// Feature 183, AC-13 and AC-14.
describe("the catalog sheet on the phone", () => {
  it("lists every topic as a section of rows, with chips that jump to a topic", () => {
    renderSheet();

    expect(screen.getByRole("dialog", { name: TITLE })).toBeInTheDocument();
    expect(screen.getByTestId("sheet-description")).toHaveTextContent(
      "۷ پرسش در ۴ موضوع، ۲ پرسش تازه در ۱۴ روز اخیر",
    );
    expect(
      within(screen.getByRole("navigation", { name: "پرش به موضوع" }))
        .getAllByRole("button")
        .map((chip) => chip.textContent),
    ).toEqual(["صندوق‌هاتازهآزمایشی", "ارزش‌گذاری", "تولید و فروش", "اختیار معامله"]);
    expect(screen.getAllByTestId("question-topic")).toHaveLength(4);
    expect(rows()).toHaveLength(7);
    // 56 px rows: the phone's minimum for a list row.
    expect(rows().every((row) => row.className.includes("min-h-14"))).toBe(true);
  });

  // Change funds-experimental-mark.
  it("marks only the experimental topic «آزمایشی», with the reason under its title", () => {
    renderSheet();

    const [funds, ...others] = screen.getAllByTestId("question-topic");
    expect(within(funds).getByTestId("topic-experimental-mark")).toHaveTextContent("آزمایشی");
    expect(within(funds).getByText(FUNDS_EXPERIMENTAL_NOTE)).toBeInTheDocument();
    others.forEach((topic) =>
      expect(within(topic).queryByTestId("topic-experimental-mark")).toBeNull(),
    );
  });

  // Change hedge-beta-launch: the jump chips carry the same marks as the desktop topic chips.
  it("marks a new or experimental topic on its jump chip too", () => {
    renderSheet();

    const [funds, ...others] = screen.getAllByTestId("question-topic-chip");
    expect(within(funds).getByTestId("question-new-mark")).toHaveTextContent("تازه");
    expect(within(funds).getByTestId("topic-experimental-mark")).toHaveTextContent("آزمایشی");
    others.forEach((chip) => {
      expect(within(chip).queryByTestId("question-new-mark")).toBeNull();
      expect(within(chip).queryByTestId("topic-experimental-mark")).toBeNull();
    });
  });

  it("sends a question without a slot and closes", () => {
    const { onAsk, onOpenChange } = renderSheet();

    fireEvent.click(screen.getByRole("button", { name: /رتبه‌بندی گزارش‌های ماهانه/ }));

    expect(onAsk).toHaveBeenCalledWith("رتبه‌بندی گزارش‌های ماهانه را نشان بده");
    expect(onOpenChange).toHaveBeenLastCalledWith(false);
    expect(screen.queryByRole("dialog")).not.toBeInTheDocument();
  });

  it("opens the symbol picker in the same sheet, can go back, and sends the question for the picked symbol", () => {
    const { onAsk, onOpenChange } = renderSheet({
      catalog: catalogFixture,
      watchlistSymbols: ["شگل"],
    });

    fireEvent.click(screen.getByRole("button", { name: /روند فروش ماهانه نماد/ }));
    expect(screen.getByRole("dialog", { name: "روند فروش ماهانه نماد" })).toBeInTheDocument();
    expect(onAsk).not.toHaveBeenCalled();

    fireEvent.click(screen.getByRole("button", { name: "بازگشت به فهرست" }));
    expect(screen.getByRole("dialog", { name: TITLE })).toBeInTheDocument();
    expect(rows()).toHaveLength(7);

    fireEvent.click(screen.getByRole("button", { name: /روند فروش ماهانه نماد/ }));
    fireEvent.click(screen.getByRole("option", { name: "شگل" }));

    expect(onAsk).toHaveBeenCalledWith("روند فروش ماهانه شگل را نشان بده");
    expect(onOpenChange).toHaveBeenLastCalledWith(false);
  });

  it("fills the composer for a fund or contract question and sends nothing", () => {
    const { onAsk, onPrefill, onOpenChange } = renderSheet();

    fireEvent.click(screen.getByRole("button", { name: /پرتفوی صندوق/ }));

    expect(onPrefill).toHaveBeenCalledWith({
      text: "پرتفوی اهرم",
      selectionStart: 7,
      selectionEnd: 11,
    });
    expect(onAsk).not.toHaveBeenCalled();
    expect(onOpenChange).toHaveBeenLastCalledWith(false);
  });

  it("disables the rows offline or while a question is being sent", () => {
    renderSheet({ catalog: catalogFixture, disabled: true });

    expect(rows().every((row) => (row as HTMLButtonElement).disabled)).toBe(true);
  });

  it("offers a retry when the catalog failed, and a status while it loads", () => {
    const { onRetry } = renderSheet({ failed: true });
    expect(screen.getByRole("alert")).toHaveTextContent("فهرست پرسش‌ها بارگذاری نشد.");
    fireEvent.click(screen.getByRole("button", { name: "تلاش دوباره" }));
    expect(onRetry).toHaveBeenCalledTimes(1);
  });

  it("says that the catalog is loading", () => {
    renderSheet({});
    expect(screen.getByRole("status")).toHaveTextContent("در حال بارگذاری فهرست پرسش‌ها…");
  });
});

describe("the headline block of the phone home page", () => {
  it("shows the headline, the size of the catalog and the button that opens the sheet", () => {
    const onOpen = vi.fn();
    render(<QuestionHeadline catalog={catalogFixture} onOpen={onOpen} />);

    expect(
      screen.getByRole("heading", { level: 1, name: "دربارهٔ هر سهم، صندوق یا کل بازار بپرس" }),
    ).toBeInTheDocument();
    expect(screen.getByTestId("question-catalog-summary")).toHaveTextContent(
      "۷ پرسش در ۴ موضوع۲ پرسش تازه در ۱۴ روز اخیر",
    );
    fireEvent.click(screen.getByRole("button", { name: "دیدن پرسش‌ها" }));
    expect(onOpen).toHaveBeenCalledTimes(1);
  });

  it("still opens the sheet while the catalog is loading", () => {
    const onOpen = vi.fn();
    render(<QuestionHeadline catalog={undefined} onOpen={onOpen} />);

    expect(screen.queryByTestId("question-catalog-summary")).not.toBeInTheDocument();
    fireEvent.click(screen.getByRole("button", { name: "دیدن پرسش‌ها" }));
    expect(onOpen).toHaveBeenCalledTimes(1);
  });
});

describe("the composer's «چه بپرسم؟» button", () => {
  function Harness({ onSubmit }: { onSubmit: (text: string) => void }) {
    const [draft, setDraft] = useState("");
    const [opened, setOpened] = useState(0);
    const seed = useComposerSeed(setDraft);
    return (
      <>
        <MobileComposer
          value={draft}
          onChange={setDraft}
          onSubmit={onSubmit}
          pending={false}
          online
          onOpenQuestions={() => setOpened((count) => count + 1)}
          selection={seed.selection}
        />
        <output data-testid="opened">{opened}</output>
        <button
          type="button"
          onClick={() => seed.prefill({ text: "پرتفوی اهرم", selectionStart: 7, selectionEnd: 11 })}
        >
          prefill
        </button>
      </>
    );
  }

  it("opens the catalog and is a 48 px target", () => {
    render(<Harness onSubmit={() => {}} />);

    const button = screen.getByRole("button", { name: "چه بپرسم؟" });
    expect(button.className).toContain("size-12");
    // Beside the button the placeholder is one short line.
    expect(screen.getByRole("textbox")).toHaveAttribute("placeholder", "پرسش خود را بنویسید…");
    fireEvent.click(button);
    expect(screen.getByTestId("opened")).toHaveTextContent("1");
  });

  it("is absent where the page does not ask for it", () => {
    render(
      <MobileComposer value="" onChange={() => {}} onSubmit={() => {}} pending={false} online />,
    );

    expect(screen.queryByRole("button", { name: "چه بپرسم؟" })).not.toBeInTheDocument();
  });

  it("puts a fund question into the field with its example selected, and sends what the user makes of it", () => {
    const onSubmit = vi.fn();
    render(<Harness onSubmit={onSubmit} />);

    fireEvent.click(screen.getByRole("button", { name: "prefill" }));

    const field = screen.getByRole("textbox") as HTMLTextAreaElement;
    expect(field).toHaveValue("پرتفوی اهرم");
    expect(field).toHaveFocus();
    expect(field.value.slice(field.selectionStart, field.selectionEnd)).toBe("اهرم");

    fireEvent.change(field, { target: { value: "پرتفوی موج" } });
    fireEvent.click(screen.getByRole("button", { name: "ارسال" }));
    expect(onSubmit).toHaveBeenCalledWith("پرتفوی موج");
  });
});
