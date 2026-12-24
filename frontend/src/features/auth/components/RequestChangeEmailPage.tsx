import { useState } from "react";
import { zodResolver } from "@hookform/resolvers/zod";
import { Loader2, Mail } from "lucide-react";
import { useForm } from "react-hook-form";
import { toast } from "sonner";
import { z } from "zod";
import { Button }   from "@/shared/components/ui/button";
import { Input }    from "@/shared/components/ui/input";
import { Label }    from "@/shared/components/ui/label";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { PasswordInput } from "@/shared/components/ui/password-input";
import { useGetMyAccountQuery, type MyAccount } from "@/features/account/accountApi";
import { errorStatus, proofErrorMessage, proofWasRefused, useAccountProof } from "@/features/account/accountProof";
import { AccountLoadError, AccountLoading } from "@/features/account/components/AccountLoadState";
import { PasswordlessProofStep } from "@/features/account/components/PasswordlessProofStep";
import { useRequestChangeEmailMutation } from "../authApi";

const schema = z.object({
  currentPassword: z.string().min(1, "Required"),
  newEmail:         z.string().min(1, "Required").email("Enter a valid email address"),
});

type FormValues = z.infer<typeof schema>;

const passwordlessSchema = z.object({
  newEmail: z.string().min(1, "Required").email("Enter a valid email address"),
});

type PasswordlessValues = z.infer<typeof passwordlessSchema>;

const EMAIL_TAKEN = "That email is already in use.";

function ConfirmationSent() {
  return (
    <div className="space-y-2 text-sm text-muted-foreground">
      <p>We sent a confirmation link to your new email address.</p>
      <p>Click it to finish the change — your current email stays active until then.</p>
    </div>
  );
}

/** An account with a password: its current password confirms, as before D51. */
function ChangeEmailWithPassword() {
  const [requestChangeEmail, { isLoading, isSuccess }] = useRequestChangeEmailMutation();

  const {
    register,
    handleSubmit,
    reset,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(schema), mode: "onTouched" });

  async function onSubmit(values: FormValues) {
    const result = await requestChangeEmail(values);
    if ("error" in result) {
      const err = result.error;
      // D53 (A4): a 429 (the lockout after five wrong passwords, or the rate limit) shows the server's sentence.
      const message =
        err && "status" in err && err.status === 409
          ? EMAIL_TAKEN
          : errorStatus(err) === 429
            ? proofErrorMessage(err, "Too many attempts. Try again in 15 minutes.")
            : "Failed to start email change. Check your current password.";
      toast.error(message);
    } else {
      toast.success("Check your new inbox for a confirmation link.");
      reset();
    }
  }

  if (isSuccess) return <ConfirmationSent />;

  return (
    <form onSubmit={handleSubmit(onSubmit)} className="space-y-4" noValidate>
      <div className="space-y-1.5">
        <Label htmlFor="currentPassword">Current password</Label>
        <PasswordInput
          id="currentPassword"
          autoComplete="current-password"
          {...register("currentPassword")}
          aria-invalid={!!errors.currentPassword}
          aria-describedby={errors.currentPassword ? "cur-pw-err" : undefined}
        />
        {errors.currentPassword && (
          <p id="cur-pw-err" className="text-xs text-destructive-text" role="alert">
            {errors.currentPassword.message}
          </p>
        )}
      </div>

      <div className="space-y-1.5">
        <Label htmlFor="newEmail">New email address</Label>
        <Input
          id="newEmail"
          type="email"
          autoComplete="email"
          {...register("newEmail")}
          aria-invalid={!!errors.newEmail}
          aria-describedby={errors.newEmail ? "new-email-err" : undefined}
        />
        {errors.newEmail && (
          <p id="new-email-err" className="text-xs text-destructive-text" role="alert">
            {errors.newEmail.message}
          </p>
        )}
      </div>

      <Button type="submit" className="w-full" disabled={isLoading}>
        {isLoading ? <Loader2 className="h-4 w-4 animate-spin mr-2" /> : null}
        Send confirmation link
      </Button>
    </form>
  );
}

/**
 * D51 (AS6): an account without a password (Google or Apple sign-up) confirms with a Google re-sign-in or the link we
 * email to its current address, then names the new address. The new address still has to confirm, as always.
 */
function ChangeEmailWithoutPassword({ account }: { account: MyAccount }) {
  const [requestChangeEmail, { isLoading, isSuccess }] = useRequestChangeEmailMutation();
  const { proof, method, acceptGoogleToken, clear } = useAccountProof();
  const [refusal, setRefusal] = useState<string | null>(null);

  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<PasswordlessValues>({ resolver: zodResolver(passwordlessSchema), mode: "onTouched" });

  async function onSubmit(values: PasswordlessValues) {
    if (!proof) return;
    setRefusal(null);
    const result = await requestChangeEmail({ newEmail: values.newEmail, ...proof });
    if (!("error" in result)) {
      clear();
      return;
    }
    // A taken address is only reported once the confirmation held, so that confirmation is spent too.
    const taken = errorStatus(result.error) === 409;
    setRefusal(
      taken
        ? `${EMAIL_TAKEN} Confirm again to try another address.`
        : proofErrorMessage(result.error, "We couldn't start the email change. Please try again."),
    );
    if (taken || proofWasRefused(result.error)) clear();
  }

  if (isSuccess) return <ConfirmationSent />;

  if (!proof) {
    return (
      <PasswordlessProofStep
        action="change-email"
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
        <Label htmlFor="newEmail">New email address</Label>
        <Input
          id="newEmail"
          type="email"
          autoComplete="email"
          {...register("newEmail")}
          aria-invalid={!!errors.newEmail}
          aria-describedby={errors.newEmail ? "new-email-err" : undefined}
        />
        {errors.newEmail && (
          <p id="new-email-err" className="text-xs text-destructive-text" role="alert">
            {errors.newEmail.message}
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
        Send confirmation link
      </Button>
    </form>
  );
}

export function RequestChangeEmailPage() {
  const { data: account, isLoading, isError, refetch } = useGetMyAccountQuery();

  return (
    <div className="min-h-screen bg-background">
      <header className="flex items-center gap-3 px-6 py-3 border-b bg-background sticky top-0 z-10">
        <Mail className="h-5 w-5" />
        <span className="font-semibold tracking-tight">Change Email</span>
      </header>

      <main className="max-w-md mx-auto px-4 py-8">
        <Card>
          <CardHeader>
            <CardTitle className="font-display text-base font-bold">Update your email address</CardTitle>
          </CardHeader>
          <CardContent>
            {isLoading && <AccountLoading />}
            {isError && <AccountLoadError onRetry={() => void refetch()} />}
            {account && (account.hasPassword ? <ChangeEmailWithPassword /> : <ChangeEmailWithoutPassword account={account} />)}
          </CardContent>
        </Card>
      </main>
    </div>
  );
}
