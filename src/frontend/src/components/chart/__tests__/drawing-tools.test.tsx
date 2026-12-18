import { act, fireEvent, render, screen } from "@testing-library/react";
import { describe, it, expect, vi } from "vitest";
import { DrawingSession } from "@/lib/chart/drawings";
import { DrawingTools } from "../drawing-tools";

vi.mock("@/lib/chart/chart.functions", () => ({
  getChartStatus: async () => ({ enabled: true, advancedDrawings: true }),
}));
const button = (name: string) => screen.getByRole("button", { name });
function place(model: DrawingSession, touch: boolean) {
  const id = model.snapshot().draft!.id;
  act(() =>
    model.complete(
      id,
      [
        { date: "2026-01-01", price: 10 },
        { date: "2026-01-02", price: 21 },
      ],
      touch,
    ),
  );
}
describe("drawing controls", () => {
  it("selects, locks, edits, deletes and restores a drawing", () => {
    const m = new DrawingSession();
    render(<DrawingTools model={m} touch={false} />);
    fireEvent.click(button("خط روند"));
    expect(screen.getByText(/ترسیم‌ها فقط/)).toBeInTheDocument();
    place(m, false);
    fireEvent.click(button("قفل"));
    fireEvent.keyDown(window, { key: "Delete" });
    expect(m.snapshot().items).toHaveLength(1);
    fireEvent.click(button("قفل"));
    fireEvent.click(button("خط‌چین"));
    expect(m.snapshot().items[0].dashed).toBe(true);
    fireEvent.keyDown(screen.getByRole("combobox"), { key: "Delete" });
    expect(m.snapshot().items).toHaveLength(1);
    fireEvent.keyDown(window, { key: "Delete" });
    expect(m.snapshot().items).toHaveLength(0);
    fireEvent.click(button("واگرد"));
    expect(m.snapshot().items).toHaveLength(1);
    fireEvent.click(button("فیبوناچی اصلاحی"));
    fireEvent.keyDown(window, { key: "Escape" });
    expect(m.snapshot().draft).toBeUndefined();
  });
  it("keeps a touch preview cancellable before committing", () => {
    const m = new DrawingSession();
    render(<DrawingTools model={m} touch />);
    for (const action of ["لغو", "پایان"]) {
      fireEvent.click(button("ابزار ترسیم"));
      fireEvent.click(button("نیم‌خط"));
      place(m, true);
      expect(m.snapshot().items).toHaveLength(0);
      fireEvent.click(button(action));
    }
    expect(m.snapshot().items).toHaveLength(1);
  });
});

it("offers explicit plain text save for pending notes", async () => {
  const m = new DrawingSession();
  render(<DrawingTools model={m} touch={false} />);
  fireEvent.click(await screen.findByRole("button", { name: "یادداشت" }));
  act(() => m.complete(m.snapshot().draft!.id, [{ date: "2026-01-01", price: 10 }], true));
  const box = screen.getByRole("textbox");
  fireEvent.change(box, { target: { value: "متن <b>" } });
  fireEvent.keyDown(box, { key: "Delete" });
  fireEvent.click(button("ثبت یادداشت"));
  expect(m.snapshot().items[0].text).toBe("متن <b>");
});
