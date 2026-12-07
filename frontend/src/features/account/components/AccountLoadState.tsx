import { Loader2 } from "lucide-react";
import { Button } from "@/shared/components/ui/button";

/** Shown while the account's details (GET account/me) load: the account pages branch on whether it has a password. */
export function AccountLoading() {
  return (
    <div role="status" className="flex items-center gap-2 text-sm text-muted-foreground py-2">
      <Loader2 className="h-4 w-4 animate-spin motion-reduce:animate-none" aria-hidden="true" />
      Loading your account
    </div>
  );
}

export function AccountLoadError({ onRetry }: { onRetry: () => void }) {
  return (
    <div className="space-y-3">
      <p className="text-sm text-destructive-text" role="alert">
        We couldn't load your account. Check your connection and try again.
      </p>
      <Button type="button" variant="outline" className="min-h-11" onClick={onRetry}>
        Try again
      </Button>
    </div>
  );
}
