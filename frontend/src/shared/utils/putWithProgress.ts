/**
 * PUTs a file to a presigned storage URL with upload progress; resolves false when cancelled through `signal`.
 * Not data fetching: a user action (the audio upload, risk-areas P3.5, and the profile images, D16), so it is plain
 * XHR (fetch has no upload progress) rather than RTK Query.
 */
export function putWithProgress(
  url: string,
  body: Blob,
  contentType: string,
  onProgress: (pct: number) => void,
  signal: AbortSignal,
): Promise<boolean> {
  return new Promise((resolve, reject) => {
    const xhr = new XMLHttpRequest();
    xhr.open("PUT", url);
    xhr.setRequestHeader("Content-Type", contentType);
    xhr.upload.onprogress = (e) => { if (e.lengthComputable) onProgress(Math.round((e.loaded / e.total) * 100)); };
    xhr.onload = () => (xhr.status >= 200 && xhr.status < 300 ? resolve(true) : reject(new Error("upload failed")));
    xhr.onerror = () => reject(new Error("upload failed"));
    xhr.onabort = () => resolve(false);
    signal.addEventListener("abort", () => xhr.abort());
    xhr.send(body);
  });
}
