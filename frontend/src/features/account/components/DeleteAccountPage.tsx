import { useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2, Trash2 } from "lucide-react";
import { flushSync } from "react-dom";
import { useForm } from "react-hook-form";
import { useDispatch } from "react-redux";
import { useNavigate } from "react-router-dom";
import { z } from "zod";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { PasswordInput } from "@/shared/components/ui/password-input";
import {
  AlertDialog,
  AlertDialogAction,
  AlertDialogCancel,
  AlertDialogContent,
  AlertDialogDescription,
  AlertDialogFooter,
  AlertDialogHeader,
  AlertDialogTitle,
} from "@/shared/components/ui/alert-dialog";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { logout } from "@/features/auth/authSlice";
import { useDeleteMyAccountMutation, useGetMyAccountQuery, type DeleteMyAccountRequest, type MyAccount } from "../accountApi";
import { proofErrorMessage, proofWasRefused, useAccountProof } from "../accountProof";
import { AccountLoadError, AccountLoading } from "./AccountLoadState";
import { PasswordlessProofStep } from "./PasswordlessProofStep";

// Mirrors DeleteMyAccountValidator: a password, at most 200 characters.
const schema = z.object({
  password: z.string().min(1, "Enter your password to confirm.").max(200, "That's too long."),
});

type FormValues = z.infer<typeof schema>;

const DELETE_FAILED = "Your account could not be deleted. Please try again.";

function errorMessage(error: unknown): string {
  if (typeof error === "object" && error !== null && "data" in error) {
    const data = (error as { data?: { message?: unknown } }).data;
    if (data && typeof data.message === "string") return data.message;
  }
  return DELETE_FAILED;
}

/** The last step, the same for every account: nothing is deleted until this dialog is confirmed. */
function ConfirmDeleteDialog({ open, onOpenChange, onConfirm }: { open: boolean; onOpenChange: (open: boolean) => void; onConfirm: () => void }) {
  return (
    <AlertDialog open={open} onOpenChange={onOpenChange}>
      <AlertDialogContent>
        <AlertDialogHeader>
          <AlertDialogTitle>Delete your account?</AlertDialogTitle>
          <AlertDialogDescription>
            This can't be undone. You will be signed out and won't be able to sign in again.
          </AlertDialogDescription>
        </AlertDialogHeader>
        <AlertDialogFooter>
          <AlertDialogCancel>Keep my account</AlertDialogCancel>
          <AlertDialogAction onClick={onConfirm}>Delete permanently</AlertDialogAction>
        </AlertDialogFooter>
      </AlertDialogContent>
    </AlertDialog>
  );
}

/** Sends the deletion and, once it went through, signs the person out and takes them home. */
function useDeleteAndSignOut() {
  const dispatch = useDispatch();
  const navigate = useNavigate();
  const [deleteMyAccount, state] = useDeleteMyAccountMutation();

  async function send(request: DeleteMyAccountRequest): Promise<unknown> {
    const result = await deleteMyAccount(request);
    if ("error" in result) return result.error;
    // The account is gone, so sign out first, whatever happens to the navigation. This page is behind the account guard,
    // which answers a sign-out with its own redirect to the sign-in page. `flushSync` makes it do that now, so the way
    // home starts after it and replaces it. (Going home first doesn't work: React Router's promise resolves before the
    // home page is on screen, so the guard was still there to see the sign-out, and its redirect came last.)
    flushSync(() => { dispatch(logout()); });
    await navigate("/", { replace: true });
    return null;
  }

  return { send, isLoading: state.isLoading, error: state.error };
}

/** An account with a password: its password confirms, as before D51. */
function DeleteWithPassword() {
  const { send, isLoading, error } = useDeleteAndSignOut();
  const [confirmOpen, setConfirmOpen] = useState(false);
  const {
    register,
    handleSubmit,
    getValues,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(schema), mode: "onTouched" });

  async function confirmDelete() {
    setConfirmOpen(false);
    await send({ password: getValues("password") });
  }

  return (
    <>
      <form onSubmit={handleSubmit(() => setConfirmOpen(true))} className="space-y-4" noValidate>
        <div className="space-y-1.5">
          <Label htmlFor="deletePassword">Your password</Label>
          <PasswordInput
            id="deletePassword"
            autoComplete="current-password"
            {...register("password")}
            aria-invalid={!!errors.password}
            aria-describedby={errors.password ? "delete-pw-err" : undefined}
          />
          {errors.password && (
            <p id="delete-pw-err" className="text-xs text-destructive-text" role="alert">
              {errors.password.message}
            </p>
          )}
        </div>

        {error && (
          <p className="text-sm text-destructive-text" role="alert">
            {errorMessage(error)}
          </p>
        )}

        <Button type="submit" variant="destructive" className="w-full min-h-11" disabled={isLoading}>
          {isLoading ? <Loader2 className="h-4 w-4 animate-spin mr-2 motion-reduce:animate-none" aria-hidden="true" /> : null}
          Delete my account
        </Button>
      </form>
      <LiveAnnouncement message={isLoading ? "Deleting your account" : ""} />
      <ConfirmDeleteDialog open={confirmOpen} onOpenChange={setConfirmOpen} onConfirm={confirmDelete} />
    </>
  );
}

/**
 * D51 (AS5): an account without a password (Google or Apple sign-up) confirms with a Google re-sign-in or the link we
 * email, then gets the same final dialog. A refused confirmation is spent: the person confirms again.
 */
function DeleteWithoutPassword({ account }: { account: MyAccount }) {
  const { send, isLoading } = useDeleteAndSignOut();
  const { proof, method, acceptGoogleToken, clear } = useAccountProof();
  const [refusal, setRefusal] = useState<string | null>(null);
  const [confirmOpen, setConfirmOpen] = useState(false);

  async function confirmDelete() {
    setConfirmOpen(false);
    if (!proof) return;
    const error = await send(proof);
    if (!error) return;
    setRefusal(proofErrorMessage(error, DELETE_FAILED));
    if (proofWasRefused(error)) clear();
  }

  if (!proof) {
    return (
      <PasswordlessProofStep
        action="delete-account"
        signInMethods={account.signInMethods}
        error={refusal}
        onGoogleToken={(idToken) => {
          setRefusal(null);
          acceptGoogleToken(idToken);
        }}
      />
    );
  }

  return (
    <div className="space-y-4">
      <p className="text-sm" role="status">
        {method === "google"
          ? "Confirmed with Google. Finish within 5 minutes."
          : "You opened the link from your email."}
      </p>

      {refusal && (
        <p className="text-sm text-destructive-text" role="alert">
          {refusal}
        </p>
      )}

      <Button type="button" variant="destructive" className="w-full min-h-11" disabled={isLoading} onClick={() => setConfirmOpen(true)}>
        {isLoading ? <Loader2 className="h-4 w-4 animate-spin mr-2 motion-reduce:animate-none" aria-hidden="true" /> : null}
        Delete my account
      </Button>
      <LiveAnnouncement message={isLoading ? "Deleting your account" : ""} />
      <ConfirmDeleteDialog open={confirmOpen} onOpenChange={setConfirmOpen} onConfirm={confirmDelete} />
    </div>
  );
}

/**
 * Deletes the caller's own account (risk-areas P1.7). What goes and what stays is spelled out before the
 * confirmation step: a creator's published tracks, releases and profile stay public, detached from the account.
 * D51: the confirmation depends on whether the account has a password.
 */
export function DeleteAccountPage() {
  const { data: account, isLoading, isError, refetch } = useGetMyAccountQuery();

  return (
    <div className="min-h-screen bg-background">
      <header className="flex items-center gap-3 px-6 py-3 border-b bg-background sticky top-0 z-10">
        <Trash2 className="h-5 w-5" aria-hidden="true" />
        <h1 className="font-display text-base font-bold tracking-tight">Delete account</h1>
      </header>

      <main className="max-w-md mx-auto px-4 py-8">
        <Card>
          <CardHeader>
            <CardTitle className="text-base">What happens when you delete your account</CardTitle>
          </CardHeader>
          <CardContent className="space-y-4">
            <ul className="list-disc pl-5 text-sm space-y-1 text-muted-foreground">
              <li>You can no longer sign in, and your tour progress and notifications are deleted.</li>
              <li>If you are a creator, your published tracks, releases and profile stay public, under the same name.</li>
              <li>Reviews and reports you wrote stay, without your name.</li>
            </ul>

            {isLoading && <AccountLoading />}
            {isError && <AccountLoadError onRetry={() => void refetch()} />}
            {account && (account.hasPassword ? <DeleteWithPassword /> : <DeleteWithoutPassword account={account} />)}
          </CardContent>
        </Card>
      </main>
    </div>
  );
}
