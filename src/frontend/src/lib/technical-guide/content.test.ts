import { describe, expect, it } from "vitest";
import { TECHNICAL_GUIDE_ANCHORS, TECHNICAL_GUIDE_SECTIONS } from "@/lib/technical-guide/content";

// Feature 199 phase 1 E1: the guide's sections are the card's link targets.
describe("technical guide content", () => {
  it("has unique section ids and the sections the card links to", () => {
    expect(new Set(TECHNICAL_GUIDE_ANCHORS).size).toBe(TECHNICAL_GUIDE_ANCHORS.length);
    expect(TECHNICAL_GUIDE_ANCHORS).toEqual(
      expect.arrayContaining(["gauges", "labels", "coverage", "crossings", "pivots", "limits"]),
    );
    expect(TECHNICAL_GUIDE_SECTIONS.every((block) => block.paragraphs.length > 0)).toBe(true);
  });
});
