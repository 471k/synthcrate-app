import { test, expect, type Page } from "@playwright/test";
import { ARTIST_ID, CREATOR_TOKEN, LANDING, artistFixture, loginAs, mockApiFallback } from "./helpers";

// D16 P4 (crop dialog since D18 P5): the profile photo editor in a real browser. The API and storage are mocked with
// page.route (as the audio upload is in risk-areas-flows.spec.ts), but the crop dialog and the browser-side preparation
// are real: createImageBitmap + canvas crop the picked PNG and re-encode it as JPEG, which is what strips location and
// camera data before upload.

// A 1×1 PNG.
const PNG = Buffer.from("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==", "base64");
const PHOTO_URL = "https://cdn.test/images/creators/b/photo/p.jpg";
const UPLOAD_ID = "0123456789abcdef0123456789abcdef.jpg";
const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });

async function setUp(page: Page, refusal: string | null) {
  let artist = artistFixture();
  const put: { contentType?: string; firstBytes?: number[] } = {};
  await mockApiFallback(page);
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (r) => r.fulfill(json(artist)));
  await page.route("**/api/v1/artists/me", (r) => r.fulfill(json(artist)));
  await page.route(`**/api/v1/artists/${ARTIST_ID}/images/photo/upload`, (r) => r.fulfill(json({
    uploadUrl: "https://upload.test/put", uploadId: UPLOAD_ID, contentType: "image/jpeg",
    expiresAt: "2026-12-01T10:15:00Z", maxBytes: 5 * 1024 * 1024,
  })));
  await page.route("https://upload.test/put", (r) => {
    put.contentType = r.request().headers()["content-type"];
    put.firstBytes = [...(r.request().postDataBuffer() ?? Buffer.alloc(0)).subarray(0, 3)];
    return r.fulfill({ status: 200, body: "", headers: { "Access-Control-Allow-Origin": "*" } });
  });
  await page.route(`**/api/v1/artists/${ARTIST_ID}/images/photo/complete`, (r) => {
    if (refusal) return r.fulfill(json({ message: refusal }, 422));
    artist = { ...artist, profileImageUrl: PHOTO_URL };
    return r.fulfill(json(artist));
  });
  await page.route(PHOTO_URL, (r) => r.fulfill({ status: 200, contentType: "image/png", body: PNG }));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
  await page.goto(`/artists/${ARTIST_ID}`);
  await expect(page.getByRole("heading", { level: 1, name: "Rafaela Costa" })).toBeVisible();
  return put;
}

async function pickPhoto(page: Page) {
  const chooser = page.waitForEvent("filechooser");
  await page.getByRole("button", { name: "Upload photo" }).click();
  await (await chooser).setFiles({ name: "me.png", mimeType: "image/png", buffer: PNG });
  // D18 P5: frame it in the crop dialog, then confirm.
  const dialog = page.getByRole("dialog", { name: "Frame your profile photo" });
  await expect(dialog.getByRole("button", { name: "Use this crop" })).toBeEnabled();
  await dialog.getByRole("button", { name: "Use this crop" }).click();
}

test("a creator uploads a photo: the browser re-encodes it as JPEG, and it shows on their profile", async ({ page }) => {
  const put = await setUp(page, null);
  await expect(page.getByText("No photo yet")).toBeVisible();

  await pickPhoto(page);

  await expect(page.getByRole("img", { name: "Your profile photo" })).toHaveAttribute("src", PHOTO_URL);
  expect(put.contentType).toBe("image/jpeg");
  expect(put.firstBytes).toEqual([0xff, 0xd8, 0xff]);
  await expect(page.getByRole("button", { name: "Remove" })).toBeVisible();
});

test("a refused photo shows the server's message", async ({ page }) => {
  await setUp(page, "This image contains camera or location data. Upload it through SynthCrate's upload button, which removes that data.");

  await pickPhoto(page);

  await expect(page.getByRole("alert")).toContainText("This image contains camera or location data.");
  await expect(page.getByText("No photo yet")).toBeVisible();
});
