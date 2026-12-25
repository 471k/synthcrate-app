import { useEmailUnconfirmed } from "../useEmailUnconfirmed";
import { ConfirmEmailNotice } from "./ConfirmEmailNotice";

/** The notice across the top of a creator's pages, while the server says the email isn't confirmed (D68, SE11). */
export function UnconfirmedEmailNotice() {
  return useEmailUnconfirmed() ? <ConfirmEmailNotice /> : null;
}
