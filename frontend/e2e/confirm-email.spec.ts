import { test, expect } from "@playwright/test";
import { CREATOR_TOKEN, LANDING, loginAs, mockApiFallback, mockMyAccount, PASSWORD_ACCOUNT } from "./helpers";

// D68 (PD191, SE11): a new creator is asked to confirm their email, can't upload until they have, and can right after, in the
// same tab, although the link was opened in another one. The API is mocked; the server's own rule is covered by
// ConfirmedEmailEndpointTests.

const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });
const NOW = "2026-12-24T09:00:00Z";

for (const viewport of [{ name: "1280 px", size: { width: 1280, height: 900 } }, { name: "390 px", size: { width: 390, height: 844 } }]) {
  test.describe(`confirming an email at ${viewport.name}`, () => {
    test.use({ viewport: viewport.size });

    test("a new creator sees the notice, confirms in another tab, comes back and uploads", async ({ page, context }) => {
      await mockApiFallback(page);
      let confirmed = false;
      let linksSent = 0;
      let track: Record<string, unknown> = {
        id: "t1", releaseId: "r1", title: "Night Drive", slug: "night-drive", status: "Uploaded", genreId: null, publishedAt: null,
        createdAt: NOW, updatedAt: NOW, originalBytes: null, originalContentType: null, failureReason: null, inspectionPending: false, publishBlockedReason: null,
      };
      await mockMyAccount(page, () => ({ ...PASSWORD_ACCOUNT, email: "rafaela@example.com", emailConfirmed: confirmed }));
      await page.route("**/api/v1/auth/resend-verification", (r) => { linksSent += 1; return r.fulfill({ status: 204 }); });
      await page.route("**/api/v1/creator/tracks/t1", (r) => r.fulfill(json(track)));
      await page.route("**/api/v1/creator/upload-quota", (r) => r.fulfill(json({ tier: "New", items: [], uploadsPerDayResetsAt: null })));
      await page.route("**/api/v1/creator/tracks/t1/original-upload", (r) => r.fulfill(json({
        uploadUrl: "https://upload.test/put", signedContentType: "application/octet-stream", expiresAt: NOW, maxBytes: 10_000_000, acceptedFormats: ["FLAC"] })));
      await page.route("https://upload.test/put", (r) => r.fulfill({ status: 200, body: "" }));
      await page.route("**/api/v1/creator/tracks/t1/original-upload/complete", (r) => {
        track = { ...track, status: "Processed", originalBytes: 2_400_000, originalContentType: "audio/flac" };
        return r.fulfill(json(track));
      });

      await loginAs(page, CREATOR_TOKEN, "rafaela@example.com", LANDING.creator);
      await page.goto("/creator/tracks/t1");
      const notice = page.getByRole("region", { name: "Confirm your email" });
      await expect(notice).toContainText("Confirm your email to upload and publish.");

      // The buttons that don't work yet can be reached, and say why.
      for (const name of ["Upload audio", "Publish track"]) {
        const button = page.getByRole("button", { name });
        await button.focus();
        await expect(button).toBeFocused();
        await expect(button).toHaveAccessibleDescription("Confirm your email to upload and publish.");
      }
      await expect(page.getByLabel("Choose an audio file")).toHaveCount(0);
      expect(await page.evaluate(() => document.documentElement.scrollWidth - document.documentElement.clientWidth)).toBeLessThanOrEqual(0);

      await notice.getByRole("button", { name: "Send the link again" }).click();
      await expect(notice.getByRole("status")).toHaveText("Sent. Open the link in the email within an hour. Not there? Check your spam folder.");
      expect(linksSent).toBe(1);

      // The link opens in another tab of the same browser.
      const mail = await context.newPage();
      await mockApiFallback(mail);
      await mail.route("**/api/v1/auth/verify-email*", (r) => { confirmed = true; return r.fulfill({ status: 204 }); });
      await mail.goto("/verify-email?userId=user-id-creator&token=abc");
      await expect(mail.getByText("Email confirmed!")).toBeVisible();
      await mail.close();

      // Back in the first tab, which asks again when it gets the focus.
      await page.bringToFront();
      await page.evaluate(() => window.dispatchEvent(new Event("focus")));
      await expect(notice).toHaveCount(0);
      await page.getByLabel("Choose an audio file").setInputFiles({ name: "night-drive.flac", mimeType: "audio/flac", buffer: Buffer.from("fLaC....") });
      await expect(page.getByText("audio/flac")).toBeVisible();
    });
  });
}
