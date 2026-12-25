import { useAppDispatch } from "@/app/hooks";
import type { Role } from "@/shared/types/roles";
import { hasErrorCode } from "@/shared/utils/hasErrorCode";
import { decodeToken } from "@/shared/utils/jwt";
import { useOauthLoginMutation, useOauthRegisterMutation } from "./authApi";
import { setCredentials } from "./authSlice";

/** What Google or Apple handed the page: proof of who the person is, usable more than once until it expires. */
export interface OAuthToken {
  provider: "google" | "apple";
  idToken: string;
}

/** True when the provider account is genuine but has no SynthCrate account, so the page may offer to create one. */
export const isNoAccount = (err: unknown) => hasErrorCode(err, "NO_ACCOUNT");

/**
 * Sign-in and sign-up with Google or Apple (D68, SE13), shared by the sign-in and the listener sign-up page. Both store
 * the session and return the role; both reject with the server's refusal. `signUp` always creates a listener, and just
 * signs in when the account exists already.
 */
export function useOAuthSignIn(remember = true) {
  const dispatch = useAppDispatch();
  const [login] = useOauthLoginMutation();
  const [register] = useOauthRegisterMutation();

  async function signIn(token: OAuthToken): Promise<Role> {
    const { accessToken, refreshToken } = await login(token).unwrap();
    const payload = decodeToken(accessToken);
    dispatch(setCredentials({ ...payload, refreshToken, remember }));
    return payload.role;
  }

  async function signUp(token: OAuthToken): Promise<Role> {
    try {
      await register({ ...token, role: "listener" }).unwrap();
    } catch (err) {
      if (!hasErrorCode(err, "ALREADY_REGISTERED")) throw err;
    }
    return signIn(token);
  }

  return { signIn, signUp };
}
