import { useEffect, useRef } from "react";

/**
 * A picked picture, drawn small from the file itself (D68). There is no object URL, so nothing goes into an address and
 * nothing has to be given back later. A file the browser can't read leaves the box empty.
 */
export function AttachmentThumbnail({ file }: { file: File }) {
  const canvasRef = useRef<HTMLCanvasElement>(null);

  useEffect(() => {
    let current = true;
    async function draw() {
      const bitmap = await createImageBitmap(file);
      const canvas = canvasRef.current;
      if (current && canvas) {
        const side = Math.min(bitmap.width, bitmap.height);
        canvas.getContext("2d")?.drawImage(bitmap, (bitmap.width - side) / 2, (bitmap.height - side) / 2, side, side, 0, 0, canvas.width, canvas.height);
      }
      bitmap.close();
    }
    draw().catch(() => undefined);
    return () => { current = false; };
  }, [file]);

  return <canvas ref={canvasRef} width={64} height={64} className="h-8 w-8 rounded bg-muted shrink-0" aria-hidden="true" />;
}
