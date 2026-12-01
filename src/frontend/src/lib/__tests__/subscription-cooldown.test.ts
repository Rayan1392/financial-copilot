import { describe, expect, it } from "vitest";
import {
  formatSubscriptionCooldownDeniedMessage,
  isSubscriptionCooldownMessage,
} from "../subscription-cooldown";

describe("subscription cooldown denial message", () => {
  it("formats the authoritative UTC instant as Jalali date and Tehran time", () => {
    const message = formatSubscriptionCooldownDeniedMessage("2026-12-12T09:00:00Z", 25);

    expect(message).toBe(
      "اشتراک شما به پایان رسیده است و در حال حاضر نمی‌توانید پرسشی ارسال کنید. برای خرید اشتراک یا تهیه اعتبار اضافه، طرح‌ها را ببینید.",
    );
    expect(isSubscriptionCooldownMessage(message)).toBe(true);
  });

  it("provides purchase guidance when Billing has no authoritative cooldown", () => {
    const message = formatSubscriptionCooldownDeniedMessage(null, 25);

    expect(message).toContain("اشتراک شما به پایان رسیده است");
    expect(message).toContain("برای خرید اشتراک یا تهیه اعتبار اضافه");
    expect(message).not.toMatch(/https?:|\[/);
    expect(message).not.toContain("طرح رایگان");
    expect(message).not.toContain("در تاریخ");
  });
});
