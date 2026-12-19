import { it, expect } from "vitest";
import { category, type Pattern } from "../patterns";
it("keeps preliminary and terminal states outside the confirmed count", () => {
  const group = (state: Pattern["state"]) => category({ state } as Pattern);
  expect(group("Near")).toBe("pending");
  expect(group("Forming")).toBe("pending");
  expect(group("Confirmed")).toBe("active");
  for (const s of ["Invalidated", "Expired", "Interrupted"] as const)
    expect(group(s)).toBe("history");
});
