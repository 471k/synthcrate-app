import { useGetSeoPayloadQuery, type SeoPageType } from "./seoApi";
import { useSeoHead } from "./useSeoHead";

/** Fetches a public page's SEO payload and applies it. Renders nothing; a failed fetch leaves the head untouched. */
export function SeoHead({ type, slug }: { type: SeoPageType; slug: string }) {
  const { data } = useGetSeoPayloadQuery({ type, slug }, { skip: !slug });
  useSeoHead(data);
  return null;
}
