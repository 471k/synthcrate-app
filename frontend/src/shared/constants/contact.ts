/** The support address, from VITE_CONTACT_EMAIL, or null while none is configured (extraction E4: the address
 * is Phi's decision). Read at call time, so a test can stub the variable. */
export function contactEmail(): string | null {
  const value = import.meta.env.VITE_CONTACT_EMAIL as string | undefined;
  return value ? value : null;
}

/** Where a "contact support" link goes: the address when one is configured, otherwise the Contact page, which
 * says plainly that none is set. */
export function contactHref(): string {
  const email = contactEmail();
  return email ? `mailto:${email}` : "/contact";
}
