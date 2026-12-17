import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { CustomerTopUpRows } from "../customer-credit-top-ups";
import { topUpStatusLabel } from "../customer-credit-top-ups-format";

// Change customer-credit-top-ups: purchased top-ups on the admin user credit card.

const dateLabel = (value: string | null) => value ?? "-";

describe("customer credit top-ups", () => {
  it("labels top-up statuses in Persian and keeps unknown ones", () => {
    expect(topUpStatusLabel("Active")).toBe("فعال");
    expect(topUpStatusLabel("UsedUp")).toBe("تمام‌شده");
    expect(topUpStatusLabel("Expired")).toBe("منقضی");
    expect(topUpStatusLabel("Forfeited")).toBe("سوخته");
    expect(topUpStatusLabel("Other")).toBe("Other");
  });

  it("shows one line per top-up with remaining, invoice and status", () => {
    render(
      <CustomerTopUpRows
        dateLabel={dateLabel}
        topUps={[
          {
            id: "a",
            grantedCredits: 500,
            remainingCredits: 397,
            purchasedAtUtc: "2026-12-17",
            expiresAtUtc: "2027-03-12",
            invoiceId: "TA-1",
            status: "Active",
          },
          {
            id: "b",
            grantedCredits: 100,
            remainingCredits: 0,
            purchasedAtUtc: "2026-11-01",
            expiresAtUtc: "2026-12-01",
            invoiceId: null,
            status: "Expired",
          },
        ]}
      />,
    );
    const first = screen.getByText(/۳۹۷ از/);
    expect(first.textContent).toContain("۵۰۰");
    expect(first.textContent).toContain("فاکتور TA-1");
    expect(first.textContent).toContain("فعال");
    const second = screen.getByText(/۰ از/);
    expect(second.textContent).not.toContain("فاکتور");
    expect(second.textContent).toContain("منقضی");
  });

  it("renders nothing without top-ups", () => {
    const { container } = render(<CustomerTopUpRows dateLabel={dateLabel} topUps={[]} />);
    expect(container.textContent).toBe("");
  });
});
