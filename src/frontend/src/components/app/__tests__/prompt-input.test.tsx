import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, describe, expect, it, vi } from "vitest";

vi.mock("@/components/app/assisted-query-dialog", () => ({ AssistedQueryDialog: () => null }));

const { PromptInput, EXAMPLE_ROTATION_MS } = await import("../prompt-input");

describe("PromptInput (Feature 213)", () => {
  afterEach(() => vi.useRealTimers());

  it("starts one line high with a visible send button that fills once there is text", () => {
    const onSubmit = vi.fn();
    render(<PromptInput variant="inline" onSubmit={onSubmit} />);
    const box = screen.getByRole("textbox", { name: "پرسش خود را بنویسید" });
    expect(box).toHaveAttribute("rows", "1");
    const send = screen.getByRole("button", { name: "ارسال" });
    expect(send).toBeDisabled();
    expect(send).toHaveAttribute("data-state", "empty");
    fireEvent.change(box, { target: { value: "روند فروش شگل" } });
    expect(send).toBeEnabled();
    expect(send).toHaveAttribute("data-state", "ready");
    fireEvent.keyDown(box, { key: "Enter" });
    expect(onSubmit).toHaveBeenCalledWith("روند فروش شگل");
  });

  it("keeps Shift+Enter for a new line", () => {
    const onSubmit = vi.fn();
    render(<PromptInput variant="inline" onSubmit={onSubmit} />);
    const box = screen.getByRole("textbox");
    fireEvent.change(box, { target: { value: "خط اول" } });
    fireEvent.keyDown(box, { key: "Enter", shiftKey: true });
    expect(onSubmit).not.toHaveBeenCalled();
  });

  it("rotates the example while empty and stops while focused", () => {
    vi.useFakeTimers();
    render(<PromptInput variant="inline" onSubmit={vi.fn()} examples={["الف", "ب"]} />);
    const box = screen.getByRole("textbox");
    expect(box).toHaveAttribute("placeholder", "مثلاً: الف");
    act(() => vi.advanceTimersByTime(EXAMPLE_ROTATION_MS));
    expect(box).toHaveAttribute("placeholder", "مثلاً: ب");
    fireEvent.focus(box);
    act(() => vi.advanceTimersByTime(EXAMPLE_ROTATION_MS * 3));
    expect(box).toHaveAttribute("placeholder", "مثلاً: ب");
  });

  it("shows the key hint and the examples note when asked", () => {
    render(
      <PromptInput
        variant="inline"
        onSubmit={vi.fn()}
        hint={{ examplesNote: "نمونه از دیده‌بان شما" }}
      />,
    );
    expect(screen.getByText("نمونه از دیده‌بان شما")).toBeInTheDocument();
    expect(screen.getByText("Shift+Enter")).toBeInTheDocument();
  });
});
