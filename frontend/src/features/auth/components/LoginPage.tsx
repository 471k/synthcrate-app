import { zodResolver } from "@hookform/resolvers/zod";
import { AlertCircle, Loader2, PenLine } from "lucide-react";
import { useEffect, useState } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { z } from "zod";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { getRoleRedirectPath } from "@/app/router";
import { Alert, AlertDescription } from "@/shared/components/ui/alert";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle } from "@/shared/components/ui/card";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { PasswordInput } from "@/shared/components/ui/password-input";
import { OAuthButtons } from "@/shared/components/OAuthButtons";
import { GuestAuthHeader } from "@/shared/components/GuestAuthHeader";
import { hasErrorCode } from "@/shared/utils/hasErrorCode";
import { decodeToken } from "@/shared/utils/jwt";
import { safeRedirect } from "@/shared/utils/safeRedirect";
import { useLoginMutation } from "../authApi";
import { setCredentials } from "../authSlice";
import { isNoAccount, useOAuthSignIn, type OAuthToken } from "../useOAuthSignIn";
import { CreateAccountQuestion } from "./CreateAccountQuestion";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { Wordmark } from "@/shared/components/Wordmark";
import { contactHref } from "@/shared/constants/contact";

const loginSchema = z.object({
  email:    z.string().min(1, "Email is required").email("Enter a valid email"),
  password: z.string().min(1, "Password is required"),
});

type LoginFormValues = z.infer<typeof loginSchema>;

const RESET_PHRASE = "reset your password";

/** The server's own sentence for too many wrong passwords (D68, SE10), with the reset page behind its last words. */
function BlockedMessage({ message }: { message: string }) {
  const at = message.indexOf(RESET_PHRASE);
  if (at < 0) return <>{message}</>;
  return (
    <>
      {message.slice(0, at)}
      <Link to="/forgot-password" className="underline underline-offset-4">{RESET_PHRASE}</Link>
      {message.slice(at + RESET_PHRASE.length)}
    </>
  );
}

export function LoginPage() {
  useDocumentMeta({
    title:       "Sign in — SynthCrate",
    description: "Sign in to SynthCrate.",
    canonical:   `${window.location.origin}/login`,
  });

  const dispatch = useAppDispatch();
  const navigate = useNavigate();
  const [searchParams] = useSearchParams();
  const existingRole = useAppSelector((s) => s.auth.role);
  const [remember, setRemember] = useState(true);
  const [login, { isLoading, error }] = useLoginMutation();
  const oauth = useOAuthSignIn(remember);
  // The Google or Apple account that signed in but has no SynthCrate account yet: the page asks before creating one.
  const [withoutAccount, setWithoutAccount] = useState<OAuthToken | null>(null);

  const sessionExpired  = searchParams.get("reason") === "session_expired";
  const redirectParam   = safeRedirect(searchParams.get("redirect"));
  const redirectPath    = existingRole
    ? (redirectParam || getRoleRedirectPath(existingRole))
    : null;

  // A "sign up" link is always offered, with the redirect appended only when present.
  const clientRegisterUrl =
    "/register" + (redirectParam ? `?redirect=${encodeURIComponent(redirectParam)}` : "");

  // Handles both "already logged in" and "just logged in" cases — fires once
  // existingRole is set. Respects ?redirect= so post-auth deep-links work.
  useEffect(() => {
    if (redirectPath) navigate(redirectPath, { replace: true });
  }, [redirectPath, navigate]);

  const {
    register,
    handleSubmit,
    formState: { errors },
  } = useForm<LoginFormValues>({ resolver: zodResolver(loginSchema) });

  async function onSubmit(values: LoginFormValues) {
    try {
      const { accessToken, refreshToken } = await login(values).unwrap();
      const payload = decodeToken(accessToken);
      dispatch(setCredentials({ ...payload, refreshToken, remember }));
      // Navigation handled by the useEffect above once Redux re-renders with the new role
    } catch {
      // error surfaced via RTK Query's `error` state below
    }
  }

  // Navigation is handled by the useEffect above once Redux re-renders with the new role.
  async function handleOAuthToken(token: OAuthToken) {
    setWithoutAccount(null);
    try {
      await oauth.signIn(token);
    } catch (err) {
      if (!isNoAccount(err)) throw err;
      setWithoutAccount(token);
    }
  }

  const blocked = hasErrorCode(error, "TOO_MANY_ATTEMPTS");
  const serverError = error
    ? "data" in error
      ? error.status === 429 && !blocked
        ? "Too many sign-in attempts. Please try again in a few minutes."
        : (error.data as { message?: string; detail?: string })?.message ??
          (error.data as { message?: string; detail?: string })?.detail ??
          "Invalid email or password."
      : "Unable to reach the server. Please try again."
    : null;

  return (
    <div className="min-h-screen flex flex-col bg-background">
      <GuestAuthHeader />

      <div className="flex-1 flex items-center justify-center p-4 relative overflow-hidden">
        {/* Decorative background glow — purely visual */}
        <div
          className="pointer-events-none absolute inset-0"
          style={{
            background:
              "radial-gradient(ellipse 80% 50% at 50% 0%, color-mix(in srgb, var(--color-primary) 5%, transparent) 0%, transparent 70%)",
          }}
          aria-hidden="true"
        />

        <div className="w-full max-w-md space-y-6 relative">
          {/* Brand mark */}
          <div className="flex flex-col items-center gap-2 text-center">
            <div className="flex items-center gap-2">
              <PenLine className="h-8 w-8" aria-hidden="true" />
              <Wordmark className="text-2xl" />
            </div>
            <p className="text-sm text-foreground/80">
              Charts and new music made with AI.
            </p>
          </div>

          {sessionExpired && (
            <div className="rounded-lg border border-amber-500/30 bg-amber-500/10 px-4 py-3 text-sm text-warning-text dark:text-amber-400">
              Your session expired. Please sign in again.
            </div>
          )}

          <Card>
            <CardHeader>
              <CardTitle className="font-display font-bold">Sign in</CardTitle>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
                {/* Email */}
                <div className="space-y-1.5">
                  <Label htmlFor="email">Email</Label>
                  <Input
                    id="email"
                    type="email"
                    autoComplete="email"
                    autoFocus
                    placeholder="you@example.com"
                    {...register("email")}
                    aria-invalid={!!errors.email}
                    aria-describedby={errors.email ? "email-error" : undefined}
                  />
                  {errors.email && (
                    <p id="email-error" className="text-xs text-destructive-text" role="alert">
                      {errors.email.message}
                    </p>
                  )}
                </div>

                {/* Password */}
                <div className="space-y-1.5">
                  <Label htmlFor="password">Password</Label>
                  <PasswordInput
                    id="password"
                    autoComplete="current-password"
                    placeholder="••••••••"
                    {...register("password")}
                    aria-invalid={!!errors.password}
                    aria-describedby={errors.password ? "password-error" : undefined}
                  />
                  {errors.password && (
                    <p id="password-error" className="text-xs text-destructive-text" role="alert">
                      {errors.password.message}
                    </p>
                  )}
                  <div className="flex items-center justify-between gap-4 pt-0.5">
                    <label className="flex items-center gap-2 cursor-pointer select-none">
                      <input
                        type="checkbox"
                        checked={remember}
                        onChange={(e) => setRemember(e.target.checked)}
                        className="h-4 w-4 rounded border-input accent-primary cursor-pointer"
                        aria-label="Remember me on this device"
                      />
                      <span className="text-xs text-foreground/70">Remember me</span>
                    </label>
                    <Link
                      to="/forgot-password"
                      className="text-xs text-foreground/65 underline underline-offset-4
                                 hover:text-foreground py-2 inline-block"
                    >
                      Forgot password?
                    </Link>
                  </div>
                </div>

                {serverError && (
                  <Alert variant="destructive" role="alert">
                    <AlertCircle className="h-4 w-4" />
                    <AlertDescription>
                      {blocked ? <BlockedMessage message={serverError} /> : serverError}
                    </AlertDescription>
                  </Alert>
                )}

                <Button
                  type="submit"
                  className="w-full"
                  disabled={isLoading}
                >
                  {isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
                  Sign in
                </Button>
              </form>

              <div className="mt-4">
                <OAuthButtons onToken={handleOAuthToken} disabled={isLoading} />
              </div>
              {withoutAccount && (
                <CreateAccountQuestion
                  key={withoutAccount.idToken}
                  token={withoutAccount}
                  onCreate={() => oauth.signUp(withoutAccount)}
                  onCancel={() => { setWithoutAccount(null); }}
                />
              )}

              <div className="mt-4 text-center text-sm text-foreground/65">
                Don't have an account?{" "}
                <Link
                  to={clientRegisterUrl}
                  className="underline underline-offset-4 text-link hover:text-foreground py-2 inline-block"
                >
                  Sign up
                </Link>
              </div>
              <div className="mt-1 text-center text-xs text-foreground/65">
                Publishing your own music?{" "}
                <Link
                  to="/creator-register"
                  className="underline underline-offset-4 hover:text-foreground/70"
                >
                  Create a creator account
                </Link>
              </div>
            </CardContent>
          </Card>
        </div>

        {/* Legal footer — pinned to viewport bottom */}
        <footer className="absolute bottom-6 left-0 right-0 text-center text-xs text-foreground/65">
          <div className="flex flex-wrap gap-x-4 gap-y-1.5 justify-center">
            <a href="/privacy" className="hover:text-foreground/70 transition-colors underline-offset-2 hover:underline">
              Privacy Policy
            </a>
            <span aria-hidden="true" className="text-border select-none">·</span>
            <a href="/terms" className="hover:text-foreground/70 transition-colors underline-offset-2 hover:underline">
              Terms of Service
            </a>
            <span aria-hidden="true" className="text-border select-none">·</span>
            <a href={contactHref()} className="hover:text-foreground/70 transition-colors underline-offset-2 hover:underline">
              Contact support
            </a>
          </div>
        </footer>
      </div>
    </div>
  );
}
