import { useCallback, useEffect, useId, useState, type KeyboardEvent } from "react";
import Cropper, { type Area, type MediaSize, type Point, type Size } from "react-easy-crop";
// CE2 (D21): the library's stylesheet as a file, instead of the <style> tag it injects at runtime (an inline style the
// enforced CSP refuses); `disableAutomaticStylesInjection` below turns the injection off.
import "react-easy-crop/react-easy-crop.css";
import { ArrowDown, ArrowLeft, ArrowRight, ArrowUp } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import { Dialog, DialogContent, DialogDescription, DialogFooter, DialogHeader, DialogTitle } from "@/shared/components/ui/dialog";
import type { PixelArea } from "@/shared/utils/prepareImage";

const MIN_ZOOM = 1;
const MAX_ZOOM = 3;
const ZOOM_STEP = 0.1;
/** Keyboard and nudge-button moves, in screen pixels (D18 P5: 10, or 50 with Shift). */
const STEP = 10;
const BIG_STEP = 50;

export interface ImageCropDialogProps {
  file: File;
  /** Width / height of the crop: 1 for photos and covers, 4 for headers. */
  aspect: number;
  /** "round" shows a circle for profile photos; the output stays square. */
  shape?: "rect" | "round";
  title: string;
  /** Refuse a source whose shorter side is under this many pixels, with `tooSmallMessage`. */
  minSourcePx?: number;
  tooSmallMessage?: string;
  onConfirm: (area: PixelArea) => void;
  onCancel: () => void;
}

/** How far the image may move before the crop frame would leave it (react-easy-crop's own rule, rotation 0). */
function clampCrop(crop: Point, media: Size | null, cropSize: Size | null, zoom: number): Point {
  if (!media || !cropSize) return crop;
  const maxX = Math.max(0, (media.width * zoom - cropSize.width) / 2);
  const maxY = Math.max(0, (media.height * zoom - cropSize.height) / 2);
  return { x: Math.min(maxX, Math.max(-maxX, crop.x)), y: Math.min(maxY, Math.max(-maxY, crop.y)) };
}

/**
 * The crop dialog (PD35, D18 P5) for profile photos, headers and release covers: drag or use the keyboard to frame the
 * image, zoom with the slider or +/-, then "Use this crop". Returns the area in the source image's pixels; the caller
 * crops, resizes and re-encodes it (`prepareImage`). Lazy-loaded (CV9), so react-easy-crop stays out of the public
 * pages' bundle. Keyboard: with the crop area focused, arrow keys move the image by 10 px (Shift: 50 px), + and - zoom;
 * four visible buttons do the same moves for pointer-free use. A full-screen sheet below the `sm` breakpoint.
 */
export default function ImageCropDialog({
  file, aspect, shape = "rect", title, minSourcePx, tooSmallMessage, onConfirm, onCancel,
}: ImageCropDialogProps) {
  const instructionsId = useId();
  const zoomId = useId();
  const [src, setSrc] = useState<string | null>(null);
  const [crop, setCrop] = useState<Point>({ x: 0, y: 0 });
  const [zoom, setZoom] = useState(MIN_ZOOM);
  const [area, setArea] = useState<PixelArea | null>(null);
  const [media, setMedia] = useState<MediaSize | null>(null);
  const [cropSize, setCropSize] = useState<Size | null>(null);

  // A local preview of the picked file (not data fetching). Read as a data URL: unlike an object URL there is nothing to
  // revoke, so React's StrictMode double effect can't leave the cropper pointing at a revoked address.
  useEffect(() => {
    const reader = new FileReader();
    reader.onload = () => { if (typeof reader.result === "string") setSrc(reader.result); };
    reader.readAsDataURL(file);
    return () => reader.abort();
  }, [file]);

  const tooSmall = media !== null && minSourcePx !== undefined && Math.min(media.naturalWidth, media.naturalHeight) < minSourcePx;

  const move = useCallback((dx: number, dy: number) => {
    setCrop((current) => clampCrop({ x: current.x + dx, y: current.y + dy }, media, cropSize, zoom));
  }, [media, cropSize, zoom]);

  const changeZoom = useCallback((next: number) => {
    setZoom(Math.min(MAX_ZOOM, Math.max(MIN_ZOOM, Math.round(next * 100) / 100)));
  }, []);

  function onKeyDown(event: KeyboardEvent<HTMLDivElement>) {
    const step = event.shiftKey ? BIG_STEP : STEP;
    switch (event.key) {
      case "ArrowUp": move(0, -step); break;
      case "ArrowDown": move(0, step); break;
      case "ArrowLeft": move(-step, 0); break;
      case "ArrowRight": move(step, 0); break;
      case "+": case "=": changeZoom(zoom + ZOOM_STEP); break;
      case "-": case "_": changeZoom(zoom - ZOOM_STEP); break;
      default: return;
    }
    event.preventDefault();
    event.stopPropagation();
  }

  const onAreaChange = useCallback((_: Area, pixels: Area) => setArea(pixels), []);

  function reset() {
    setCrop({ x: 0, y: 0 });
    setZoom(MIN_ZOOM);
  }

  return (
    <Dialog open onOpenChange={(open) => { if (!open) onCancel(); }}>
      <DialogContent
        className="flex max-h-dvh flex-col max-sm:h-dvh max-sm:max-w-none max-sm:rounded-none max-sm:border-0 sm:max-w-xl"
        aria-describedby={instructionsId}
      >
        <DialogHeader>
          <DialogTitle>{title}</DialogTitle>
          <DialogDescription id={instructionsId}>
            Drag the image or use the arrow keys to frame it, and zoom with the slider or the + and - keys.
          </DialogDescription>
        </DialogHeader>

        <div
          role="group"
          aria-label="Crop area"
          aria-describedby={instructionsId}
          tabIndex={0}
          onKeyDown={onKeyDown}
          className="relative min-h-64 flex-1 overflow-hidden rounded-md bg-muted focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring sm:h-80 sm:flex-none"
        >
          {src && (
            <Cropper
              image={src}
              crop={crop}
              zoom={zoom}
              minZoom={MIN_ZOOM}
              maxZoom={MAX_ZOOM}
              aspect={aspect}
              cropShape={shape}
              showGrid={shape === "rect"}
              onCropChange={setCrop}
              onZoomChange={changeZoom}
              onCropAreaChange={onAreaChange}
              onCropComplete={onAreaChange}
              onMediaLoaded={setMedia}
              onCropSizeChange={setCropSize}
              keyboardStep={STEP}
              // One keyboard stop: the labelled "Crop area" group above takes the keys, so the library's own frame
              // (a role-less div, where a label isn't allowed) is taken out of the tab order.
              cropperProps={{ tabIndex: -1 }}
              disableAutomaticStylesInjection
              mediaProps={{ alt: "The image you picked" }}
            />
          )}
        </div>

        <div className="flex flex-wrap items-center gap-3">
          <label htmlFor={zoomId} className="text-sm font-medium">Zoom</label>
          <input
            id={zoomId}
            type="range"
            min={MIN_ZOOM}
            max={MAX_ZOOM}
            step={0.01}
            value={zoom}
            onChange={(e) => changeZoom(Number(e.target.value))}
            className="min-h-11 flex-1 accent-primary"
          />
          <div className="flex gap-1" role="group" aria-label="Move the image">
            <Button type="button" variant="outline" size="icon" className="h-11 w-11" aria-label="Move up" onClick={() => move(0, -STEP)}>
              <ArrowUp className="h-4 w-4" aria-hidden="true" />
            </Button>
            <Button type="button" variant="outline" size="icon" className="h-11 w-11" aria-label="Move down" onClick={() => move(0, STEP)}>
              <ArrowDown className="h-4 w-4" aria-hidden="true" />
            </Button>
            <Button type="button" variant="outline" size="icon" className="h-11 w-11" aria-label="Move left" onClick={() => move(-STEP, 0)}>
              <ArrowLeft className="h-4 w-4" aria-hidden="true" />
            </Button>
            <Button type="button" variant="outline" size="icon" className="h-11 w-11" aria-label="Move right" onClick={() => move(STEP, 0)}>
              <ArrowRight className="h-4 w-4" aria-hidden="true" />
            </Button>
          </div>
        </div>

        {tooSmall && (
          <p className="text-sm text-destructive-text" role="alert">
            {tooSmallMessage ?? `This image is too small. Use at least ${minSourcePx}×${minSourcePx} pixels.`}
          </p>
        )}

        <DialogFooter className="gap-2">
          <Button type="button" variant="ghost" className="min-h-11" onClick={reset}>Reset</Button>
          <Button type="button" variant="outline" className="min-h-11" onClick={onCancel}>Cancel</Button>
          <Button type="button" className="min-h-11" disabled={!area || tooSmall} onClick={() => { if (area) onConfirm(area); }}>
            Use this crop
          </Button>
        </DialogFooter>
      </DialogContent>
    </Dialog>
  );
}
