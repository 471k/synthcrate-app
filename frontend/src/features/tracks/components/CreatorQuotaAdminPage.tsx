import { Link, useParams } from "react-router-dom";
import { CreatorQuotaAdminPanel } from "./CreatorQuotaAdminPanel";

/** Admin: one creator's upload limits (risk-areas P3.5), reached from the creator's profile page. */
export function CreatorQuotaAdminPage() {
  const { artistId = "" } = useParams<{ artistId: string }>();
  return (
    <div className="mx-auto max-w-2xl space-y-4 px-4 py-8">
      <p><Link to={`/artists/${artistId}`} className="text-sm underline">← Creator profile</Link></p>
      <h1 className="text-xl font-semibold">Creator upload limits</h1>
      <CreatorQuotaAdminPanel artistId={artistId} />
    </div>
  );
}
