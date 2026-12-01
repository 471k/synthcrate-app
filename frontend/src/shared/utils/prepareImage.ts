/** The types an uploader may pick; the server checks the bytes again (D16 CP4, D18 CV2). */
export const ACCEPTED_IMAGE_TYPES = ["image/jpeg", "image/png", "image/webp"] as const;

/** Files larger than this are refused before they are read: no phone photo or AI render needs more. */
export const MAX_SOURCE_BYTES = 20 * 1024 * 1024;

const JPEG_QUALITY = 0.88;
const COULD_NOT_PREPARE = "Your browser couldn't prepare the image. Try another browser.";

/** A rectangle in the source image's own pixels (what the crop dialog returns). */
export interface PixelArea {
  x: number;
  y: number;
  width: number;
  height: number;
}

export interface PrepareImageOptions {
  /** The part of the source to keep. Without it, the largest centered rectangle of the output's aspect ratio. */
  area?: PixelArea;
  /** The largest output in pixels; a smaller crop is never upscaled. */
  output: { width: number; height: number };
  /** Refuse a source whose shorter side is under this many pixels (covers: 640, D18 CV4). */
  minSourcePx?: number;
  /** The message for a source under `minSourcePx`. */
  tooSmallMessage?: string;
}

/** A file the browser won't prepare, with the message the uploader sees. */
export class ImageRejected extends Error {}

/** The type and size checks that run before a file is read (also used before the crop dialog opens). */
export function checkImageFile(file: File): void {
  if (!(ACCEPTED_IMAGE_TYPES as readonly string[]).includes(file.type)) {
    throw new ImageRejected("Choose a JPEG, PNG or WebP image.");
  }
  if (file.size > MAX_SOURCE_BYTES) {
    throw new ImageRejected("That image is larger than 20 MB. Choose a smaller one.");
  }
}

/**
 * Prepares a picked file for upload (D16 CP4; shared and given an explicit crop in D18): crops it to `area` (or a
 * centered rectangle), scales it down to at most `output`, and re-encodes it as JPEG. Re-encoding through a canvas
 * drops EXIF, so location and camera data never leave the browser. Phone photos are drawn the right way up
 * (`imageOrientation: "from-image"`), which is also the orientation the crop dialog shows. Isolated here because jsdom
 * has no canvas: component tests mock this module.
 */
export async function prepareImage(file: File, options: PrepareImageOptions): Promise<Blob> {
  checkImageFile(file);

  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    throw new ImageRejected("That image couldn't be read. Try another file.");
  }

  try {
    if (options.minSourcePx && Math.min(bitmap.width, bitmap.height) < options.minSourcePx) {
      throw new ImageRejected(options.tooSmallMessage ?? `This image is too small. Use at least ${options.minSourcePx}×${options.minSourcePx} pixels.`);
    }
    const crop = options.area
      ? clampArea(options.area, bitmap.width, bitmap.height)
      : centerCrop(bitmap.width, bitmap.height, options.output.width / options.output.height);
    const { width, height } = outputSize(crop, options.output);

    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    if (!context) throw new ImageRejected(COULD_NOT_PREPARE);
    context.drawImage(bitmap, crop.x, crop.y, crop.width, crop.height, 0, 0, width, height);

    return await new Promise<Blob>((resolve, reject) => {
      canvas.toBlob((blob) => (blob ? resolve(blob) : reject(new ImageRejected(COULD_NOT_PREPARE))), "image/jpeg", JPEG_QUALITY);
    });
  } finally {
    bitmap.close();
  }
}

/** The largest centered rectangle of the given aspect ratio (width / height) inside a width × height source. */
export function centerCrop(sourceWidth: number, sourceHeight: number, aspect: number): PixelArea {
  if (sourceWidth / sourceHeight > aspect) {
    const width = Math.round(sourceHeight * aspect);
    return { x: Math.round((sourceWidth - width) / 2), y: 0, width, height: sourceHeight };
  }
  const height = Math.round(sourceWidth / aspect);
  return { x: 0, y: Math.round((sourceHeight - height) / 2), width: sourceWidth, height };
}

/** Keeps an area inside the source (rounding in the crop dialog can overshoot by a pixel). */
export function clampArea(area: PixelArea, sourceWidth: number, sourceHeight: number): PixelArea {
  const x = Math.min(Math.max(0, Math.round(area.x)), sourceWidth - 1);
  const y = Math.min(Math.max(0, Math.round(area.y)), sourceHeight - 1);
  const width = Math.max(1, Math.min(Math.round(area.width), sourceWidth - x));
  const height = Math.max(1, Math.min(Math.round(area.height), sourceHeight - y));
  return { x, y, width, height };
}

/** The output size for a crop: scaled down to fit `max` (never up), keeping the crop's proportions. */
export function outputSize(crop: PixelArea, max: { width: number; height: number }): { width: number; height: number } {
  const scale = Math.min(1, max.width / crop.width, max.height / crop.height);
  return { width: Math.max(1, Math.round(crop.width * scale)), height: Math.max(1, Math.round(crop.height * scale)) };
}
