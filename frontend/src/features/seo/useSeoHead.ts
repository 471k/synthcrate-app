import { useEffect } from "react";
import type { SeoPayload } from "./seoApi";

const ATTR = "data-seo-head";

/**
 * Applies an SEO payload to the document head (risk-areas P6.2): title, description, robots, canonical, Open Graph,
 * Twitter card and the JSON-LD script. The crawler shell renders the same payload, so what a crawler reads equals
 * what the SPA shows. The JSON-LD arrives already escaped by the server (`</script>` cannot break out).
 */
export function useSeoHead(payload: SeoPayload | undefined): void {
  useEffect(() => {
    if (!payload) return;
    const previousTitle = document.title;
    document.querySelectorAll(`[${ATTR}]`).forEach((el) => el.remove());

    function add(tag: "meta" | "link" | "script", attrs: Record<string, string>, text?: string): void {
      const el = document.createElement(tag);
      Object.entries(attrs).forEach(([k, v]) => el.setAttribute(k, v));
      el.setAttribute(ATTR, "1");
      if (text !== undefined) el.textContent = text;
      document.head.appendChild(el);
    }

    document.title = payload.title;
    add("meta", { name: "description", content: payload.description });
    add("meta", { name: "robots", content: payload.robots });
    add("link", { rel: "canonical", href: payload.canonical });
    add("meta", { property: "og:type", content: payload.og.type });
    add("meta", { property: "og:site_name", content: "SynthCrate" });
    add("meta", { property: "og:title", content: payload.og.title });
    add("meta", { property: "og:description", content: payload.og.description });
    add("meta", { property: "og:url", content: payload.og.url });
    add("meta", { property: "og:image", content: payload.og.image });
    if (payload.og.audio) add("meta", { property: "og:audio", content: payload.og.audio });
    add("meta", { name: "twitter:card", content: "summary_large_image" });
    add("meta", { name: "twitter:title", content: payload.og.title });
    add("meta", { name: "twitter:description", content: payload.og.description });
    add("meta", { name: "twitter:image", content: payload.og.image });
    add("script", { type: "application/ld+json" }, payload.jsonLd);

    return () => {
      document.title = previousTitle;
      document.querySelectorAll(`[${ATTR}]`).forEach((el) => el.remove());
    };
  }, [payload]);
}
