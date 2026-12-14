import { QueryClient, QueryClientProvider, useQuery } from "@tanstack/react-query";
import {
  createMemoryHistory,
  createRootRoute,
  createRouter,
  RouterProvider,
} from "@tanstack/react-router";
import { act, render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { AuthSync } from "@/components/app/auth-sync";

// The guide stayed on «در حال دریافت راهنما…» when the session changed (token refresh in a new tab) while the guide
// was still loading: `queryClient.clear()` cancelled the fetch silently and the page never got its answer.

function deferred<T>() {
  let resolve!: (value: T) => void;
  const promise = new Promise<T>((r) => (resolve = r));
  return { promise, resolve };
}

function renderWithAuthSync(queryFn: () => Promise<string>, client: QueryClient) {
  function Page() {
    const query = useQuery({ queryKey: ["guide"], queryFn, retry: false });
    return <p>{query.data ?? "loading"}</p>;
  }
  const router = createRouter({
    routeTree: createRootRoute({
      component: () => (
        <>
          <AuthSync />
          <Page />
        </>
      ),
    }),
    history: createMemoryHistory({ initialEntries: ["/"] }),
  });
  render(
    <QueryClientProvider client={client}>
      <RouterProvider router={router} />
    </QueryClientProvider>,
  );
}

const authChanged = () => window.dispatchEvent(new Event("financial-copilot-auth-changed"));
const sameIdentityRefresh = () =>
  window.dispatchEvent(
    new CustomEvent("financial-copilot-auth-changed", { detail: { identityChanged: false } }),
  );

describe("AuthSync", () => {
  it("a page loading while the session changes still gets its data", async () => {
    const first = deferred<string>();
    const second = deferred<string>();
    const answers = [first, second];
    let calls = 0;
    const client = new QueryClient();
    renderWithAuthSync(() => answers[calls++].promise, client);
    await screen.findByText("loading");

    act(authChanged);
    await act(async () => {
      first.resolve("first");
      second.resolve("guide");
    });

    expect(await screen.findByText(/first|guide/)).toBeTruthy();
  });

  it("drops the previous session's cached results", async () => {
    const client = new QueryClient();
    client.setQueryData(["other-user-data"], "secret");
    renderWithAuthSync(async () => "guide", client);
    await screen.findByText("guide");

    act(authChanged);

    expect(client.getQueryData(["other-user-data"])).toBeUndefined();
  });

  // BUG-150: the silent refresh before each 15-minute token expires put every section back into loading.
  it("a token refresh for the same identity keeps the page's data and does not refetch", async () => {
    const client = new QueryClient();
    client.setQueryData(["same-user-data"], "kept");
    let calls = 0;
    renderWithAuthSync(async () => {
      calls += 1;
      return "guide";
    }, client);
    await screen.findByText("guide");

    act(sameIdentityRefresh);

    expect(client.getQueryData(["same-user-data"])).toBe("kept");
    expect(client.getQueryData(["guide"])).toBe("guide");
    expect(calls).toBe(1);
  });
});
