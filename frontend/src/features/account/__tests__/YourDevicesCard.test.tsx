import { afterAll, afterEach, beforeAll, beforeEach, describe, expect, it } from "vitest";
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { Provider } from "react-redux";
import { MemoryRouter } from "react-router-dom";
import { http, HttpResponse } from "msw";
import { setupServer } from "msw/node";

import type { MySession } from "@/features/account/accountApi";
import { YourDevicesCard } from "@/features/account/components/YourDevicesCard";
import { API, makeAccountStore, refusal } from "./accountTestKit";
import { LocationProbe } from "./LocationProbe";

const hoursAgo = (n: number) => new Date(Date.now() - n * 3_600_000).toISOString();
const HERE: MySession = { id: "s-here", device: "Firefox on Windows", signedInAt: hoursAgo(50), lastUsedAt: hoursAgo(0), isCurrent: true };
const PHONE: MySession = { id: "s-phone", device: "Safari on iOS", signedInAt: hoursAgo(72), lastUsedAt: hoursAgo(3), isCurrent: false };
const UNKNOWN: MySession = { id: "s-unknown", device: null, signedInAt: hoursAgo(90), lastUsedAt: hoursAgo(48), isCurrent: false };

let devices: MySession[] = [];
let ended: string[] = [];
const server = setupServer(
  http.get(`${API}/account/sessions`, () => HttpResponse.json(devices)),
  http.delete(`${API}/account/sessions/:id`, ({ params }) => {
    ended.push(params.id as string);
    devices = devices.filter((d) => d.id !== params.id);
    return new HttpResponse(null, { status: 204 });
  }),
  http.post(`${API}/account/sessions/end-others`, () => {
    ended.push("others");
    devices = devices.filter((d) => d.isCurrent);
    return new HttpResponse(null, { status: 204 });
  }),
);

beforeAll(() => server.listen({ onUnhandledFrame: "error" }));
beforeEach(() => { devices = [HERE, PHONE, UNKNOWN]; ended = []; });
afterEach(() => { server.resetHandlers(); cleanup(); });
afterAll(() => server.close());

function renderCard() {
  render(
    <Provider store={makeAccountStore()}>
      <MemoryRouter initialEntries={["/account"]}>
        <YourDevicesCard />
        <LocationProbe />
      </MemoryRouter>
    </Provider>,
  );
  return userEvent.setup();
}

describe("YourDevicesCard (D68, SE6)", () => {
  it("shows a loading state, then each device with its name and last use, and this one marked", async () => {
    renderCard();
    expect(screen.getByText("Loading your devices")).toBeInTheDocument();

    const rows = await screen.findAllByRole("listitem");
    expect(rows).toHaveLength(3);
    expect(rows[0]).toHaveTextContent(/Firefox on Windows This device/);
    expect(rows[0]).toHaveTextContent(/In use now/);
    expect(rows[1]).toHaveTextContent(/Safari on iOS/);
    expect(rows[1]).toHaveTextContent(/Last used 3h ago/);
    expect(rows[2]).toHaveTextContent(/Unknown device/);
    expect(screen.queryByText("Loading your devices")).not.toBeInTheDocument();
  });

  it("only this device: says so, and offers no sign-out everywhere else", async () => {
    devices = [HERE];
    renderCard();

    expect(await screen.findByText("You're signed in only on this device.")).toBeInTheDocument();
    expect(screen.queryByRole("button", { name: "Sign out everywhere else" })).not.toBeInTheDocument();
  });

  it("offers a retry when the list can't be loaded", async () => {
    let calls = 0;
    server.use(http.get(`${API}/account/sessions`, () => {
      calls += 1;
      return calls === 1 ? refusal(500, "Boom.") : HttpResponse.json(devices);
    }));
    const user = renderCard();

    expect(await screen.findByRole("alert")).toHaveTextContent(/we couldn't load your devices/i);
    await user.click(screen.getByRole("button", { name: "Try again" }));
    expect(await screen.findAllByRole("listitem")).toHaveLength(3);
  });

  it("signs one device out, and the list follows", async () => {
    const user = renderCard();

    await user.click(await screen.findByRole("button", { name: "Sign out Safari on iOS, last used 3h ago" }));

    expect(await screen.findByText("Safari on iOS was signed out.")).toBeInTheDocument();
    expect(ended).toEqual(["s-phone"]);
    expect(screen.queryByRole("button", { name: /Safari on iOS/ })).not.toBeInTheDocument();
  });

  it("asks before signing out everywhere else", async () => {
    const user = renderCard();

    await user.click(await screen.findByRole("button", { name: "Sign out everywhere else" }));
    const dialog = await screen.findByRole("alertdialog");
    await user.click(within(dialog).getByRole("button", { name: "Cancel" }));
    expect(ended).toEqual([]);

    await user.click(screen.getByRole("button", { name: "Sign out everywhere else" }));
    await user.click(within(await screen.findByRole("alertdialog")).getByRole("button", { name: "Sign out everywhere else" }));

    expect(await screen.findByText("You're signed in only on this device.")).toBeInTheDocument();
    expect(ended).toEqual(["others"]);
  });

  it("says when a sign-out failed, and keeps the device in the list", async () => {
    server.use(http.delete(`${API}/account/sessions/:id`, () => refusal(500, "Boom.")));
    const user = renderCard();

    await user.click(await screen.findByRole("button", { name: /Safari on iOS/ }));

    expect(await screen.findByRole("alert")).toHaveTextContent(/that didn't work/i);
    expect(screen.getByRole("button", { name: /Safari on iOS/ })).toBeInTheDocument();
  });

  it("this device's own button signs out here and goes to the sign-in page", async () => {
    const user = renderCard();

    await user.click(await screen.findByRole("button", { name: "Sign out this device, in use now" }));

    expect(ended).toEqual([]);
    expect(screen.getByTestId("location")).toHaveTextContent("/login");
  });
});
