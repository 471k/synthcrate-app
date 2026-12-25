import { ChevronRight, KeyRound, Mail, Trash2, UserRound } from "lucide-react";
import type { ReactNode } from "react";
import { Link } from "react-router-dom";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { useGetMyAccountQuery, type MyAccount, type SignInMethod } from "../accountApi";
import { AccountLoadError, AccountLoading } from "./AccountLoadState";
import { ConfirmEmailNotice } from "./ConfirmEmailNotice";
import { YourDevicesCard } from "./YourDevicesCard";

const METHOD_LABELS: Record<SignInMethod, string> = {
  password: "Email and password",
  google: "Google",
  apple: "Apple",
};

/** How the account signs in, in words. An account created before sign-in methods were recorded lists none. */
function SignInMethods({ account }: { account: MyAccount }) {
  if (account.signInMethods.length === 0) {
    return <p className="text-sm">Google or Apple, the one you signed up with.</p>;
  }
  return (
    <ul className="text-sm space-y-0.5">
      {account.signInMethods.map((method) => (
        <li key={method}>{METHOD_LABELS[method]}</li>
      ))}
    </ul>
  );
}

function ActionLink({ to, icon, title, hint }: { to: string; icon: ReactNode; title: string; hint: string }) {
  return (
    <li>
      <Link
        to={to}
        className="flex items-center gap-3 min-h-11 rounded-md px-3 py-2 -mx-3 hover:bg-muted transition-colors focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
      >
        {icon}
        <span className="flex-1 min-w-0">
          <span className="block text-sm font-medium">{title}</span>
          <span className="block text-xs text-muted-foreground">{hint}</span>
        </span>
        <ChevronRight className="h-4 w-4 text-muted-foreground shrink-0" aria-hidden="true" />
      </Link>
    </li>
  );
}

const ICON = "h-4 w-4 text-muted-foreground shrink-0";

/**
 * D51 (AS8): the Account page, for every role. The account's email, how it signs in, and the three account actions.
 * An account without a password (Google or Apple sign-up) is offered "Set a password" where the others have
 * "Change password". D68 adds the devices signed in to the account, and the notice while its email isn't confirmed.
 */
export function AccountPage() {
  const { data: account, isLoading, isError, refetch } = useGetMyAccountQuery();

  return (
    <div className="min-h-screen bg-background">
      <header className="flex items-center gap-3 px-6 py-3 border-b bg-background sticky top-0 z-10">
        <UserRound className="h-5 w-5" aria-hidden="true" />
        <h1 className="font-display text-base font-bold tracking-tight">Account</h1>
      </header>

      <main className="max-w-md mx-auto px-4 py-8 space-y-4">
        <Card>
          <CardHeader>
            <CardTitle className="text-base">Your account</CardTitle>
          </CardHeader>
          <CardContent>
            {isLoading && <AccountLoading />}
            {isError && <AccountLoadError onRetry={() => void refetch()} />}
            {account && (
              <dl className="space-y-4">
                <div>
                  <dt className="text-xs text-muted-foreground">Email</dt>
                  <dd className="text-sm break-all">{account.email}</dd>
                  {account.emailConfirmed === false && <dd className="mt-2"><ConfirmEmailNotice inCard /></dd>}
                </div>
                <div>
                  <dt className="text-xs text-muted-foreground">How you sign in</dt>
                  <dd>
                    <SignInMethods account={account} />
                  </dd>
                </div>
              </dl>
            )}
          </CardContent>
        </Card>

        {account && (
          <Card>
            <CardHeader>
              <CardTitle className="text-base">Manage your account</CardTitle>
            </CardHeader>
            <CardContent>
              <nav aria-label="Manage your account">
              <ul className="space-y-1">
                <ActionLink
                  to="/account/change-email"
                  icon={<Mail className={ICON} aria-hidden="true" />}
                  title="Change email"
                  hint="The change takes effect when you confirm it from the new address."
                />
                {account.hasPassword ? (
                  <ActionLink
                    to="/account/change-password"
                    icon={<KeyRound className={ICON} aria-hidden="true" />}
                    title="Change password"
                    hint="You need your current password."
                  />
                ) : (
                  <ActionLink
                    to="/account/set-password"
                    icon={<KeyRound className={ICON} aria-hidden="true" />}
                    title="Set a password"
                    hint="So you can also sign in with your email and a password."
                  />
                )}
                <ActionLink
                  to="/account/delete"
                  icon={<Trash2 className={ICON} aria-hidden="true" />}
                  title="Delete account"
                  hint="See what is deleted and what stays before you decide."
                />
              </ul>
              </nav>
            </CardContent>
          </Card>
        )}

        <YourDevicesCard />
      </main>
    </div>
  );
}
