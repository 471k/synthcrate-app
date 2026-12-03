import { describe, it, expect, vi, beforeEach, afterEach } from "vitest";
import { render, screen, cleanup, fireEvent, waitFor } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import ImageCropDialog from "../ImageCropDialog";
import type { PixelArea } from "@/shared/utils/prepareImage";

// D18 P5: the crop dialog with react-easy-crop rendered for real. jsdom has no layout and never loads images, so the
// test gives the image a natural size, the crop container a box, and fires the image's load event; react-easy-crop
// then measures, draws its crop frame and reports areas exactly as in a browser.

let natural = { width: 1000, height: 800 };

beforeEach(() => {
  natural = { width: 1000, height: 800 };
  vi.spyOn(HTMLImageElement.prototype, "naturalWidth", "get").mockImplementation(() => natural.width);
  vi.spyOn(HTMLImageElement.prototype, "naturalHeight", "get").mockImplementation(() => natural.height);
  vi.spyOn(HTMLElement.prototype, "offsetWidth", "get").mockReturnValue(0);
  vi.spyOn(HTMLElement.prototype, "offsetHeight", "get").mockReturnValue(0);
  vi.spyOn(Element.prototype, "getBoundingClientRect").mockReturnValue({
    width: 400, height: 320, top: 0, left: 0, right: 400, bottom: 320, x: 0, y: 0, toJSON: () => ({}),
  } as DOMRect);
});

afterEach(() => {
  cleanup();
  vi.restoreAllMocks();
});

const FILE = new File([new Uint8Array([1])], "art.png", { type: "image/png" });

function renderDialog(props: Partial<Parameters<typeof ImageCropDialog>[0]> = {}) {
  const onConfirm = vi.fn<(area: PixelArea) => void>();
  const onCancel = vi.fn();
  render(<ImageCropDialog file={FILE} aspect={1} title="Frame your cover" onConfirm={onConfirm} onCancel={onCancel} {...props} />);
  return { onConfirm, onCancel };
}

/** Loads the picked image into react-easy-crop (natural size above, container 400×320). */
async function loadImage() {
  const img = await screen.findByAltText("The image you picked");
  fireEvent.load(img);
  await waitFor(() => expect(screen.getByRole("button", { name: "Use this crop" })).toBeEnabled());
}

async function confirmedArea(user: ReturnType<typeof userEvent.setup>, onConfirm: ReturnType<typeof vi.fn>) {
  await user.click(screen.getByRole("button", { name: "Use this crop" }));
  return onConfirm.mock.calls.at(-1)![0] as PixelArea;
}

describe("ImageCropDialog", () => {
  it("shows the title, the instructions tied to the crop area, a labelled zoom slider and the actions", async () => {
    renderDialog();
    expect(await screen.findByRole("dialog", { name: "Frame your cover" })).toBeInTheDocument();
    const group = screen.getByRole("group", { name: "Crop area" });
    const instructions = document.getElementById(group.getAttribute("aria-describedby")!);
    expect(instructions).toHaveTextContent("Drag the image or use the arrow keys to frame it");
    expect(screen.getByRole("slider", { name: "Zoom" })).toHaveAttribute("min", "1");
    expect(screen.getByRole("slider", { name: "Zoom" })).toHaveAttribute("max", "3");
    for (const name of ["Move up", "Move down", "Move left", "Move right", "Reset", "Cancel"]) {
      expect(screen.getByRole("button", { name })).toBeInTheDocument();
    }
    // Nothing to confirm until the image has loaded and an area exists.
    expect(screen.getByRole("button", { name: "Use this crop" })).toBeDisabled();
  });

  it("confirms the centered square of the source by default", async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await loadImage();

    const area = await confirmedArea(user, onConfirm);

    expect(area.width).toBe(area.height);
    expect(area.height).toBe(800);
    expect(area.x).toBe(100);
    expect(area.y).toBe(0);
  });

  it("arrow keys move the crop (10 px, 50 px with Shift) and the nudge buttons do the same", async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await loadImage();
    const start = await confirmedArea(user, onConfirm);

    const group = screen.getByRole("group", { name: "Crop area" });
    group.focus();
    await user.keyboard("{ArrowLeft}");
    const afterKey = await confirmedArea(user, onConfirm);
    expect(afterKey.x).toBeGreaterThan(start.x); // the image moved left, so the frame sits further right in it

    group.focus();
    await user.keyboard("{Shift>}{ArrowLeft}{/Shift}");
    const afterShift = await confirmedArea(user, onConfirm);
    expect(afterShift.x - afterKey.x).toBeGreaterThan(afterKey.x - start.x);

    await user.click(screen.getByRole("button", { name: "Move right" }));
    const afterButton = await confirmedArea(user, onConfirm);
    expect(afterButton.x).toBeLessThan(afterShift.x);
  });

  it("zooming with the slider or + crops a smaller part of the image, and Reset undoes it", async () => {
    const user = userEvent.setup();
    const { onConfirm } = renderDialog();
    await loadImage();

    fireEvent.change(screen.getByRole("slider", { name: "Zoom" }), { target: { value: "2" } });
    const zoomed = await confirmedArea(user, onConfirm);
    expect(zoomed.width).toBe(400);

    screen.getByRole("group", { name: "Crop area" }).focus();
    await user.keyboard("+");
    expect(screen.getByRole("slider", { name: "Zoom" })).toHaveValue("2.1");

    await user.click(screen.getByRole("button", { name: "Reset" }));
    expect(screen.getByRole("slider", { name: "Zoom" })).toHaveValue("1");
    expect((await confirmedArea(user, onConfirm)).width).toBe(800);
  });

  it("Cancel returns nothing", async () => {
    const user = userEvent.setup();
    const { onConfirm, onCancel } = renderDialog();
    await loadImage();

    await user.click(screen.getByRole("button", { name: "Cancel" }));

    expect(onCancel).toHaveBeenCalledTimes(1);
    expect(onConfirm).not.toHaveBeenCalled();
  });

  it("refuses a source smaller than the minimum and keeps Use this crop disabled", async () => {
    natural = { width: 600, height: 500 };
    renderDialog({ minSourcePx: 640, tooSmallMessage: "This image is too small for a cover." });
    const img = await screen.findByAltText("The image you picked");
    fireEvent.load(img);

    expect(await screen.findByRole("alert")).toHaveTextContent("This image is too small for a cover.");
    expect(screen.getByRole("button", { name: "Use this crop" })).toBeDisabled();
  });

  it("previews the picked file itself, read locally as a data URL", async () => {
    renderDialog();
    expect((await screen.findByAltText("The image you picked")).getAttribute("src")).toMatch(/^data:image\/png;base64,/);
  });
  // CE2 (D21): react-easy-crop's stylesheet comes from its CSS file; the runtime <style> injection (an inline style the
  // enforced CSP refuses) is turned off.
  it("injects no <style> element of its own", async () => {
    renderDialog();
    await screen.findByAltText("The image you picked");
    // (The dialog's scroll lock adds a <style> of its own: Radix's react-remove-scroll, allowed by PD47's style-src-elem.)
    const styles = [...document.querySelectorAll("style")];
    expect(styles.some((s) => s.textContent?.includes("reactEasyCrop"))).toBe(false);
  });
});
