import { describe, it, expect } from "vitest";
import { MAX_SOURCE_BYTES, ImageRejected, centerCrop, clampArea, outputSize, prepareImage } from "../prepareImage";

// D16 P4, shared since D18 P5. jsdom has no canvas or createImageBitmap, so this covers what runs before them (the type
// and size guards) and the crop arithmetic; the drawing itself is exercised by the browser (Playwright mocks the upload
// around it).
describe("prepareImage", () => {
  it.each(["image/gif", "image/svg+xml", "image/heic", ""])("refuses a %s file before reading it", async (type) => {
    const file = new File([new Uint8Array([1])], "x", { type });
    await expect(prepareImage(file, { output: { width: 800, height: 800 } })).rejects.toThrow(new ImageRejected("Choose a JPEG, PNG or WebP image."));
  });

  it("refuses a file over 20 MB before reading it", async () => {
    const file = new File([new Uint8Array(MAX_SOURCE_BYTES + 1)], "big.jpg", { type: "image/jpeg" });
    await expect(prepareImage(file, { output: { width: 2400, height: 600 } })).rejects.toThrow("That image is larger than 20 MB. Choose a smaller one.");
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

describe("an explicit crop area (the crop dialog's)", () => {
  it("keeps an area inside the source, rounding to whole pixels", () => {
    expect(clampArea({ x: 99.6, y: -0.4, width: 400.2, height: 400.2 }, 1000, 800)).toEqual({ x: 100, y: 0, width: 400, height: 400 });
  });

  it("trims an area that runs past the source's edge", () => {
    expect(clampArea({ x: 900, y: 700, width: 300, height: 300 }, 1000, 800)).toEqual({ x: 900, y: 700, width: 100, height: 100 });
  });

  it("scales a large square crop down to the cover's 3000×3000", () => {
    expect(outputSize({ x: 0, y: 0, width: 4096, height: 4096 }, { width: 3000, height: 3000 })).toEqual({ width: 3000, height: 3000 });
  });

  it("never upscales a small crop", () => {
    expect(outputSize({ x: 0, y: 0, width: 700, height: 700 }, { width: 3000, height: 3000 })).toEqual({ width: 700, height: 700 });
  });

  it("scales a 4:1 header crop to fit 2400×600", () => {
    expect(outputSize({ x: 10, y: 20, width: 4000, height: 1000 }, { width: 2400, height: 600 })).toEqual({ width: 2400, height: 600 });
  });
});
