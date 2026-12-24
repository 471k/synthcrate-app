import { toast } from "sonner";
import { SITE_URL } from "@/shared/constants/legalEntity";

/**
 * Sharing a track's public page: the browser's own share sheet where there is one (`canShare`), and copying the link.
 * Both say what happened when it isn't obvious. Used by a row's actions menu and by the track page (D64).
 */
export function useShareTrack({ title, slug }: { title: string; slug: string }) {
  const url = `${SITE_URL}/track/${slug}`;
  const canShare = typeof navigator !== "undefined" && typeof navigator.share === "function";

  async function share() {
    try {
      await navigator.share({ title, url });
    } catch (err) {
      if (err instanceof DOMException && err.name === "AbortError") return; // the person closed the share sheet
      toast.error("Couldn't share the track");
    }
  }

  async function copyLink() {
    try {
      await navigator.clipboard.writeText(url);
      toast.success("Link copied");
    } catch {
      toast.error("Couldn't copy the link");
    }
  }

  return { canShare, share, copyLink };
}
