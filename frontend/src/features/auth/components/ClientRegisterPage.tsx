import { zodResolver } from "@hookform/resolvers/zod";
import { AlertCircle, Loader2, PenLine } from "lucide-react";
import { useEffect } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate, useSearchParams } from "react-router-dom";
import { toast } from "sonner";
import { z } from "zod";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { getRoleRedirectPath } from "@/app/router";
import { AuthShellFooter } from "@/shared/components/AuthShellFooter";
import { OAuthButtons } from "@/shared/components/OAuthButtons";
import { Alert, AlertDescription } from "@/shared/components/ui/alert";
import { GuestAuthHeader } from "@/shared/components/GuestAuthHeader";
import { Button } from "@/shared/components/ui/button";
import { Card, CardContent, CardHeader, CardTitle, CardDescription } from "@/shared/components/ui/card";
import { Input } from "@/shared/components/ui/input";
import { Label } from "@/shared/components/ui/label";
import { PasswordInput } from "@/shared/components/ui/password-input";
import { PasswordMatchIndicator } from "@/shared/components/ui/password-match-indicator";
import { PasswordStrengthMeter } from "@/shared/components/ui/PasswordStrengthMeter";
import { decodeToken } from "@/shared/utils/jwt";
import { safeRedirect } from "@/shared/utils/safeRedirect";
import { useLoginMutation, useRegisterUserMutation } from "../authApi";
import { setCredentials } from "../authSlice";
import { useOAuthSignIn, type OAuthToken } from "../useOAuthSignIn";
import { SignUpTerms } from "./SignUpTerms";
import { Wordmark } from "@/shared/components/Wordmark";

const schema = z
  .object({
    firstName:       z.string().min(1, "First name is required").max(100),
    email:           z.string().min(1, "Email is required").email("Enter a valid email"),
    password:        z.string()
      .min(8, "Password must be at least 8 characters")
      .regex(/[A-Z]/, "Needs an uppercase letter")
      .regex(/[a-z]/, "Needs a lowercase letter")
      .regex(/[0-9]/, "Needs a digit"),
    confirmPassword: z.string().min(1, "Confirm your password"),
  })
  .superRefine((data, ctx) => {
    if (data.password !== data.confirmPassword) {
      ctx.addIssue({
        code:    "custom",
        message: "Passwords do not match",
        path:    ["confirmPassword"],
      });
    }
  });

type FormValues = z.infer<typeof schema>;

export function ClientRegisterPage() {
  const dispatch   = useAppDispatch();
  const navigate   = useNavigate();
  const [params]   = useSearchParams();
  const existingRole = useAppSelector((s) => s.auth.role);

  // Every new listener lands on Discover unless the link asked for somewhere else. The template also carried a
  // studioId (studio-join plumbing) that went with tenancy (P2).
  const explicitRedirect = safeRedirect(params.get("redirect"));
  const redirectTo = explicitRedirect || "/discover";

  const [registerUser, { isLoading: isRegistering, error: registerError }] =
    useRegisterUserMutation();
  const [login, { isLoading: isLoggingIn }] = useLoginMutation();

  const oauth = useOAuthSignIn();

  const isLoading = isRegistering || isLoggingIn;

  // Kicks out a visitor who's ALREADY authenticated when they land on this page —
  // deliberately checked only at mount, not reactively on every existingRole change.
  // Reacting to existingRole would also fire the moment onSubmit's own login
  // succeeds (existingRole transitions null -> "listener"), racing with and silently
  // overriding the explicit navigate(redirectTo) below with getRoleRedirectPath's
  // hardcoded default — dropping any ?redirect= deep link.
  useEffect(() => {
    if (existingRole) navigate(getRoleRedirectPath(existingRole), { replace: true });
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, []);

  const {
    register,
    handleSubmit,
    watch,
    formState: { errors },
  } = useForm<FormValues>({ resolver: zodResolver(schema), mode: "onTouched" });

  const passwordValue        = watch("password");
  const confirmPasswordValue = watch("confirmPassword");

  async function onSubmit(values: FormValues) {
    try {
      await registerUser({
        email:     values.email,
        password:  values.password,
        role:      "listener",
        firstName: values.firstName,
      }).unwrap();
    } catch {
      // Surfaced via registerError / serverError state below.
      return;
    }

    try {
      const { accessToken, refreshToken } = await login({
        email:    values.email,
        password: values.password,
      }).unwrap();

      dispatch(setCredentials({ ...decodeToken(accessToken), refreshToken }));
      navigate(redirectTo, { replace: true });
    } catch {
      // Account was created successfully, but auto-login failed — send the user
      // to sign in manually instead of leaving them on a stuck/broken form.
      toast.error("Account created. Please sign in manually.");
      navigate(`/login?redirect=${encodeURIComponent(redirectTo)}`);
    }
  }

  // Here the button itself is the request for an account, so nothing is asked first (D68, SE13). Someone who has one
  // already is simply signed in, and lands where their role does.
  async function handleOAuthToken(token: OAuthToken) {
    const role = await oauth.signUp(token);
    navigate(explicitRedirect || getRoleRedirectPath(role), { replace: true });
  }

  const serverError = registerError
    ? "data" in registerError
      ? registerError.status === 429
        ? "Too many attempts. Please try again in a few minutes."
        : (registerError.data as { message?: string; detail?: string })?.message ??
          (registerError.data as { message?: string; detail?: string })?.detail ??
          "Registration failed. Please try again."
      : "Unable to reach the server. Please try again."
    : null;

  return (
    <div className="min-h-screen flex flex-col bg-background">
      <GuestAuthHeader />

      <div className="flex-1 flex items-center justify-center p-4 relative overflow-hidden">
        <div
          className="pointer-events-none absolute inset-0"
          style={{
            background:
              "radial-gradient(ellipse 90% 55% at 50% -5%, rgba(113,113,122,0.18) 0%, transparent 100%)",
          }}
          aria-hidden="true"
        />

        <div className="w-full max-w-md space-y-6 relative">
          <div className="flex flex-col items-center gap-2 text-center">
            <div className="flex items-center gap-2">
              <PenLine className="h-8 w-8" aria-hidden="true" />
              <Wordmark className="text-2xl" />
            </div>
            <p className="text-sm text-foreground/65">
              Create a free listener account.
            </p>
          </div>

          <Card>
            <CardHeader>
              <CardTitle className="font-display font-bold">Create your account</CardTitle>
              <CardDescription>Your plays count toward the charts while you&apos;re signed in.</CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
                <div className="space-y-1.5">
                  <Label htmlFor="firstName">First name</Label>
                  <Input
                    id="firstName"
                    type="text"
                    autoComplete="given-name"
                    placeholder="Alex"
                    {...register("firstName")}
                    aria-invalid={!!errors.firstName}
                    aria-describedby={errors.firstName ? "firstName-error" : undefined}
                  />
                  {errors.firstName && (
                    <p id="firstName-error" className="text-xs text-destructive-text" role="alert">
                      {errors.firstName.message}
                    </p>
                  )}
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="email">Email</Label>
                  <Input
                    id="email"
                    type="email"
                    autoComplete="email"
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

                <div className="space-y-1.5">
                  <Label htmlFor="password">Password</Label>
                  <PasswordInput
                    id="password"
                    autoComplete="new-password"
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
                  <PasswordStrengthMeter password={passwordValue ?? ""} />
                </div>

                <div className="space-y-1.5">
                  <Label htmlFor="confirmPassword">Confirm password</Label>
                  <PasswordInput
                    id="confirmPassword"
                    autoComplete="new-password"
                    placeholder="••••••••"
                    {...register("confirmPassword")}
                    aria-invalid={!!errors.confirmPassword}
                    aria-describedby={errors.confirmPassword ? "confirmPassword-error" : undefined}
                  />
                  <PasswordMatchIndicator password={passwordValue ?? ""} confirm={confirmPasswordValue ?? ""} />
                  {errors.confirmPassword && (
                    <p id="confirmPassword-error" className="text-xs text-destructive-text" role="alert">
                      {errors.confirmPassword.message}
                    </p>
                  )}
                </div>

                {serverError && (
                  <Alert variant="destructive" role="alert">
                    <AlertCircle className="h-4 w-4" />
                    <AlertDescription>{serverError}</AlertDescription>
                  </Alert>
                )}

                <Button
                  type="submit"
                  className="w-full"
                  disabled={isLoading}
                >
                  {isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
                  Create account
                </Button>

                <SignUpTerms />
              </form>

              <div className="mt-4">
                <OAuthButtons onToken={handleOAuthToken} disabled={isLoading} />
              </div>

              <AuthShellFooter>
                Already have an account?{" "}
                <Link
                  to={explicitRedirect ? `/login?redirect=${encodeURIComponent(explicitRedirect)}` : "/login"}
                  className="underline underline-offset-4 text-foreground/65 hover:text-foreground py-2 inline-block"
                >
                  Sign in
                </Link>
              </AuthShellFooter>
            </CardContent>
          </Card>

          <p className="text-center text-sm text-foreground/65">
            Publishing your own music?{" "}
            <Link
              to="/creator-register"
              className="underline underline-offset-4 hover:text-foreground/70"
            >
              Create a creator account
            </Link>
          </p>
        </div>
      </div>
    </div>
  );
}
