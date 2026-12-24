import { Link, useParams } from "react-router-dom";
import { CreatorQuotaAdminPanel } from "./CreatorQuotaAdminPanel";
import { CreatorSuspensionPanel } from "@/features/moderation/components/CreatorSuspensionPanel";

/** Admin: one creator's upload limits (risk-areas P3.5) and suspension (P5), reached from the creator's profile page. */
export function CreatorQuotaAdminPage() {
  const { artistId = "" } = useParams<{ artistId: string }>();
  return (
    <div className="mx-auto max-w-2xl space-y-4 px-4 py-8">
      <p><Link to={`/artists/${artistId}`} className="text-sm underline">← Creator profile</Link></p>
      <h1 className="font-display text-xl font-bold tracking-tight">Creator limits and suspension</h1>
      <CreatorQuotaAdminPanel artistId={artistId} />
      <CreatorSuspensionPanel artistId={artistId} />
    </div>
  );
}
