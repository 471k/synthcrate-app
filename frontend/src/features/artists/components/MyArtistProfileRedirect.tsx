import { Navigate } from "react-router-dom";
import { Loader2 } from "lucide-react";
import { useGetMyArtistQuery } from "../artistsApi";

// The signed-in artist's own profile. The template sent artists to a Today page and owners to a dashboard;
// both were removed with the tattoo domain in the extraction (2026-11-25), so the creator's home is their
// own profile until the risk-areas run builds a creator home.
export function MyArtistProfileRedirect() {
  const { data, isLoading, isError } = useGetMyArtistQuery();

  if (isLoading) {
    return (
      <div className="flex justify-center p-8" aria-busy="true" aria-label="Loading your profile">
        <Loader2 className="h-5 w-5 animate-spin text-muted-foreground" />
      </div>
    );
  }
  if (isError || !data) {
    return <p className="p-6 text-sm text-muted-foreground">You don&apos;t have a creator profile yet.</p>;
  }
  return <Navigate to={`/artists/${data.id}`} replace />;
}
