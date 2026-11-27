import { useState, type ReactNode } from "react";
import { HelpCircle, MessageSquareMore, MoreHorizontal } from "lucide-react";
import { Button } from "@/shared/components/ui/button";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger,
} from "@/shared/components/ui/dropdown-menu";
import { NotificationBell } from "@/features/notifications/components/NotificationBell";
import { HelpMenu, type HelpMenuTourProps } from "@/features/help/components/HelpMenu";
import { HEADER_MORE_TOUR_ID } from "@/features/help/tours/headerFold";

interface HeaderActionsProps {
  /** From useHeaderFold on the layout's header: the one value that decides both this and the tour. */
  folded: boolean;
  /** Creator and label manager: opens the layout's feedback dialog. */
  onFeedback?: () => void;
  /** The layout's tour wiring, passed through to HelpMenu. */
  help: HelpMenuTourProps;
  /** Stays outside the fold, before the notification bell (no layout passes one since the studio-invite bell went
   * with the studios; kept for a control that must never fold). */
  pinned?: ReactNode;
  userMenu: ReactNode;
}

/**
 * The header's right-hand controls (S05). Inline when there is room. When the header is too narrow for them
 * (useHeaderFold, measured in rem so 200% text folds), feedback and help go into one "More" menu (messages
 * went with the tattoo domain in the extraction, 2026-11-25). The notification bell and the account menu never fold: they are what
 * people reach for under pressure, and the bell carries unread state (Phi, 23 Nov).
 *
 * HelpMenu stays mounted either way: it owns the Help sheet and runs the tours, so it can't live inside a menu
 * that unmounts when it closes. Folded, it hides its own trigger and "Help" in the menu opens it.
 */
export function HeaderActions(props: HeaderActionsProps) {
  return <Actions {...props} />;
}

function Actions({
  folded, onFeedback, help, pinned, userMenu,
}: HeaderActionsProps) {
  const [helpOpen, setHelpOpen] = useState(false);

  // A menu holding only Help would be one control swapped for another: fold only when it saves something.
  const foldableCount = 1 + (onFeedback ? 1 : 0);
  const useMore = folded && foldableCount > 1;

  const moreLabel = "More: help and more";

  return (
    <div className="ml-auto flex items-center gap-1 sm:gap-3">
      {!useMore && onFeedback && (
        <Button
          variant="ghost" size="icon" className="h-8 w-8"
          onClick={onFeedback} title="Send feedback" aria-label="Send feedback"
        >
          <MessageSquareMore className="h-4 w-4" />
        </Button>
      )}
      <HelpMenu {...help} open={helpOpen} onOpenChange={setHelpOpen} showTrigger={!useMore} headerFolded={useMore} />
      {useMore && (
        <DropdownMenu>
          <DropdownMenuTrigger asChild>
            <Button
              variant="ghost" size="icon" className="relative h-8 w-8"
              aria-label={moreLabel} title="More" data-tour={HEADER_MORE_TOUR_ID}
            >
              <MoreHorizontal className="h-4 w-4" />
            </Button>
          </DropdownMenuTrigger>
          <DropdownMenuContent align="end" className="min-w-48">
            <DropdownMenuItem onSelect={() => setHelpOpen(true)}>
              <HelpCircle className="h-4 w-4" aria-hidden="true" />
              Help
            </DropdownMenuItem>
            {onFeedback && (
              <DropdownMenuItem onSelect={onFeedback}>
                <MessageSquareMore className="h-4 w-4" aria-hidden="true" />
                Send feedback
              </DropdownMenuItem>
            )}
          </DropdownMenuContent>
        </DropdownMenu>
      )}
      {pinned}
      <NotificationBell />
      {userMenu}
    </div>
  );
}
