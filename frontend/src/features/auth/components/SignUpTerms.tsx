import { Link } from "react-router-dom";

/** What a person agrees to by creating an account: under the sign-up form, and where the sign-in page offers one. */
export function SignUpTerms() {
  return (
    <p className="mt-3 text-center text-xs text-muted-foreground">
      By creating an account you agree to our{" "}
      <Link to="/terms" className="underline underline-offset-2 hover:text-foreground">
        Terms of Service
      </Link>{" "}
      and{" "}
      <Link to="/privacy" className="underline underline-offset-2 hover:text-foreground">
        Privacy Policy
      </Link>
      .
    </p>
  );
}
