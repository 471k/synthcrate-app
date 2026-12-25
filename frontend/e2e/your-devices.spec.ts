import { test, expect, type Browser, type Page, type Route } from "@playwright/test";
import { LISTENER_TOKEN, mockApiFallback } from "./helpers";

// D68 (SE5, SE6): two browsers signed in to one account; one signs the other out. The API is a small stand-in shared by
// both contexts that keeps the one rule the pages depend on: an ended session's tokens are refused. The real endpoints
// are covered by YourDevicesEndpointTests.

const json = (b: unknown, status = 200) => ({ status, contentType: "application/json", body: JSON.stringify(b) });

interface Session { id: string; device: string; accessToken: string; refreshToken: string; ended: boolean }

function sessionServer() {
  const sessions: Session[] = [];
  const started = new Date(Date.now() - 2 * 3_600_000).toISOString();
  const callerOf = (route: Route) =>
    sessions.find((s) => !s.ended && route.request().headers().authorization === `Bearer ${s.accessToken}`);
  const unauthorized = (route: Route) => route.fulfill(json({ status: 401, message: "Unauthorized" }, 401));

  /** One browser with its own storage, signed in through the sign-in page. */
  async function signIn(browser: Browser, origin: string, device: string): Promise<Page> {
    const context = await browser.newContext({ baseURL: origin });
    const page = await context.newPage();
    await page.addInitScript(() => { localStorage.setItem("cookie-consent", "accepted"); });
    await mockApiFallback(page);
    // Discover, where a listener lands: no tracks.
    await page.route("**/api/v1/tracks?*", (r) => r.fulfill(json({ tracks: [], page: 1, pageSize: 20, totalCount: 0 })));
    await page.route("**/api/v1/genres", (r) => r.fulfill(json({ genres: [] })));
    await page.route("**/api/v1/auth/login", (r) => {
      const n = sessions.length + 1;
      const session: Session = {
        id: `session-${n}`, device, accessToken: LISTENER_TOKEN.replace("fakesig", `sig${n}`), refreshToken: `refresh-${n}`, ended: false,
      };
      sessions.push(session);
      return r.fulfill(json({ accessToken: session.accessToken, refreshToken: session.refreshToken, tokenType: "Bearer" }));
    });
    await page.route("**/api/v1/auth/refresh", (r) => r.fulfill(json({ status: 422, message: "Invalid refresh token." }, 422)));
    await page.route("**/api/v1/auth/logout", (r) => {
      const { refreshToken } = r.request().postDataJSON() as { refreshToken: string };
      for (const s of sessions) if (s.refreshToken === refreshToken) s.ended = true;
      return r.fulfill({ status: 204, body: "" });
    });
    await page.route("**/api/v1/account/me", (r) =>
      callerOf(r) ? r.fulfill(json({ email: "lena@example.com", hasPassword: true, signInMethods: ["password"], emailConfirmed: true })) : unauthorized(r));
    await page.route("**/api/v1/account/sessions", (r) => {
      const caller = callerOf(r);
      if (!caller) return unauthorized(r);
      const mine = sessions.filter((s) => !s.ended).sort((a) => (a === caller ? -1 : 1));
      return r.fulfill(json(mine.map((s) => ({ id: s.id, device: s.device, signedInAt: started, lastUsedAt: started, isCurrent: s === caller }))));
    });
    await page.route("**/api/v1/account/sessions/*", (r) => {
      const caller = callerOf(r);
      if (!caller) return unauthorized(r);
      const id = r.request().url().split("/").pop();
      for (const s of sessions) if (id === "end-others" ? s !== caller : s.id === id) s.ended = true;
      return r.fulfill({ status: 204, body: "" });
    });

    await page.goto("/login");
    await page.getByLabel("Email").fill("lena@example.com");
    await page.getByLabel("Password", { exact: true }).fill("Passw0rd!");
    await page.getByRole("button", { name: "Sign in", exact: true }).click();
    await expect(page).toHaveURL(/\/discover/);
    return page;
  }
  return { sessions, signIn };
}

test("one browser signs the other out from Your devices", async ({ browser, baseURL }) => {
  const server = sessionServer();
  const laptop = await server.signIn(browser, baseURL ?? "", "Firefox on Windows");
  const phone = await server.signIn(browser, baseURL ?? "", "Safari on iOS");

  await laptop.goto("/account");
  await expect(laptop.getByText("Safari on iOS")).toBeVisible();
  await expect(laptop.getByText("This device")).toHaveCount(1);
  await laptop.getByRole("button", { name: /^Sign out Safari on iOS/ }).click();
  await expect(laptop.getByText("Safari on iOS was signed out.")).toBeAttached();
  await expect(laptop.getByText("You're signed in only on this device.")).toBeVisible();

  // The phone's next page asks for the account, is refused, and ends on the sign-in page.
  await phone.goto("/account");
  await expect(phone).toHaveURL(/\/login\?reason=session_expired/);
  await expect(phone.getByText("Your session expired. Please sign in again.")).toBeVisible();

  // The laptop is still signed in.
  await laptop.reload();
  await expect(laptop.getByText("lena@example.com")).toBeVisible();
  await laptop.context().close();
  await phone.context().close();
});

test("signing out from the menu ends the session on the server too", async ({ browser, baseURL }) => {
  const server = sessionServer();
  const page = await server.signIn(browser, baseURL ?? "", "Firefox on Windows");
  await page.goto("/account");
  await page.getByRole("button", { name: /^Sign out this device/ }).click();

  await expect(page).toHaveURL(/\/login/);
  await expect.poll(() => server.sessions[0].ended).toBe(true);
  expect(await page.evaluate(() => localStorage.getItem("auth_refresh_token"))).toBeNull();
  await page.context().close();
});
