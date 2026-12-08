import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeAll, describe, expect, it } from "vitest";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { HedgeGuideLink } from "@/components/app/hedge-guide-link";
import { HEDGE_GUIDE_PARTS, HEDGE_GUIDE_TITLE } from "@/lib/hedge-guide/content";
import { HedgeGuidePage } from "@/routes/hedge-guide";

// Feature 188 change hedge-guide: the public page (AC-1) and the link from the answer card and the form (AC-3).

beforeAll(() => {
  // jsdom has no scrolling; the router scrolls to the hash.
  Element.prototype.scrollIntoView ??= () => {};
});

function renderAt(path: string, home = <HedgeGuideLink anchor="answer" />) {
  const rootRoute = createRootRoute({ component: () => <Outlet /> });
  const routes = [
    createRoute({ getParentRoute: () => rootRoute, path: "/", component: () => home }),
    createRoute({
      getParentRoute: () => rootRoute,
      path: "/hedge-guide",
      component: HedgeGuidePage,
    }),
    createRoute({ getParentRoute: () => rootRoute, path: "/options-guide", component: () => null }),
  ];
  const router = createRouter({
    routeTree: rootRoute.addChildren(routes),
    history: createMemoryHistory({ initialEntries: [path] }),
  });
  render(<RouterProvider router={router} />);
  return router;
}

describe("hedge guide page", () => {
  it("shows the four sections with their anchors and every part of the answer", async () => {
    renderAt("/hedge-guide#answer");
    expect(await screen.findByRole("heading", { level: 1, name: HEDGE_GUIDE_TITLE })).toBeTruthy();
    for (const [id, title] of [
      ["what", "پوشش ریسک چیست"],
      ["ask", "چطور بپرسید"],
      ["answer", "بخش‌های پاسخ"],
      ["faq", "پرسش‌های رایج"],
    ]) {
      const section = document.getElementById(id);
      expect(section?.tagName).toBe("SECTION");
      expect(within(section!).getByRole("heading", { level: 2 }).textContent).toBe(title);
    }
    const parts = screen.getByTestId("hedge-guide-parts");
    expect(parts.querySelectorAll("dt")).toHaveLength(HEDGE_GUIDE_PARTS.length);
    const concept = within(document.getElementById("what")!).getByRole("link");
    expect(concept.getAttribute("href")).toBe("/options-guide#protective-put");
    const index = screen.getByTestId("hedge-guide-index");
    expect(
      within(index)
        .getAllByRole("link")
        .map((a) => a.getAttribute("href")),
    ).toEqual(["#what", "#ask", "#answer", "#faq"]);
  });

  it("opens from the answer link at «بخش‌های پاسخ», in the same tab", async () => {
    const router = renderAt("/");
    const link = await screen.findByTestId("hedge-guide-link");
    expect(link.getAttribute("href")).toBe("/hedge-guide#answer");
    expect(link.textContent).toBe(HEDGE_GUIDE_TITLE);
    fireEvent.click(link);
    await waitFor(() => expect(router.state.location.pathname).toBe("/hedge-guide"));
    expect(router.state.location.hash).toBe("answer");
  });

  it("is left out of answer pictures", () => {
    render(
      <AnswerPictureContext.Provider value={true}>
        <HedgeGuideLink anchor="answer" />
      </AnswerPictureContext.Provider>,
    );
    expect(screen.queryByTestId("hedge-guide-link")).toBeNull();
  });
});
