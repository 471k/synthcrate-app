import { test, expect, type Page } from "@playwright/test";
import {
  ADMIN_TOKEN, CREATOR_TOKEN, LABEL_MANAGER_TOKEN, LANDING, LISTENER_TOKEN,
  artistFixture, loginAs, mockApiFallback, mockAuthLogin,
} from "./helpers";

// The critical paths of the extracted shell (P6, 2026-11-26): signing up as a listener or a creator, and every role
// signing in to its home. The template's paths (studio registration, booking an appointment, paying a deposit) went
// with the tattoo domain.

const json = (body: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(body) });

async function captureBody(page: Page, url: string): Promise<() => unknown> {
  let body: unknown = null;
  await page.route(url, async (route) => {
    body = route.request().postDataJSON();
    await route.fulfill({ status: 200, contentType: "application/json", body: "{}" });
  });
  return () => body;
}

test.describe("Critical path — sign up and sign in", () => {
  test("a listener signs up and lands on Discover, signed in", async ({ page }) => {
    await mockApiFallback(page);
    const sent = await captureBody(page, "**/api/v1/auth/register");
    await mockAuthLogin(page, LISTENER_TOKEN);

    await page.goto("/register");
    await page.getByLabel("First name").fill("Lena");
    await page.getByLabel("Email").fill("lena@example.com");
    await page.getByLabel("Password", { exact: true }).fill("Password123!");
    await page.getByLabel("Confirm password", { exact: true }).fill("Password123!");
    await page.getByRole("button", { name: "Create account" }).click();

    await expect(page).toHaveURL(LANDING.listener, { timeout: 10_000 });
    expect(sent()).toMatchObject({ email: "lena@example.com", role: "listener", firstName: "Lena" });
    expect(sent()).not.toHaveProperty("studioId");
  });

  test("a creator signs up through the creator form and lands on their own profile", async ({ page }) => {
    await mockApiFallback(page);
    const sent = await captureBody(page, "**/api/v1/auth/register/creator");
    await mockAuthLogin(page, CREATOR_TOKEN);
    await page.route("**/api/v1/artists/me", (route) => route.fulfill(json(artistFixture())));
    await page.route(`**/api/v1/artists/${artistFixture().id}`, (route) => route.fulfill(json(artistFixture())));

    await page.goto("/login");
    await page.getByRole("link", { name: "Create a creator account" }).click();
    await expect(page).toHaveURL(/\/creator-register/);
    await page.getByLabel("First name").fill("Rafaela");
    await page.getByLabel("Last name").fill("Costa");
    await page.getByLabel("Email").fill("rafaela@example.com");
    await page.getByLabel("Password", { exact: true }).fill("Password123!");
    await page.getByLabel("Confirm password", { exact: true }).fill("Password123!");
    await page.getByRole("button", { name: "Create creator account" }).click();

    await expect(page).toHaveURL(LANDING.creator, { timeout: 10_000 });
    await expect(page.getByRole("heading", { level: 1, name: "Rafaela Costa" })).toBeVisible();
    expect(sent()).toEqual({ email: "rafaela@example.com", password: "Password123!", firstName: "Rafaela", lastName: "Costa" });
  });

  for (const [role, token, email] of [
    ["listener", LISTENER_TOKEN, "lena@example.com"],
    ["creator", CREATOR_TOKEN, "rafaela@example.com"],
    ["label_manager", LABEL_MANAGER_TOKEN, "label@example.com"],
    ["admin", ADMIN_TOKEN, "admin@synthcrate.test"],
  ] as const) {
    test(`${role} signs in and lands on their home`, async ({ page }) => {
      await mockApiFallback(page);
      await page.route("**/api/v1/artists/me", (route) => route.fulfill(json(artistFixture())));
      await loginAs(page, token, email, LANDING[role]);
    });
  }

  test("a page that needs sign-in sends you to it and back again", async ({ page }) => {
    await mockApiFallback(page);
    await mockAuthLogin(page, ADMIN_TOKEN);
    await page.goto("/platform/audit-log");
    await expect(page).toHaveURL(/\/login\?.*redirect=%2Fplatform%2Faudit-log/);
    await page.getByLabel("Email").fill("admin@synthcrate.test");
    await page.getByLabel("Password", { exact: true }).fill("Password123!");
    await page.getByRole("button", { name: "Sign in" }).click();
    await expect(page).toHaveURL(/\/platform\/audit-log/, { timeout: 10_000 });
  });
});
