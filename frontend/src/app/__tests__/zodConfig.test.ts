import { describe, it, expect, vi } from "vitest";
import { z } from "zod";
import "../zodConfig";

// CE1 (D21): with the config applied, parsing never calls Function() (the eval probe the enforced CSP would refuse).
describe("zodConfig", () => {
  it("turns on jitless mode", () => {
    expect(z.config().jitless).toBe(true);
  });

  it("parses an object schema without calling Function()", () => {
    const spy = vi.spyOn(globalThis, "Function");
    expect(z.object({ a: z.string(), b: z.number() }).parse({ a: "x", b: 1 })).toEqual({ a: "x", b: 1 });
    expect(spy).not.toHaveBeenCalled();
    spy.mockRestore();
  });
});
