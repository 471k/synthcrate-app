import { jwtDecode } from "jwt-decode";
import { Role, type User, type AuthPayload } from "@/shared/types/roles";

const ROLE_CLAIM = "http://schemas.microsoft.com/ws/2008/06/identity/claims/role";

interface JwtClaims {
  sub: string;
  email: string;
  given_name?: string;
  exp?: number;
  email_verified?: string | boolean;
  [ROLE_CLAIM]?: string;
}

// True when the token's `exp` has passed (or will within `marginSeconds`). A token that can't be
// read, or has no `exp`, counts as not expired — the server is the judge of those.
export function isTokenExpired(token: string, marginSeconds = 0): boolean {
  try {
    const { exp } = jwtDecode<JwtClaims>(token);
    return exp !== undefined && Date.now() / 1000 > exp - marginSeconds;
  } catch {
    return false;
  }
}

/** The email address in a Google or Apple ID token, to show to the person; null when it can't be read. */
export function emailInIdToken(idToken: string): string | null {
  try {
    const { email } = jwtDecode<{ email?: unknown }>(idToken);
    return typeof email === "string" && email !== "" ? email : null;
  } catch {
    return null;
  }
}

export function decodeToken(
  token: string,
): AuthPayload & { exp?: number } {
  const claims = jwtDecode<JwtClaims>(token);

  const user: User = {
    id: claims.sub,
    email: claims.email,
    name: claims.given_name,
    emailVerified: claims.email_verified === true || claims.email_verified === "true",
  };

  const rawRole = claims[ROLE_CLAIM] ?? "";
  const role = Object.values(Role).includes(rawRole as Role)
    ? (rawRole as Role)
    : Role.Listener;

  return {
    user,
    token,
    refreshToken: null,
    role,
    exp: claims.exp,
  };
}
