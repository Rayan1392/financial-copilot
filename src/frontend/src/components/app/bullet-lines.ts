const BULLET_LINE = /^\s*•/;
const FENCE_LINE = /^\s*(```|~~~)/;
const TABLE_LINE = /^\s*\|/;

/**
 * BUG-168: composers write one «• …» item per line, but in Markdown a single line break is a space, so the items ran
 * together in one sentence on the web. A line break before a «•» line, and right after one, becomes a hard break.
 * Code fences, table rows, blank lines and every other line break are left as they are.
 */
export function breakBulletLines(content: string): string {
  const lines = content.split("\n");
  let inFence = false;
  return lines
    .map((line, index) => {
      if (FENCE_LINE.test(line)) {
        inFence = !inFence;
        return line;
      }
      const next = lines[index + 1];
      if (inFence || next === undefined || !line.trim() || !next.trim()) return line;
      if (TABLE_LINE.test(line) || TABLE_LINE.test(next) || FENCE_LINE.test(next)) return line;
      if (!BULLET_LINE.test(line) && !BULLET_LINE.test(next)) return line;
      return line.replace(/\s+$/, "") + "  ";
    })
    .join("\n");
}
