// Build-time mirror of the backend's feature switches (`Features:<Module>:Enabled`, default false; see
// SynthCrate.API/Extensions/FeatureSwitchExtensions.cs and architecture.md "Feature switches").
//
// The backend does not map a switched-off module's endpoints at all, so a page for that module would only
// ever show errors. These flags hide the module's routes and navigation entries instead. They are read at
// build time (`VITE_FEATURES_<MODULE>=true`) and default to off, like the server. There is no config
// endpoint yet, so the two sides are kept in step by deployment configuration: turn a module on in both.
function on(value: unknown): boolean {
  return value === "true";
}

export const FEATURES = {
  billing:    on(import.meta.env.VITE_FEATURES_BILLING),
  payments:   on(import.meta.env.VITE_FEATURES_PAYMENTS),
  promoCodes: on(import.meta.env.VITE_FEATURES_PROMOCODES),
  referrals:  on(import.meta.env.VITE_FEATURES_REFERRALS),
} as const;

export type FeatureName = keyof typeof FEATURES;
