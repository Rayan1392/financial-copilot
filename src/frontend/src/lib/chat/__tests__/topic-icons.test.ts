// @vitest-environment node
import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { TOPIC_ICONS } from "@/lib/chat/topic-icons";
import { questionTopicTone } from "@/lib/chat/question-catalog";

// The server's topic list is the source of truth; reading it keeps this test from drifting when a topic is added.
const catalogContent = readFileSync(
  fileURLToPath(
    new URL(
      "../../../../../backend/FinancialCopilot.Application/AI/Orchestration/AskableQuestions/AskableQuestionCatalogContent.cs",
      import.meta.url,
    ),
  ),
  "utf8",
);
const serverTopicIds = [...catalogContent.matchAll(/new\("([a-z-]+)", "[^"]+", \d+/g)].map(
  (match) => match[1],
);

describe("question topic icons (Feature 213)", () => {
  it("reads the server topics", () => {
    expect(serverTopicIds).toContain("technical");
    expect(serverTopicIds.length).toBeGreaterThanOrEqual(8);
  });

  it.each(serverTopicIds)("topic %s has its own icon and tone", (topicId) => {
    expect(TOPIC_ICONS[topicId]).toBeDefined();
    expect(questionTopicTone(topicId)).not.toBe("neutral");
  });
});
