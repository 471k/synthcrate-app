import type { ProfileImageKind } from "./artistsApi";

/** The types a creator may pick; the server checks the bytes again (D16 CP4). */
export const ACCEPTED_IMAGE_TYPES = ["image/jpeg", "image/png", "image/webp"] as const;

/** Files larger than this are refused before they are read: no phone photo needs more. */
export const MAX_SOURCE_BYTES = 20 * 1024 * 1024;

/** The largest output per kind, in pixels; a smaller source is never upscaled. */
export const OUTPUT_SIZE: Record<ProfileImageKind, { width: number; height: number }> = {
  photo:  { width: 800,  height: 800 },
  header: { width: 2400, height: 600 },
};

const JPEG_QUALITY = 0.88;

/** A file the browser won't prepare, with the message the creator sees. */
export class ProfileImageRejected extends Error {}

/**
 * Prepares a picked file for upload (D16 CP4): center-crops it to 1:1 (photo) or 4:1 (header), scales it down to at
 * most 800×800 or 2400×600, and re-encodes it as JPEG. Re-encoding through a canvas drops EXIF, so location and
 * camera data never leave the browser. Phone photos are drawn the right way up (`imageOrientation: "from-image"`).
 * Isolated here because jsdom has no canvas: component tests mock this module.
 */
export async function prepareProfileImage(file: File, kind: ProfileImageKind): Promise<Blob> {
  if (!(ACCEPTED_IMAGE_TYPES as readonly string[]).includes(file.type)) {
    throw new ProfileImageRejected("Choose a JPEG, PNG or WebP image.");
  }
  if (file.size > MAX_SOURCE_BYTES) {
    throw new ProfileImageRejected("That image is larger than 20 MB. Choose a smaller one.");
  }

  let bitmap: ImageBitmap;
  try {
    bitmap = await createImageBitmap(file, { imageOrientation: "from-image" });
  } catch {
    throw new ProfileImageRejected("That image couldn't be read. Try another file.");
  }

  try {
    const { width: maxWidth, height: maxHeight } = OUTPUT_SIZE[kind];
    const crop = centerCrop(bitmap.width, bitmap.height, maxWidth / maxHeight);
    const scale = Math.min(1, maxWidth / crop.width);
    const width = Math.max(1, Math.round(crop.width * scale));
    const height = Math.max(1, Math.round(crop.height * scale));

    const canvas = document.createElement("canvas");
    canvas.width = width;
    canvas.height = height;
    const context = canvas.getContext("2d");
    if (!context) throw new ProfileImageRejected("Your browser couldn't prepare the image. Try another browser.");
    context.drawImage(bitmap, crop.x, crop.y, crop.width, crop.height, 0, 0, width, height);

    return await new Promise<Blob>((resolve, reject) => {
      canvas.toBlob(
        (blob) => (blob ? resolve(blob) : reject(new ProfileImageRejected("Your browser couldn't prepare the image. Try another browser."))),
        "image/jpeg",
        JPEG_QUALITY,
      );
    });
  } finally {
    bitmap.close();
  }
}

/** The largest centered rectangle of the given aspect ratio (width / height) inside a width × height source. */
export function centerCrop(sourceWidth: number, sourceHeight: number, aspect: number): { x: number; y: number; width: number; height: number } {
  if (sourceWidth / sourceHeight > aspect) {
    const width = Math.round(sourceHeight * aspect);
    return { x: Math.round((sourceWidth - width) / 2), y: 0, width, height: sourceHeight };
  }
  const height = Math.round(sourceWidth / aspect);
  return { x: 0, y: Math.round((sourceHeight - height) / 2), width: sourceWidth, height };
}
