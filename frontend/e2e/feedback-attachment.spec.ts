import { test, expect } from "@playwright/test";
import { ARTIST_ID, artistFixture, CREATOR_TOKEN, LANDING, loginAs, mockApiFallback } from "./helpers";

// D68 (SE12): a picked screenshot shows as a small picture beside its name, drawn from the file itself. jsdom has no
// canvas, so the drawing is checked here in a real browser.

const json = (b: unknown) => ({ status: 200, contentType: "application/json", body: JSON.stringify(b) });

test("the feedback dialog draws a picked screenshot beside its name", async ({ page }) => {
  await page.addInitScript(() => localStorage.setItem("cookie-consent", "accepted"));
  await mockApiFallback(page);
  await page.route(`**/api/v1/artists/${ARTIST_ID}`, (r) => r.fulfill(json(artistFixture())));
  await page.route("**/api/v1/artists/me", (r) => r.fulfill(json(artistFixture())));
  await page.route("**/api/v1/files/presign", (r) => r.fulfill(json({ uploadUrl: "https://upload.test/put", publicUrl: "https://cdn.test/screenshot.png" })));
  await page.route("https://upload.test/**", (r) => r.fulfill({ status: 200, headers: { "access-control-allow-origin": "*" } }));
  await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);

  // Left third blue, the middle square red: the thumbnail shows the middle of a wide picture.
  const png = await page.evaluate(() => {
    const canvas = document.createElement("canvas");
    canvas.width = 300; canvas.height = 100;
    const c = canvas.getContext("2d")!;
    c.fillStyle = "#0000ff"; c.fillRect(0, 0, 300, 100);
    c.fillStyle = "#ff0000"; c.fillRect(100, 0, 100, 100);
    return canvas.toDataURL("image/png").split(",")[1];
  });
  await page.getByRole("button", { name: "Send feedback", exact: true }).click();
  const dialog = page.getByRole("dialog", { name: "Send Feedback" });
  await dialog.locator("input[type=file]").setInputFiles({ name: "screenshot.png", mimeType: "image/png", buffer: Buffer.from(png, "base64") });

  const row = dialog.getByRole("listitem").filter({ hasText: "screenshot.png" });
  await expect(row).toBeVisible();
  const corners = () => row.locator("canvas").evaluate((el: HTMLCanvasElement) =>
    [[2, 2], [61, 61]].map(([x, y]) => Array.from(el.getContext("2d")!.getImageData(x, y, 1, 1).data)));
  await expect.poll(corners).toEqual([[255, 0, 0, 255], [255, 0, 0, 255]]);

  await dialog.getByRole("button", { name: "Remove screenshot.png" }).click();
  await expect(row).toHaveCount(0);
});
