import { useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { KeyRound, Loader2 } from "lucide-react";
import { useForm, useWatch } from "react-hook-form";
import { Link } from "react-router-dom";
import { z } from "zod";
import { Button } from "@/shared/components/ui/button";
import { Label } from "@/shared/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { FieldHint } from "@/shared/components/ui/field-hint";
import { PasswordInput } from "@/shared/components/ui/password-input";
import { PasswordMatchIndicator } from "@/shared/components/ui/password-match-indicator";
import { LiveAnnouncement } from "@/shared/components/LiveAnnouncement";
import { useGetMyAccountQuery, useSetPasswordMutation, type MyAccount } from "../accountApi";
import { proofErrorMessage, proofWasRefused, useAccountProof } from "../accountProof";
import { AccountLoadError, AccountLoading } from "./AccountLoadState";
import { PasswordlessProofStep } from "./PasswordlessProofStep";

// The same rules as the Change password page; the server's password policy has the last word.
const schema = z
  .object({
    newPassword: z
      .string()
      .min(8, "At least 8 characters")
      .max(200, "That's too long.")
      .regex(/[A-Z]/, "Needs uppercase")
      .regex(/[a-z]/, "Needs lowercase")
      .regex(/[0-9]/, "Needs a digit"),
    confirmPassword: z.string().min(1, "Required"),
  })
  .refine((d) => d.newPassword === d.confirmPassword, {
    message: "Passwords do not match",
    path: ["confirmPassword"],
  });

type FormValues = z.infer<typeof schema>;

const SET_FAILED = "We couldn't set your password. Please try again.";

function PasswordIsSet() {
  return (
    <div className="space-y-3 text-sm">
      <p role="status">Your password is set. You can now sign in with your email and this password, as well as the way you did before.</p>
      <Link to="/account" className="underline underline-offset-4">
        Back to Account
      </Link>
    </div>
  );
}

function AlreadyHasPassword() {
  return (
    <div className="space-y-3 text-sm">
      <p>Your account already has a password.</p>
      <Link to="/account/change-password" className="underline underline-offset-4">
        Change password
      </Link>
    </div>
  );
}

function SetPasswordForm({ account, onDone }: { account: MyAccount; onDone: () => void }) {
  const [setPassword, { isLoading }] = useSetPasswordMutation();
  const { proof, method, acceptGoogleToken, clear } = useAccountProof();
  const [refusal, setRefusal] = useState<string | null>(null);

  const {
    register,
    handleSubmit,
    control,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(schema), mode: "onTouched" });

  const newPassword = useWatch({ control, name: "newPassword" });
  const confirmPassword = useWatch({ control, name: "confirmPassword" });

  async function onSubmit(values: FormValues) {
    if (!proof) return;
    setRefusal(null);
    const result = await setPassword({ newPassword: values.newPassword, ...proof });
    if (!("error" in result)) {
      clear();
      onDone();
      return;
    }
    setRefusal(proofErrorMessage(result.error, SET_FAILED));
    if (proofWasRefused(result.error)) clear();
  }

  if (!proof) {
    return (
      <PasswordlessProofStep
        action="set-password"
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
    <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
      <p className="text-sm" role="status">
        {method === "google"
          ? "Confirmed with Google. Finish within 5 minutes."
          : "You opened the link from your email."}
      </p>

      <div className="space-y-1.5">
        <Label htmlFor="newPassword">New password</Label>
        <PasswordInput
          id="newPassword"
          autoComplete="new-password"
          {...register("newPassword")}
          aria-invalid={!!errors.newPassword}
          aria-describedby={errors.newPassword ? "new-pw-err" : undefined}
        />
        <FieldHint>At least 8 characters, with an uppercase letter, a lowercase letter, and a number.</FieldHint>
        {errors.newPassword && (
          <p id="new-pw-err" className="text-xs text-destructive-text" role="alert">
            {errors.newPassword.message}
          </p>
        )}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="confirmPassword">Confirm new password</Label>
        <PasswordInput
          id="confirmPassword"
          autoComplete="new-password"
          {...register("confirmPassword")}
          aria-invalid={!!errors.confirmPassword}
          aria-describedby={errors.confirmPassword ? "confirm-pw-err" : undefined}
        />
        <PasswordMatchIndicator password={newPassword ?? ""} confirm={confirmPassword ?? ""} />
        {errors.confirmPassword && (
          <p id="confirm-pw-err" className="text-xs text-destructive-text" role="alert">
            {errors.confirmPassword.message}
          </p>
        )}
      </div>

      {refusal && (
        <p className="text-sm text-destructive-text" role="alert">
          {refusal}
        </p>
      )}

      <Button type="submit" className="w-full min-h-11" disabled={isLoading}>
        {isLoading ? <Loader2 className="h-4 w-4 animate-spin mr-2 motion-reduce:animate-none" aria-hidden="true" /> : null}
        Set password
      </Button>
      <LiveAnnouncement message={isLoading ? "Setting your password" : ""} />
    </form>
  );
}

/**
 * D51 (AS7): "Set a password", for an account that signs in with Google or Apple and has none. Confirm with a Google
 * re-sign-in or the emailed link, then choose the password; the other sign-in method keeps working.
 */
export function SetPasswordPage() {
  const { data: account, isLoading, isError, refetch } = useGetMyAccountQuery();
  // The account is read again once the password is set, and then says it has one. Without this, that answer would
  // swap the success message for "your account already has a password".
  const [done, setDone] = useState(false);

  return (
    <div className="min-h-screen bg-background">
      <header className="flex items-center gap-3 px-6 py-3 border-b bg-background sticky top-0 z-10">
        <KeyRound className="h-5 w-5" aria-hidden="true" />
        <h1 className="font-display text-base font-bold tracking-tight">Set a password</h1>
      </header>

      <main className="max-w-md mx-auto px-4 py-8">
        <Card>
          <CardHeader>
            <CardTitle className="text-base">Add a password to your account</CardTitle>
          </CardHeader>
          <CardContent>
            {done ? (
              <PasswordIsSet />
            ) : (
              <>
                {isLoading && <AccountLoading />}
                {isError && <AccountLoadError onRetry={() => void refetch()} />}
                {account && (account.hasPassword ? <AlreadyHasPassword /> : <SetPasswordForm account={account} onDone={() => setDone(true)} />)}
              </>
            )}
          </CardContent>
        </Card>
      </main>
    </div>
  );
}
