import { useEffect, useId, useRef, useState, type FormEvent } from "react";
import { Link, NavLink, useLocation, useNavigate } from "react-router-dom";
import { useAppSelector } from "@/app/hooks";
import { getRoleRedirectPath }           from "@/app/router";
import { useSignOut }                    from "@/features/auth/useSignOut";
import { Role }                          from "@/shared/types/roles";
import { USER_MANUAL_HREF }              from "@/shared/constants/help";
import { ChevronDown, Menu, Search } from "lucide-react";
import { Wordmark } from "@/shared/components/Wordmark";
import { Button, buttonVariants } from "@/shared/components/ui/button";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger,
} from "@/shared/components/ui/dropdown-menu";
import { CHART_DESCRIPTIONS, CHART_TITLES, WEEKLY_CHARTS } from "@/features/plays/plays.types";
import { HEADER_FOLD_BELOW_REM, useHeaderFold } from "@/shared/hooks/useHeaderFold";
import { cn } from "@/shared/utils/cn";

// ── Brand mark ─────────────────────────────────────────────────────────────────

export function BrandMark() {
  return (
    <Link
      to="/"
      aria-label="SynthCrate home"
      className="flex items-center gap-2 focus-visible:outline-none
                 focus-visible:ring-2 focus-visible:ring-ring focus-visible:ring-offset-1
                 rounded-sm"
    >
      {/* UX6: a neutral "S" monogram replaced the tattoo-era pen icon (a placeholder pending a real logo). The full
          wordmark hides below 400px: signed out, the header's links ran 39px past a 320px screen (slice 6e; 1.4.10
          reflow) and still 16px past a 360px one (AI detection run, 2026-11-28). The monogram shows only there, so
          the brand is never shown twice; the link keeps its aria-label either way. Both breakpoints are 400:
          max-[400px] means narrower than 400, so exactly one mark shows at every width (N27: max-[399px] left both
          showing from 399 to 400). */}
      <Wordmark variant="monogram" className="text-lg leading-none min-[400px]:hidden" />
      {/* D53 (P4, DX3): one type step larger from page-md (14 to 16 px); the 57 px header and the 44 px links are unchanged. */}
      <Wordmark className="text-sm page-md:text-base max-[400px]:hidden" />
    </Link>
  );
}

/** Where a listener's "Account" item goes (DA6): the Account page (D51, AS8; it was the Change password page before). */
export const LISTENER_ACCOUNT_PATH = "/account";

// ── AuthenticatedNav ────────────────────────────────────────────────────────────
// Single source of truth — shared by DiscoverPage and PublicPageHeader.

interface AuthenticatedNavProps {
  user: { id: string; email: string; name?: string } | null;
  role: Role | null;
}

export function AuthenticatedNav({ user, role }: AuthenticatedNavProps) {
  const navigate = useNavigate();
  const [open, setOpen]   = useState(false);
  const menuRef           = useRef<HTMLDivElement>(null);

  // Outside-click → close. Approved useEffect: DOM event, not data fetching.
  useEffect(() => {
    function handleOutside(e: MouseEvent) {
      if (menuRef.current && !menuRef.current.contains(e.target as Node)) {
        setOpen(false);
      }
    }
    if (open) document.addEventListener("mousedown", handleOutside);
    return () => document.removeEventListener("mousedown", handleOutside);
  }, [open]);

  // Escape key → close. Approved useEffect: keyboard event.
  useEffect(() => {
    function handleEsc(e: KeyboardEvent) {
      if (e.key === "Escape") setOpen(false);
    }
    if (open) document.addEventListener("keydown", handleEsc);
    return () => document.removeEventListener("keydown", handleEsc);
  }, [open]);

  const initials = (user?.name ?? user?.email ?? "?")
    .split(/\s+/)
    .filter(Boolean)
    .map((w) => w[0]?.toUpperCase() ?? "")
    .slice(0, 2)
    .join("") || "?";

  // DA6 (D48): a listener's home is /discover, the page they are usually on already, so their menu offers "Account"
  // (the Account page, D51) where the other roles have "Dashboard".
  const homeItem = role === Role.Listener
    ? { label: "Account", to: LISTENER_ACCOUNT_PATH }
    : { label: "Dashboard", to: role ? getRoleRedirectPath(role) : "/" };

  const signOut = useSignOut();
  function handleSignOut() {
    signOut();
    setOpen(false);
    navigate("/login");
  }

  return (
    <div className="relative" ref={menuRef}>
      {/* D24 DP9: a 44 px button (project target) around the unchanged 32 px initials circle. */}
      <button
        type="button"
        aria-label="Account menu"
        aria-expanded={open}
        aria-haspopup="menu"
        onClick={() => setOpen((v) => !v)}
        className="group flex h-11 w-11 items-center justify-center rounded-full
                   focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring"
      >
        <span
          aria-hidden="true"
          className="h-8 w-8 rounded-full bg-primary/15 border
                     text-link text-xs font-semibold flex items-center justify-center
                     group-hover:bg-primary/25 transition-colors"
        >
          {initials}
        </span>
      </button>

      {open && (
        <div
          role="menu"
          aria-label="Account options"
          className="absolute right-0 top-full mt-1.5 w-52 rounded-md border
                     bg-popover shadow-lg z-[200] overflow-hidden py-1"
        >
          {user?.email && (
            <div className="px-3 py-2 text-xs text-muted-foreground truncate
                            border-b border-border/40 mb-1">
              {user.email}
            </div>
          )}
          <Link
            role="menuitem"
            to={homeItem.to}
            onClick={() => setOpen(false)}
            className="flex w-full items-center px-3 py-2 text-sm
                       hover:bg-muted/40 transition-colors"
          >
            {homeItem.label}
          </Link>
          {/* DA5 (D48): the manual is a static page outside the SPA, so a plain link, for every role. */}
          <a
            role="menuitem"
            href={USER_MANUAL_HREF}
            onClick={() => setOpen(false)}
            className="flex w-full items-center px-3 py-2 text-sm
                       hover:bg-muted/40 transition-colors"
          >
            Help
          </a>
          <div className="border-t border-border/40 mt-1 pt-1">
            <button
              role="menuitem"
              type="button"
              onClick={handleSignOut}
              className="flex w-full items-center px-3 py-2 text-sm
                         text-destructive-text hover:bg-muted/40 transition-colors"
            >
              Sign out
            </button>
          </div>
        </div>
      )}
    </div>
  );
}

// ── PublicPageHeader ────────────────────────────────────────────────────────────

/**
 * D24 DP9: every header link is a 44 px target (project target) with the focus ring. Text is 14 px from 400 px and 12 px
 * below (the wordmark's break): at 390 px with 200 % text, 14 px made the signed-out header overflow 218 px against
 * 169 px before D24 (12 px: 171 px). That remaining overflow predates D24; recorded in the D24 run report.
 */
/* D53 (PD85): 8 px side padding below 400 px (12 px from 400): with the search link the signed-out header must still fit
 * 320 px inline at 100 % text (D26 DP15); there, as before, a two-word link may wrap onto two lines inside its 44 px.
 * From 400 px link text never wraps, so a row that doesn't fit overflows and folds (useHeaderFold) instead of squeezing
 * its links to a 1 px overflow the fold check tolerates (found at 420 px after a resize from 390). */
const HEADER_LINK =
  "inline-flex min-h-11 items-center rounded-md px-2 min-[400px]:px-3 text-xs min-[400px]:text-sm min-[400px]:whitespace-nowrap transition-colors " +
  "focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring";
const QUIET_LINK = "text-muted-foreground hover:text-foreground hover:bg-muted/40";
/**
 * DA7 (D48): the current section also gets a 2 px line in the primary colour under its text, inside the 44 px target,
 * so it isn't told apart by weight and colour alone.
 */
const ACTIVE_LINK =
  "relative font-medium text-foreground after:absolute after:inset-x-2 min-[400px]:after:inset-x-3 after:bottom-1.5 after:h-0.5 " +
  "after:rounded-full after:bg-primary after:content-['']";

function navClass({ isActive }: { isActive: boolean }) {
  return cn(HEADER_LINK, isActive ? ACTIVE_LINK : QUIET_LINK);
}
// Self-contained sticky header for the public catalog (PublicCatalogLayout, UX1) and the public content pages.
// Signed out it offers Sign in, Sign up and "For creators" (UX2). Reads auth state from Redux internally — no props needed.
//
// Three states, signed out (D26 DP15, D69 PD197). From `sm` everything is in the row. Below `sm`, a phone, the charts, Sign in and For
// creators are in the "Menu" and Sign up stays in the row; classes switch, so nothing jumps on load. When even that doesn't fit
// (useHeaderFold, measured in rem so 200 % text folds too), Sign up goes into the Menu as well. An entry is never in both.
// Signed in there is no Menu: only Charts could move, and the avatar menu always stays. On a phone Charts shows when it fits.

export function PublicPageHeader() {
  const token = useAppSelector((s) => s.auth.token);
  const user  = useAppSelector((s) => s.auth.user);
  const role  = useAppSelector((s) => s.auth.role);
  const { ref, folded: narrow } = useHeaderFold<HTMLDivElement>(HEADER_FOLD_BELOW_REM.public);
  const folded = narrow && !token;

  return (
    <header
      className="sticky top-0 z-[100] border-b border-rule bg-background/95 backdrop-blur-sm"
      aria-label="Site header"
    >
      {/* py-1.5 around the 44 px links keeps the header at its old height (57 px with the border). PD92 (D48): the row
          takes the wide page content's max width and padding, so the wordmark lines up with the page's left edge;
          the header's background and border still span the window. */}
      <div ref={ref} data-testid="public-header-row" className="mx-auto flex w-full max-w-6xl items-center justify-between px-4 py-1.5">
        <BrandMark />

        {/* D53, D69: on a phone, and whenever the row is narrow (folded, or signed in at 200 % text), the links sit without
            the 4 px gaps (each has its own padding), so the search link fits a 390 px phone at 200 % text, and at 400 px,
            where the full name and the word "Menu" appear, 12 px are left. */}
        <nav className={cn("flex items-center", narrow ? "gap-0" : "gap-0 sm:gap-1")} aria-label="Site navigation">
          <HeaderSearch />
          {/* NavLink sets aria-current="page" on the current section. */}
          <NavLink to="/discover" end className={navClass}>
            Discover
          </NavLink>
          {/* Hidden on phones signed out, where the Menu has the charts, and signed in when the row is narrow. */}
          {!folded && <ChartsMenu className={cn((!token || narrow) && "hidden sm:inline-flex")} />}

          {token ? (
            <AuthenticatedNav user={user} role={role} />
          ) : folded ? (
            <SiteMenu withSignUp />
          ) : (
            <>
              <Link to="/login" className={cn(HEADER_LINK, QUIET_LINK, "hidden sm:inline-flex")}>
                Sign in
              </Link>
              <Link to="/register" className={cn(HEADER_LINK, QUIET_LINK)}>
                Sign up
              </Link>
              {/* D64: a raised key. */}
              <Link to="/creator-register" className={cn(buttonVariants({ variant: "outline" }), HEADER_LINK, "hidden h-auto py-1 font-medium sm:inline-flex")}>
                For creators
              </Link>
              <SiteMenu className="sm:hidden" />
            </>
          )}
        </nav>
      </div>
    </header>
  );
}

/**
 * A phone's menu, signed out (D26 DP15, D69 PD197): the three charts, Sign in and For creators, and Sign up when the row has no room
 * for it. It is the current section on every `/charts/*` page, like the Charts button it stands in for.
 */
function SiteMenu({ withSignUp = false, className }: { withSignUp?: boolean; className?: string }) {
  const { pathname } = useLocation();
  const active = pathname.startsWith("/charts/");
  return (
    <DropdownMenu>
      <DropdownMenuTrigger asChild>
        <Button variant="ghost" aria-label="Site menu" aria-current={active ? "true" : undefined}
          className={cn("min-h-11 min-w-11 gap-1.5 px-2 focus-visible:ring-offset-0 min-[400px]:px-3",
            active ? ACTIVE_LINK : "text-muted-foreground hover:text-foreground", className)}>
          <Menu className="h-4 w-4" aria-hidden="true" />
          <span className="hidden min-[400px]:inline">Menu</span>
        </Button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="end" className="min-w-48">
        {WEEKLY_CHARTS.map((slug) => {
          const current = pathname === `/charts/${slug}`;
          return (
            <DropdownMenuItem key={slug} asChild className="min-h-11">
              <Link to={`/charts/${slug}`} aria-current={current ? "page" : undefined}
                className={cn(current && "font-medium text-foreground")}>{CHART_TITLES[slug]}</Link>
            </DropdownMenuItem>
          );
        })}
        <DropdownMenuItem asChild className="min-h-11">
          <Link to="/login">Sign in</Link>
        </DropdownMenuItem>
        {withSignUp && (
          <DropdownMenuItem asChild className="min-h-11">
            <Link to="/register">Sign up</Link>
          </DropdownMenuItem>
        )}
        <DropdownMenuItem asChild className="min-h-11">
          <Link to="/creator-register" className="font-medium text-link">For creators</Link>
        </DropdownMenuItem>
      </DropdownMenuContent>
    </DropdownMenu>
  );
}

/** The search text's limits (the API's validator; tracks.types.ts has the same, kept out of the entry chunk's imports). */
const SEARCH_MIN = 2;
const SEARCH_MAX = 100;

/**
 * D53 (PD85, DS6): catalog search in the header. From page-lg a search box (Enter opens `/search?q=`); below it a 44 px
 * magnifying-glass link to the search page, so the folded header gains one target only. One wrapper carries the tour's
 * anchor at every width. On `/search` the box shows the current text.
 */
function HeaderSearch() {
  const navigate = useNavigate();
  const { pathname, search } = useLocation();
  const onSearch = pathname === "/search";
  const current = onSearch ? (new URLSearchParams(search).get("q") ?? "") : "";

  function submit(e: FormEvent<HTMLFormElement>) {
    e.preventDefault();
    const text = String(new FormData(e.currentTarget).get("q") ?? "").trim();
    if (text.length < SEARCH_MIN) {
      navigate("/search");
      return;
    }
    navigate(`/search?${new URLSearchParams({ q: text }).toString()}`);
  }

  return (
    <div data-tour="public-search" className="flex items-center">
      <form role="search" aria-label="Site search" onSubmit={submit} className="relative mr-2 hidden page-lg:block">
        <Search className="pointer-events-none absolute left-3 top-1/2 h-4 w-4 -translate-y-1/2 text-muted-foreground" aria-hidden="true" />
        {/* key: a new search elsewhere refills the box. */}
        <input key={current} type="search" name="q" defaultValue={current} maxLength={SEARCH_MAX} autoComplete="off"
          aria-label="Search" placeholder="Search music"
          className="surface-well h-11 w-56 rounded-md border border-input pl-9 pr-3 text-sm placeholder:text-muted-foreground
                     focus-visible:outline-none focus-visible:ring-2 focus-visible:ring-ring" />
      </form>
      <Link to="/search" aria-label="Search" aria-current={onSearch ? "page" : undefined}
        className={cn(HEADER_LINK, QUIET_LINK, "min-w-11 shrink-0 justify-center px-0 min-[400px]:px-0 page-lg:hidden")}>
        <Search className="h-4 w-4" aria-hidden="true" />
      </Link>
    </div>
  );
}

/**
 * The three charts, in a menu (D64, PD160). It opens on a click, Enter, Space or the Down key, never on hover, and Escape
 * gives the focus back. The button is the current section on every `/charts/*` page (D24 DP9), a genre's chart too; the
 * open chart is the current page in the list. Each item is named by its chart; what the chart holds is its description.
 */
function ChartsMenu({ className }: { className?: string }) {
  const { pathname } = useLocation();
  const id = useId();
  const active = pathname.startsWith("/charts/");
  return (
    <DropdownMenu modal={false}>
      <DropdownMenuTrigger asChild>
        <button type="button" aria-current={active ? "true" : undefined}
          className={cn(navClass({ isActive: active }), "gap-1", className)}>
          Charts
          <ChevronDown className="h-4 w-4" aria-hidden="true" />
        </button>
      </DropdownMenuTrigger>
      <DropdownMenuContent align="start" className="w-72 max-w-[calc(100vw-2rem)]">
        {WEEKLY_CHARTS.map((slug) => (
          <DropdownMenuItem key={slug} asChild className="min-h-11">
            <Link to={`/charts/${slug}`} aria-current={pathname === `/charts/${slug}` ? "page" : undefined}
              aria-describedby={`${id}-${slug}`} className="flex-col items-start gap-0.5 py-2">
              <span className="font-medium">{CHART_TITLES[slug]}</span>
              {/* Out of the name, and read as the description: a description may point at hidden text. */}
              <span id={`${id}-${slug}`} aria-hidden="true" className="text-xs text-muted-foreground">{CHART_DESCRIPTIONS[slug]}</span>
            </Link>
          </DropdownMenuItem>
        ))}
      </DropdownMenuContent>
    </DropdownMenu>
  );
}
