import { useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2, Trash2 } from "lucide-react";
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
import { useDeleteMyAccountMutation } from "../accountApi";

// Mirrors DeleteMyAccountValidator: a password, at most 200 characters.
const schema = z.object({
  password: z.string().min(1, "Enter your password to confirm.").max(200, "That's too long."),
});

type FormValues = z.infer<typeof schema>;

function errorMessage(error: unknown): string {
  if (typeof error === "object" && error !== null && "data" in error) {
    const data = (error as { data?: { message?: unknown } }).data;
    if (data && typeof data.message === "string") return data.message;
  }
  return "Your account could not be deleted. Please try again.";
}

/**
 * Deletes the caller's own account (risk-areas P1.7). What goes and what stays is spelled out before the
 * confirmation step: a creator's published tracks, releases and profile stay public, detached from the account.
 */
export function DeleteAccountPage() {
  const dispatch = useDispatch();
  const navigate = useNavigate();
  const [deleteMyAccount, { isLoading, error }] = useDeleteMyAccountMutation();
  const [confirmOpen, setConfirmOpen] = useState(false);
  const {
    register,
    handleSubmit,
    getValues,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(schema), mode: "onTouched" });

  async function confirmDelete() {
    setConfirmOpen(false);
    const result = await deleteMyAccount({ password: getValues("password") });
    if (!("error" in result)) {
      dispatch(logout());
      navigate("/", { replace: true });
    }
  }

  return (
    <div className="min-h-screen bg-background">
      <header className="flex items-center gap-3 px-6 py-3 border-b bg-background sticky top-0 z-10">
        <Trash2 className="h-5 w-5" aria-hidden="true" />
        <h1 className="font-semibold tracking-tight text-base">Delete account</h1>
      </header>

      <main className="max-w-md mx-auto px-4 py-8">
        <Card>
          <CardHeader>
            <CardTitle className="text-base">What happens when you delete your account</CardTitle>
          </CardHeader>
          <CardContent className="space-y-4">
            <ul className="list-disc pl-5 text-sm space-y-1 text-muted-foreground">
              <li>You can no longer sign in, and your saved images, tour progress and notifications are deleted.</li>
              <li>If you are a creator, your published tracks, releases and profile stay public, under the same name.</li>
              <li>Reviews and reports you wrote stay, without your name.</li>
            </ul>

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
          </CardContent>
        </Card>
      </main>

      <AlertDialog open={confirmOpen} onOpenChange={setConfirmOpen}>
        <AlertDialogContent>
          <AlertDialogHeader>
            <AlertDialogTitle>Delete your account?</AlertDialogTitle>
            <AlertDialogDescription>
              This can't be undone. You will be signed out and won't be able to sign in again.
            </AlertDialogDescription>
          </AlertDialogHeader>
          <AlertDialogFooter>
            <AlertDialogCancel>Keep my account</AlertDialogCancel>
            <AlertDialogAction onClick={confirmDelete}>Delete permanently</AlertDialogAction>
          </AlertDialogFooter>
        </AlertDialogContent>
      </AlertDialog>
    </div>
  );
}
