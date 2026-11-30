import { describe, it, expect, beforeAll, afterAll, afterEach, vi } from "vitest";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

/**
 * msw 3 renamed `onUnhandledRequest` to `onUnhandledFrame` and reads only the new key, defaulting it to "warn".
 * Every test file sets `onUnhandledFrame: "error"`; this proves that value still makes an unmocked request fail
 * (msw 3 migration, 2026-11-30), so a typo or a missed rename can't quietly turn failures into warnings.
 */
const server = setupServer(http.get("http://localhost/api/v1/mocked", () => HttpResponse.json({ ok: true })));

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
afterEach(() => { server.resetHandlers(); vi.restoreAllMocks(); });
afterAll(() => server.close());

describe("msw 3 onUnhandledFrame: \"error\"", () => {
  it("lets a mocked request through", async () => {
    const res = await fetch("http://localhost/api/v1/mocked");
    expect(await res.json()).toEqual({ ok: true });
  });

  it("rejects an unmocked request and reports it as an error", async () => {
    const consoleError = vi.spyOn(console, "error").mockImplementation(() => {});
    await expect(fetch("http://localhost/api/v1/not-mocked")).rejects.toThrow();
    expect(consoleError).toHaveBeenCalled();
    expect(String(consoleError.mock.calls[0]?.[0])).toMatch(/not-mocked/);
  });
});
