import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { resolve } from "node:path";
import { describe, expect, it } from "vitest";
import { HELP_CORPUS_FILE, helpCorpusText } from "../corpus";
import { PUBLIC_PAGES } from "@/lib/seo/public-pages";

const file = resolve(process.cwd(), HELP_CORPUS_FILE);

describe("help assistant corpus (Feature 194)", () => {
  it("matches the generated file the API embeds (run `npm run help-corpus` after a guide change)", () => {
    const text = helpCorpusText();
    if (process.env.HELP_CORPUS_WRITE === "1") writeFileSync(file, text, "utf8");
    expect(existsSync(file)).toBe(true);
    expect(readFileSync(file, "utf8")).toBe(text);
  });

  it("has a section for every public guide the frontend owns", () => {
    const text = helpCorpusText();
    const owned = PUBLIC_PAGES.filter((page) => page.path !== "/" && page.path !== "/guide");
    for (const page of owned) {
      expect(text).toContain(`# ${page.title}\n\nنشانی: ${page.path}\n`);
    }
  });

  it("names pages by path and carries no links", () => {
    expect(helpCorpusText()).not.toMatch(/https?:\/\/|www\./);
  });
});
