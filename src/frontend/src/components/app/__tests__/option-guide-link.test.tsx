import {
  createMemoryHistory,
  createRootRoute,
  createRoute,
  createRouter,
  Outlet,
  RouterProvider,
} from "@tanstack/react-router";
import { fireEvent, render, screen, within } from "@testing-library/react";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { AnswerDensityContext } from "@/components/app/answer-density";
import { AnswerPictureContext } from "@/components/app/answer-picture";
import { OptionGuideLink } from "../option-guide-link";
import { OptionScenarioCard } from "../option-scenario-card";
import { OptionScreenCard } from "../option-screen-card";
import { scenario, scenarioV3 } from "./option-scenario-fixture";
import { screenAnalysis } from "./option-screen-fixture";

// Feature 173: the guide link at the end of the scenario and screen cards (the comparison, contract and volatility cards
// are covered in their own test files), its workspace, its absence in answer pictures, and in-app navigation.

class ResizeObserverStub {
  observe() {}
  unobserve() {}
  disconnect() {}
}

beforeAll(() => {
  vi.stubGlobal("ResizeObserver", ResizeObserverStub);
});

const footerLinkOf = (card: HTMLElement) => {
  const link = within(card).getByTestId("option-guide-link");
  expect(link.textContent).toBe("راهنما و آموزش اختیار معامله");
  expect(link.closest("footer")?.lastElementChild?.contains(link)).toBe(true);
  return link.getAttribute("href");
};

// The scenario and screen cards are large; the screen card's own tests use the same budget.
describe("options guide link in the cards", { timeout: 30_000 }, () => {
  it.each([
    ["version 2", scenario()],
    ["version 3", scenarioV3()],
  ])("ends the scenario card footer (%s) with a link to the scenarios section", (_, data) => {
    render(<OptionScenarioCard data={data} />);
    expect(footerLinkOf(screen.getByTestId("option-scenario-card"))).toBe(
      "/options-guide?source=desktop#scenarios",
    );
  });

  it("ends the screen card footer with a link to the screening section, in the phone workspace", () => {
    render(
      <AnswerDensityContext.Provider value="compact">
        <OptionScreenCard data={screenAnalysis()} />
      </AnswerDensityContext.Provider>,
    );
    const link = within(screen.getByTestId("option-screen-card")).getByTestId("option-guide-link");
    expect(link.getAttribute("href")).toBe("/options-guide?source=mobile#screening");
    expect(link.className).toContain("min-h-11");
  });

  it("is left out of answer pictures", () => {
    render(
      <AnswerPictureContext.Provider value={true}>
        <OptionGuideLink kind="volatility" />
      </AnswerPictureContext.Provider>,
    );
    expect(screen.queryByTestId("option-guide-link")).toBeNull();
  });
});

describe("options guide link navigation", () => {
  function renderInApp() {
    const rootRoute = createRootRoute({ component: () => <Outlet /> });
    const chat = createRoute({
      getParentRoute: () => rootRoute,
      path: "/chat",
      component: () => <OptionGuideLink kind="contractAnalysis" />,
    });
    const guide = createRoute({
      getParentRoute: () => rootRoute,
      path: "/options-guide",
      validateSearch: (search: Record<string, unknown>) => ({ source: search.source as string }),
      component: () => <h1>guide</h1>,
    });
    const router = createRouter({
      routeTree: rootRoute.addChildren([chat, guide]),
      history: createMemoryHistory({ initialEntries: ["/chat"] }),
    });
    render(<RouterProvider router={router} />);
    return router;
  }

  it("opens the matching section in the same tab and keeps the chat in history", async () => {
    const router = renderInApp();
    fireEvent.click(await screen.findByTestId("option-guide-link"));
    await screen.findByRole("heading", { name: "guide" });

    expect(router.state.location.pathname).toBe("/options-guide");
    expect(router.state.location.hash).toBe("black-scholes");
    expect(router.state.location.search).toEqual({ source: "desktop" });
    expect(router.history.canGoBack()).toBe(true);
  });

  it("leaves a modified click to the browser", async () => {
    const router = renderInApp();
    const link = await screen.findByTestId("option-guide-link");
    fireEvent.click(link, { ctrlKey: true });
    expect(router.state.location.pathname).toBe("/chat");
  });
});
