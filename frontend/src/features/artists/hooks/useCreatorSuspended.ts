import { useGetMyArtistQuery } from "../artistsApi";

/**
 * SF4 (D29): whether the signed-in creator is suspended, from the owner-only `isSuspended` on GET /artists/me (SF3;
 * every other read leaves it null). Shares the layout's cached read, so it costs no extra request. `skip` for pages
 * that aren't the creator's own (an admin on someone's profile).
 */
export function useCreatorSuspended(options?: { skip?: boolean }): boolean {
  const { data } = useGetMyArtistQuery(undefined, { skip: options?.skip ?? false });
  return data?.isSuspended === true;
}
