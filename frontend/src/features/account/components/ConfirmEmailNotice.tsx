import { MailWarning } from "lucide-react";
import { cn } from "@/shared/utils/cn";
import { CONFIRM_EMAIL_REASON, useRecheckOnReturn } from "../useEmailUnconfirmed";
import { SendConfirmationLink } from "./SendConfirmationLink";

/**
 * D68 (PD191, SE11): "confirm your email", with a button that sends the link again. Across the top of a creator's pages, and
 * inside the Account page's card (`inCard`) for everyone. The page that shows it decides whether it is needed, and it goes away
 * by itself when the link was opened in another tab.
 */
export function ConfirmEmailNotice({ inCard = false }: { inCard?: boolean }) {
  useRecheckOnReturn();
  return (
    <section
      aria-label="Confirm your email"
      className={cn(
        "border-warning-text/30 bg-warning-text/10 px-4 text-sm text-warning-text",
        inCard ? "rounded-lg border py-3" : "border-b py-2.5",
      )}
    >
      <div className={cn("flex gap-3", inCard ? "flex-col" : "flex-col sm:flex-row sm:items-start")}>
        <p className={cn("flex items-start gap-3", !inCard && "flex-1 sm:min-h-11 sm:items-center")}>
          <MailWarning className="mt-0.5 h-4 w-4 shrink-0 sm:mt-0" aria-hidden="true" />
          {CONFIRM_EMAIL_REASON}
        </p>
        <SendConfirmationLink className={inCard ? undefined : "sm:max-w-sm"} />
      </div>
    </section>
  );
}
