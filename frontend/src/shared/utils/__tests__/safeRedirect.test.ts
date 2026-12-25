import { describe, expect, it } from "vitest";
import { safeRedirect } from "../safeRedirect";

describe("safeRedirect", () => {
  it.each(["/discover", "/artist/maria-silva?tab=releases#top", "/"])("keeps a path on this site: %s", (path) => {
    expect(safeRedirect(path)).toBe(path);
  });

  it.each([null, "", "discover", "https://evil.example", "//evil.example", "/\\evil.example", "/\t/evil.example", "/\n/evil.example", "//", "javascript:alert(1)"])(
    "drops everything else: %s",
    (value) => { expect(safeRedirect(value)).toBe(""); },
  );
});
