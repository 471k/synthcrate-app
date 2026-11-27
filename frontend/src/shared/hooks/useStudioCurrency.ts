/**
 * The caller's own studio currency, for the dormant promo-code pages. The studio read (GET /studios/me) went with
 * the studio features (Phi, 2026-11-25), so there is no currency to report: the dormant module gets one when
 * monetization rekeys it. Callers already handle an unknown currency (they show the value without a symbol).
 */
export function useStudioCurrency(): {
  currency: string | undefined;
  countryCode: string | undefined;
  isLoading: boolean;
} {
  return { currency: undefined, countryCode: undefined, isLoading: false };
}
