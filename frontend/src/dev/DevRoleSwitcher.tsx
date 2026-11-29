// Local dev only (see devAutoSignIn.ts): a small fixed control to switch the demo account or sign out. main.tsx
// lazy-loads it behind `import.meta.env.DEV`, so it never ships in a production build.
import { useAppSelector } from "@/app/hooks";
import { store } from "@/app/store";
import { DEV_ROLES, readDevMode, switchDevMode, type DevMode } from "./devAutoSignIn";

const LABELS: Record<DevMode, string> = {
  listener:     "Listener",
  creator:      "Creator",
  admin:        "Admin",
  "signed-out": "Signed out",
};

export default function DevRoleSwitcher() {
  const email = useAppSelector((s) => s.auth.user?.email);
  const mode  = readDevMode();

  return (
    <div
      className="fixed bottom-2 left-2 z-[100] flex items-center gap-2 rounded-md border border-dashed border-amber-500
                 bg-background/95 px-2 py-1 text-xs text-foreground shadow"
      data-testid="dev-role-switcher"
    >
      <label htmlFor="dev-role-switcher-select" className="font-medium">Dev sign-in</label>
      <select
        id="dev-role-switcher-select"
        className="rounded border border-input bg-background px-1 py-0.5"
        value={mode}
        onChange={(e) => switchDevMode(store, e.target.value as DevMode)}
      >
        {[...DEV_ROLES, "signed-out" as const].map((m) => (
          <option key={m} value={m}>{LABELS[m]}</option>
        ))}
      </select>
      {email && <span className="text-muted-foreground">{email}</span>}
    </div>
  );
}
