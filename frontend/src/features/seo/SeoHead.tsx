import { useGetSeoPayloadQuery, type SeoPageType } from "./seoApi";
import { useSeoHead } from "./useSeoHead";

/**
 * Fetches a public page's SEO payload and applies it. Renders nothing; a failed fetch leaves the head untouched.
 * `robots` overrides the payload's value for a filtered view of the page (D50: a genre page's `?sub=` views).
 */
export function SeoHead({ type, slug, robots }: { type: SeoPageType; slug: string; robots?: string }) {
  const { data } = useGetSeoPayloadQuery({ type, slug }, { skip: !slug });
  useSeoHead(data, robots);
  return null;
}
