import { test, expect, type Page } from "@playwright/test";
import AxeBuilder from "@axe-core/playwright";
import { CREATOR_TOKEN, LANDING, loginAs, mockApiFallback } from "./helpers";

// D18 P5: a creator gives a release its cover through the crop dialog, in a real browser. The API and storage are
// mocked with page.route (as the audio upload is in risk-areas-flows.spec.ts); the crop dialog (react-easy-crop) and
// the browser-side preparation (createImageBitmap + canvas, JPEG re-encode) are real.

const NOW = "2026-12-01T10:00:00Z";
const COVER_URL = "https://cdn.test/images/releases/r1/cover/c.jpg";
const UPLOAD_ID = "0123456789abcdef0123456789abcdef.jpg";
const WCAG_TAGS = ["wcag2a", "wcag2aa", "wcag21a", "wcag21aa"];
const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });

/** An 800×800 PNG drawn in the page (covers refuse sources under 640×640, so the 1×1 fixtures elsewhere won't do). */
async function squarePng(page: Page): Promise<Buffer> {
  const base64 = await page.evaluate(() => {
    const canvas = document.createElement("canvas");
    canvas.width = 800;
    canvas.height = 800;
    const ctx = canvas.getContext("2d")!;
    ctx.fillStyle = "#3b82f6";
    ctx.fillRect(0, 0, 800, 800);
    ctx.fillStyle = "#f59e0b";
    ctx.fillRect(200, 200, 400, 400);
    return canvas.toDataURL("image/png").split(",")[1];
  });
  return Buffer.from(base64, "base64");
}

async function setUp(page: Page) {
  let release: Record<string, unknown> = {
    id: "r1", title: "Night Drive EP", slug: "night-drive-ep", status: "Draft", publishedAt: null, createdAt: NOW, updatedAt: NOW, coverUrl: null,
  };
  const put: { contentType?: string; firstBytes?: number[] } = {};
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route("**/api/v1/creator/releases*", (r) => r.fulfill(json({ items: [{ release, tracks: [] }], totalCount: 1, page: 1, pageSize: 20 })));
  await page.route("**/api/v1/creator/releases/r1/cover/upload", (r) => r.fulfill(json({
    uploadUrl: "https://upload.test/put", uploadId: UPLOAD_ID, contentType: "image/jpeg", expiresAt: NOW, maxBytes: 10 * 1024 * 1024,
  })));
  await page.route("https://upload.test/put", (r) => {
    put.contentType = r.request().headers()["content-type"];
    put.firstBytes = [...(r.request().postDataBuffer() ?? Buffer.alloc(0)).subarray(0, 3)];
    return r.fulfill({ status: 200, body: "", headers: { "Access-Control-Allow-Origin": "*" } });
  });
  await page.route("**/api/v1/creator/releases/r1/cover/complete", (r) => {
    release = { ...release, coverUrl: COVER_URL };
    return r.fulfill(json(release));
  });
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  // The cover image itself is served once the page exists (its bytes are the picked PNG).
  const png = await squarePng(page);
  await page.route(COVER_URL, (r) => r.fulfill({ status: 200, contentType: "image/png", body: png }));
  await page.goto("/creator/tracks");
  await expect(page.getByText("No cover yet")).toBeVisible();
  return { put, png };
}

async function openCropDialog(page: Page, png: Buffer) {
  const chooser = page.waitForEvent("filechooser");
  await page.getByRole("button", { name: "Upload cover for Night Drive EP" }).click();
  await (await chooser).setFiles({ name: "art.png", mimeType: "image/png", buffer: png });
  const dialog = page.getByRole("dialog", { name: "Frame the cover of Night Drive EP" });
  await expect(dialog).toBeVisible();
  await expect(dialog.getByRole("button", { name: "Use this crop" })).toBeEnabled();
  return dialog;
}

test("a creator adds a cover through the crop dialog and sees it on the release card", async ({ page }) => {
  const { put, png } = await setUp(page);
  const dialog = await openCropDialog(page, png);

  // Keyboard framing works in the real dialog: zoom in with +, move with an arrow key.
  await dialog.getByRole("group", { name: "Crop area" }).focus();
  await page.keyboard.press("+");
  await page.keyboard.press("ArrowLeft");
  await expect(dialog.getByRole("slider", { name: "Zoom" })).toHaveValue("1.1");
  await dialog.getByRole("button", { name: "Use this crop" }).click();

  await expect(page.getByRole("img", { name: "Cover of Night Drive EP" })).toHaveAttribute("src", COVER_URL);
  expect(put.contentType).toBe("image/jpeg");
  expect(put.firstBytes).toEqual([0xff, 0xd8, 0xff]);
  await expect(page.getByRole("button", { name: "Remove cover of Night Drive EP" })).toBeVisible();
});

test("the open crop dialog passes axe", async ({ page }) => {
  const { png } = await setUp(page);
  await openCropDialog(page, png);

  const results = await new AxeBuilder({ page }).include("[role=dialog]").withTags(WCAG_TAGS).analyze();
  expect(results.violations.map((v) => `${v.id}: ${v.help}`)).toEqual([]);
});
