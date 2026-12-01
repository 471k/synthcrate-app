import { describe, it, expect } from "vitest";
import { MAX_SOURCE_BYTES, ProfileImageRejected, centerCrop, prepareProfileImage } from "../prepareProfileImage";

// D16 P4. jsdom has no canvas or createImageBitmap, so this covers what runs before them (the type and size guards)
// and the crop arithmetic; the drawing itself is exercised by the browser (Playwright mocks the upload around it).
describe("prepareProfileImage", () => {
  it.each(["image/gif", "image/svg+xml", "image/heic", ""])("refuses a %s file before reading it", async (type) => {
    const file = new File([new Uint8Array([1])], "x", { type });
    await expect(prepareProfileImage(file, "photo")).rejects.toThrow(new ProfileImageRejected("Choose a JPEG, PNG or WebP image."));
  });

  it("refuses a file over 20 MB before reading it", async () => {
    const file = new File([new Uint8Array(MAX_SOURCE_BYTES + 1)], "big.jpg", { type: "image/jpeg" });
    await expect(prepareProfileImage(file, "header")).rejects.toThrow("That image is larger than 20 MB. Choose a smaller one.");
  });
});

describe("centerCrop", () => {
  it("crops a landscape source to a centered square", () => {
    expect(centerCrop(1200, 800, 1)).toEqual({ x: 200, y: 0, width: 800, height: 800 });
  });

  it("crops a portrait source to a centered square", () => {
    expect(centerCrop(800, 1200, 1)).toEqual({ x: 0, y: 200, width: 800, height: 800 });
  });

  it("crops a 3:2 photo to a centered 4:1 strip", () => {
    expect(centerCrop(3000, 2000, 4)).toEqual({ x: 0, y: 625, width: 3000, height: 750 });
  });

  it("crops a very wide source to 4:1 from the middle", () => {
    expect(centerCrop(5000, 1000, 4)).toEqual({ x: 500, y: 0, width: 4000, height: 1000 });
  });
});
