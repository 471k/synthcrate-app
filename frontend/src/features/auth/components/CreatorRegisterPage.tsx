import { zodResolver } from "@hookform/resolvers/zod";
import { AlertCircle, Loader2, PenLine } from "lucide-react";
import { useEffect } from "react";
import { useForm } from "react-hook-form";
import { Link, useNavigate } from "react-router-dom";
import { toast } from "sonner";
import { z } from "zod";
import { useAppDispatch, useAppSelector } from "@/app/hooks";
import { getRoleRedirectPath } from "@/app/router";
import { AuthShellFooter } from "@/shared/components/AuthShellFooter";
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
import { Role } from "@/shared/types/roles";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { useLoginMutation, useRegisterCreatorMutation } from "../authApi";
import { setCredentials } from "../authSlice";
import { Wordmark } from "@/shared/components/Wordmark";

const schema = z
  .object({
    firstName:       z.string().trim().min(1, "First name is required").max(100),
    lastName:        z.string().trim().min(1, "Last name is required").max(100),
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
      ctx.addIssue({ code: "custom", message: "Passwords do not match", path: ["confirmPassword"] });
    }
  });

type FormValues = z.infer<typeof schema>;

type FieldName = "firstName" | "lastName" | "email";

/**
 * Direct creator sign-up (P2, Phi 2026-11-25): one form makes the account and its creator profile. The template made
 * creators only through a studio; there are no studios. After sign-up the creator is signed in and lands on their own
 * profile (getRoleRedirectPath for the creator role).
 */
export function CreatorRegisterPage() {
  useDocumentMeta({ title: "Create a creator account — SynthCrate", canonical: "/creator-register" });

  const dispatch     = useAppDispatch();
  const navigate     = useNavigate();
  const existingRole = useAppSelector((s) => s.auth.role);

  const [registerCreator, { isLoading: isRegistering, error: registerError }] = useRegisterCreatorMutation();
  const [login, { isLoading: isLoggingIn }] = useLoginMutation();
  const isLoading = isRegistering || isLoggingIn;

  // Same rule as the listener sign-up page: a visitor who is already signed in is sent on, checked only at mount.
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
  const destination          = getRoleRedirectPath(Role.Creator);

  async function onSubmit(values: FormValues) {
    try {
      await registerCreator({
        email:     values.email,
        password:  values.password,
        firstName: values.firstName,
        lastName:  values.lastName,
      }).unwrap();
    } catch {
      return; // Surfaced via registerError below.
    }

    try {
      const { accessToken, refreshToken } = await login({ email: values.email, password: values.password }).unwrap();
      dispatch(setCredentials({ ...decodeToken(accessToken), refreshToken }));
      navigate(destination, { replace: true });
    } catch {
      toast.error("Account created. Please sign in manually.");
      navigate(`/login?redirect=${encodeURIComponent(destination)}`);
    }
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

  function textField(name: FieldName, label: string, type: string, autoComplete: string, placeholder: string) {
    const error = errors[name];
    return (
      <div className="space-y-1.5">
        <Label htmlFor={name}>{label}</Label>
        <Input
          id={name}
          type={type}
          autoComplete={autoComplete}
          placeholder={placeholder}
          {...register(name)}
          aria-invalid={!!error}
          aria-describedby={error ? `${name}-error` : undefined}
        />
        {error && (
          <p id={`${name}-error`} className="text-xs text-destructive-text" role="alert">{error.message}</p>
        )}
      </div>
    );
  }

  return (
    <div className="min-h-screen flex flex-col bg-background">
      <GuestAuthHeader />

      <div className="flex-1 flex items-center justify-center p-4">
        <div className="w-full max-w-md space-y-6">
          <div className="flex flex-col items-center gap-2 text-center">
            <div className="flex items-center gap-2">
              <PenLine className="h-8 w-8" aria-hidden="true" />
              <Wordmark className="text-2xl" />
            </div>
            <p className="text-sm text-foreground/65">Create a creator account to publish your work.</p>
          </div>

          <Card className="dark:bg-zinc-900/80 dark:border-zinc-800 shadow-lg dark:shadow-black/60">
            <CardHeader>
              <CardTitle className="font-display font-bold">Create your creator account</CardTitle>
              <CardDescription>Your name is shown on your public creator page.</CardDescription>
            </CardHeader>
            <CardContent>
              <form onSubmit={handleSubmit(onSubmit)} noValidate className="space-y-4">
                <div className="grid grid-cols-1 gap-4 page-md:grid-cols-2">
                  {textField("firstName", "First name", "text", "given-name", "Alex")}
                  {textField("lastName", "Last name", "text", "family-name", "Morgan")}
                </div>
                {textField("email", "Email", "email", "email", "you@example.com")}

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
                    <p id="password-error" className="text-xs text-destructive-text" role="alert">{errors.password.message}</p>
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
                  className="w-full bg-violet-600 hover:bg-violet-700 text-white border-0 focus-visible:ring-violet-500"
                  disabled={isLoading}
                >
                  {isLoading && <Loader2 className="mr-2 h-4 w-4 animate-spin" />}
                  Create creator account
                </Button>

                <p className="mt-3 text-center text-xs text-muted-foreground">
                  By creating an account you agree to our{" "}
                  <Link to="/terms" className="underline underline-offset-2 hover:text-foreground">Terms of Service</Link>{" "}
                  and{" "}
                  <Link to="/privacy" className="underline underline-offset-2 hover:text-foreground">Privacy Policy</Link>.
                </p>
              </form>

              <AuthShellFooter>
                Already have an account?{" "}
                <Link to="/login" className="underline underline-offset-4 text-foreground/65 hover:text-foreground py-2 inline-block">
                  Sign in
                </Link>
              </AuthShellFooter>
            </CardContent>
          </Card>

          <p className="text-center text-sm text-foreground/65">
            Just here to listen?{" "}
            <Link to="/register" className="underline underline-offset-4 hover:text-foreground/70">Create a listener account</Link>
          </p>
        </div>
      </div>
    </div>
  );
}
