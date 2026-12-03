import { describe, it, expect } from "vitest";
import { readFileSync } from "node:fs";
import { resolve } from "node:path";

// D21 P1 (CE1, CE3): app-side guards for the enforced CSP. Read as files, like the nginx guards next to this one.
const root = resolve(import.meta.dirname, "../..");
const read = (path: string) => readFileSync(resolve(root, path), "utf8");

describe("CSP app sources", () => {
  it("index.html loads no Google Identity Services script (the button loads it where it's shown, CE3)", () => {
    expect(read("index.html")).not.toContain("accounts.google.com/gsi/client");
  });

  it("main.tsx makes Zod jitless before anything else runs (CE1)", () => {
    const firstImport = read("src/main.tsx").split("\n").find((line) => line.startsWith("import "));
    expect(firstImport).toBe('import "./app/zodConfig";');
    expect(read("src/app/zodConfig.ts")).toMatch(/z\.config\(\{ jitless: true \}\)/);
  });
});
