import { useResendVerificationEmailMutation } from "@/features/auth/authApi";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { Button } from "@/shared/components/ui/button";
import { cn } from "@/shared/utils/cn";

/** Sends the link that confirms the signed-in account's email once more, and says how that went (D68, SE11). */
export function SendConfirmationLink({ className, buttonClassName }: { className?: string; buttonClassName?: string }) {
  const [send, { isLoading, isSuccess, error }] = useResendVerificationEmailMutation();
  const tooMany = error !== undefined && "status" in error && error.status === 429;

  return (
    <div className={cn("space-y-2", className)}>
      <Button type="button" variant="outline" className={cn("min-h-11", buttonClassName)} loading={isLoading} onClick={() => void send()}>
        Send the link again
      </Button>
      {error !== undefined && (
        <p role="alert">
          {tooMany
            ? "You've asked for the link several times. Wait an hour, then try again."
            : "The link could not be sent. Try again in a few minutes."}
        </p>
      )}
      <LiveAnnouncement>
        {isSuccess ? "Sent. Open the link in the email within an hour. Not there? Check your spam folder." : null}
      </LiveAnnouncement>
    </div>
  );
}
