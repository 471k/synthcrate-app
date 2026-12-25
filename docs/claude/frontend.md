# Frontend Instructions — React 19 + Redux Toolkit

> Load this file when working on anything inside `frontend/`.
> Building or changing a public catalog page (charts, genre, track, release, creator, search, player, the track row)?
> Also load `docs/claude/ui-reference-2026-11-28.md` for structure and Beatport/Traxsource benchmarks. This file wins
> on anything visual.

Rewritten in the extraction (2026-11-26) for the shell that remains: the template's tattoo-studio features
(bookings, schedule, clients, designs, forms, deposits and payments, studios), its tenant header and its studio
SignalR groups are gone, and so are the rules that only applied to them.

---

## Project Layout

```
frontend/src/
├── app/
│   ├── store.ts                root Redux store
│   ├── router.tsx              React Router setup + role guards (exports `routes` for tests)
│   └── hooks.ts                typed useAppDispatch / useAppSelector
│
├── features/                   one folder per domain
│   ├── artists/                the creator's profile, portfolio and social tab (artistsApi.ts)
│   ├── auth/  public/  reviews/  social/  notifications/  feedback/  moderation/
│   ├── help/                   Help content, search, tours (helpContent.ts, tours/)
│   ├── platform/               the admin back office (platformApi.ts)
│   └── billing/  promo-codes/  dormant: routed only when their switch is on
│
├── shared/
│   ├── api/baseQuery.ts        the one base query: auth header, refresh, session expiry
│   ├── config/features.ts      build-time mirror of the backend's feature switches
│   ├── components/             Button, DataTable, NavDrawer, AppSidebar, ...
│   ├── hooks/                  useSignalR, useCurrentUser, usePermission, ...
│   ├── utils/                  formatDate, formatCurrency, cn()
│   └── types/                  global TypeScript types (roles.ts, navItem.ts)
│
└── layouts/
    ├── ClientLayout.tsx        the listener's shell
    ├── ArtistLayout.tsx        the creator's shell (menu from artistNavSections.tsx)
    ├── OwnerLayout.tsx         the dormant label manager's shell
    └── AdminLayout.tsx
```

The layout file names are the template's; the roles they serve were renamed (`Role` in `shared/types/roles.ts`).

---

## Navigation (sidebar)

Every role layout renders the same vertical, Cloudflare-style sidebar. Do not hand-roll a top nav in a layout,
and do not add a flat `NavItem[]` — add entries to the layout's `NavSection[]`.

```
shared/types/navItem.ts            NavItem (link) · NavGroup (expandable, has children) · NavSection (labelled block)
shared/components/SidebarNav.tsx   renders sections + groups; `collapsed` = icon rail, `touch` = 44px rows
shared/components/AppSidebar.tsx   desktop (lg+) sticky, scrollable aside; Collapse button + Ctrl/Cmd+B; persists "sidebar-collapsed"
shared/components/NavDrawer.tsx    below lg: hamburger + Sheet rendering the same SidebarNav
shared/hooks/useNavShell.ts        drawer open state + onboarding-tour reveal (pass to HelpMenu.onBeforeTourStep)
shared/utils/navSections.ts        withNavBadges / pruneNavSections / flattenNavItems / active-route helpers
layouts/artistNavSections.tsx      the creator's menu
```

Rules when adding a menu item:

- Put it in the category it belongs to (a `NavGroup` for 2+ related pages, a plain `NavItem` for a
  standalone destination) under a labelled `NavSection`. Keep the most-used destinations top-level.
- Layout header is a fixed `h-14`; `AppSidebar` sticks at `top-14` and is `100vh - 3.5rem` tall. Keep both in sync.
- A link that needs an onboarding-tour target keeps its `tourId` (`<role>-<thing>-nav`). The sidebar
  opens the group / expands the rail for that step automatically — the `-nav"]` selector suffix is
  what triggers it, so don't rename that convention.
- Live counts go through `withNavBadges(sections, { "<Item label>": count })`; a folded group shows
  the sum of its children.
- `end: true` on any item whose href is a prefix of a sibling's (e.g. `/platform` vs `/platform/plans`),
  otherwise both highlight.
- **A link to a dormant module's page is spread in only when its switch is on** (`...(FEATURES.billing ? [...] : [])`),
  like the route itself. A link to a page with no route is a bug: the extraction found the admin menu still
  linking to the deleted Studios and Reports pages.

---

## Feature switches (dormant modules)

The backend maps a dormant module's endpoints only when `Features:<Module>:Enabled` is true (architecture.md,
"Feature switches"). `shared/config/features.ts` mirrors that at build time:

```typescript
export const FEATURES = {
  billing:    on(import.meta.env.VITE_FEATURES_BILLING),
  payments:   on(import.meta.env.VITE_FEATURES_PAYMENTS),
  promoCodes: on(import.meta.env.VITE_FEATURES_PROMOCODES),
  referrals:  on(import.meta.env.VITE_FEATURES_REFERRALS),
} as const;   // "true" turns one on; anything else, or unset, is off
```

- A dormant module's routes, nav entries, tour steps and queries are behind its flag. A query that would call an
  unmapped endpoint is skipped (`useGetSubscriptionQuery(undefined, { skip: !FEATURES.billing })`).
- There is no config endpoint, so the server and the build are kept in step by deployment configuration: turn a
  module on in both. A test that needs a module on mocks the module (`vi.mock("@/shared/config/features", ...)`).
- `app/__tests__/router.test.tsx` pins that no dormant route is registered while the switches are off;
  `router.billing.test.tsx` mocks Billing on.
- **Public pages of a dormant module (UX9, 2026-11-28):** `/pricing` and `/refund-policy` describe the Billing module,
  so `router.tsx` renders them only while `FEATURES.billing` is on and sends them home (`<Navigate to="/" replace />`)
  otherwise; the footer's Refund Policy link follows the same flag, and `shared/seo/siteRoutes.ts` keeps both out of
  `STATIC_ROUTES` (so `prerender-meta.ts` writes no HTML for them) unless `VITE_FEATURES_BILLING=true`
  (`BILLING_ONLY_ROUTES`). No nginx rule: the switch is build-time. The tattoo-era `/features` and `/faq` pages were
  deleted: the SPA redirects them home and nginx answers `301 /` first (`absolute_redirect off`, relative Location).

## Placeholder brand assets

Generated, not drawn, until design supplies a logo (UX6, UX9). Both scripts use the Playwright Chromium the repo
already has and are run by hand, never by `pnpm build`:
- `scripts/generate-og-image.mjs` → `public/og-image.png` (1200×630, under 300 KB, the default share image). Its tagline
  mirrors `SITE_TAGLINE`. Since D64: the Pressing canvas, a record with its rings of light, and the three self-hosted fonts,
  embedded and checked like the app icons'. No text under 28 px.
- `scripts/generate-app-icons.mjs` → `public/icons/icon-192.png` and `icon-512.png`: the Bodoni Moda "S" in `#6CFF3A`
  on `#131314` (D63). The font is embedded as a `data:` URL (Chromium refuses a `file://` font from a `setContent` page), and
  the script refuses to write an icon if the font did not load.
- `public/favicon.svg` is hand-written (the same green "S" on a charcoal rounded square).
`scripts/__tests__/brandAssets.test.ts` pins the sizes and that the old marks are gone.

---

## Redux Store Structure

```typescript
// app/store.ts
reducer: {
  auth: authReducer, ui: uiReducer, notifications: notificationsReducer,
  // one RTK Query reducer per api slice: authApi, artistsApi, filesApi, publicApi, savedImagesApi, reviewsApi,
  // socialApi, notificationsApi, feedbackApi, moderationApi, helpApi, onboardingApi, platformApi,
  // and the dormant billingApi, promoCodesApi
}
```

The store resets every API cache when the signed-in user changes, so one person's data never shows for the next.

Always use typed hooks from `app/hooks.ts`, never raw `useDispatch`/`useSelector`.

---

## RTK Query Pattern

One `createApi` call per domain, in `features/<domain>/<domain>Api.ts`, always on the shared `baseQuery`
(`shared/api/baseQuery.ts`), which adds the bearer token, refreshes it, and handles an expired session. Never write
a second `fetchBaseQuery`.

```typescript
// features/artists/artistsApi.ts
export const artistsApi = createApi({
  reducerPath: "artistsApi",
  baseQuery,
  tagTypes: ["Artist"],
  endpoints: (builder) => ({
    getMyArtist: builder.query<ArtistResponse, void>({
      query: () => "artists/me",
      providesTags: ["Artist"],
    }),
  }),
});
```

---

## Auth Slice

```typescript
// features/auth/authSlice.ts
interface AuthState {
  user:                User | null;
  token:               string | null;
  refreshToken:        string | null;
  role:                Role | null;
  pendingReferralCode: string | null;   // dormant Referrals
}
```

There is no tenant id: the token carries no tenant claim, and no request sends an `X-Tenant-Id` header.

**Signing out (D68).** Every "Log out" and "Sign out" uses `useSignOut()` (`features/auth/useSignOut.ts`): it clears the
client at once and tells the server without waiting, so it works offline. Plain `logout()` is only for a session the
server has ended already (`baseQuery.ts`). `baseQuery` drops a renewal's answer that arrives after a sign-out. The page
guard sends somebody whose session expired to `/login?reason=session_expired` (`SignInRedirect`).

**Local dev auto sign-in (2026-11-29).** `src/dev/` holds `devAutoSignIn.ts` and `DevRoleSwitcher.tsx`. `main.tsx`
loads them only when `import.meta.env.DEV && VITE_DEV_AUTO_SIGNIN === "true"` (the run skill's `start.sh` sets it):
before the first render, with no stored session, it calls `POST /api/v1/dev/sign-in` for the remembered role
(`localStorage["dev-sign-in-mode"]`: `listener`, `creator` (default), `admin` or `signed-out`) and dispatches
`setCredentials` with the ordinary tokens. The switcher sets the mode, dispatches `logout` and reloads. An existing
session is never replaced. Production builds contain none of it: `import.meta.env.DEV` is `false` there, so Vite drops
both dynamic imports (verified with the flag set at build time: no match in `dist`). Playwright e2e expects a signed-out
start, so point it at a Vite without the flag.

---

## Role-Based Route Guards

```typescript
// app/router.tsx: each section of the app sits behind a RoleGuard
{ path: "platform", element: <RoleGuard allowedRoles={[Role.Admin]} />, children: [...] },
{ path: "artists",  element: <RoleGuard allowedRoles={[Role.Creator, Role.LabelManager, Role.Admin]} />, children: [...] },

// The home each role lands on (getRoleRedirectPath), interim until the risk-areas run builds real ones:
// listener      → /discover
// creator       → /artists/me
// label_manager → /artists/me
// admin         → /platform

// shared/hooks/usePermission.ts — use this for conditional UI rendering
export function usePermission(requiredRole: Role): boolean
```

A route guard decides who may open a page; what rows they see is the server's ownership rule.

## Admin Feature Slice

All admin platform data lives in `features/platform/` (`platformApi`). The always-on pages are the platform
overview, Live Traffic, the audit log, Help insights and plan management; Feedback and Moderation have their
own feature folders. The subscription, revenue and referral pages there are dormant (Billing, Referrals).

Do NOT add admin platform queries to `billingApi` — keep them in `platformApi`.

---

## SignalR Hook

```typescript
// shared/hooks/useSignalR.ts: no arguments; the server puts the connection in its user's group on connect
export function useSignalR() {
  // connects to /hubs/notification and refreshes the notification cache on "NotificationReceived"
}
```

Handlers must have a block body: a single-expression arrow returns dispatch's value, which SignalR's client
tries to send back as an invocation result. Support threads (`useSupportHub`) and Live Traffic open their own
hubs.

---

## Money formatting (dormant pages only)

Only the dormant billing and promo-code pages show money. They format it with `formatCurrency`/`MoneyInput`
(`shared/utils/formatCurrency.ts`, `shared/components/ui/money-input.tsx`); never hard-code a currency or a
locale in a component. The template's per-studio currency rules, deposit and payment UI (`PaymentMethodSelector`,
the POK checkout widget, cash deposits) went with the tattoo domain; monetization will set SynthCrate's own.

**Environment variables (never hardcoded in source):**

```
VITE_PUBLIC_URL               — the site's own address (canonical links, og:image); localhost when unset (E1)
VITE_CONTACT_EMAIL            — the contact address; unset sends contact links to /contact (E4)
VITE_FEATURES_<MODULE>        — dormant module switches, see "Feature switches"
VITE_GOOGLE_CLIENT_ID / VITE_APPLE_CLIENT_ID — OAuth sign-in; the Apple button shows only when it is set
```

They go in `.env.local` (gitignored). A `.env.example` with placeholder values is committed.

---

## Typography, radius and breakpoints

**Fonts.** The body family is **DM Sans** (`--font-sans`, `font-sans`); page titles are **Bricolage Grotesque 700**
(`--font-display`, `font-display`, D63); the SynthCrate wordmark is
**Bodoni Moda 700** through its own token `--font-wordmark` (`font-wordmark`), whose one consumer is
`shared/components/Wordmark.tsx`. Use `<Wordmark />` wherever the product name is a brand mark. Never put
Bodoni in `--font-sans` and never use `font-wordmark` anywhere else: docs/03 says ornamental lettering is
for the wordmark only, and `shared/__tests__/typography.test.tsx` fails on a second consumer. Fraunces is
gone entirely.

- **The headline face is for page titles only:** every `h1`, and a `CardTitle` where it is its page's main title
  (sign-in, both sign-ups, the password and email pages), always as `font-display … font-bold tracking-tight`. Body, controls,
  tables and small headings stay DM Sans. Dormant pages are untouched.
- **More of it on the public pages (D64):** the home page's section titles, its featured track and its chart ranks; the
  privacy and terms pages' `h2`; 36 px (`text-4xl`) for the release, creator, genre, chart, Discover and search titles. A **track's
  title** takes its size from `titleSizeClass(title, "home" | "track")` (`shared/utils/displayTitle.ts`): one step smaller
  over 28 characters and two over 60, in rem, never cut. The allowed files are listed in the typography test.
  A letter the file lacks falls back to DM Sans. The typography test fails on an `h1` without it and on any other use.
- **Only the faces the scale names load:** DM Sans 400/500/600, Bricolage Grotesque 700 and Bodoni Moda 700, as self-hosted woff2
  in `public/fonts/` with their OFL licence files beside them (docs/11; see `public/fonts/README.md`).
  There is no 700 DM Sans face: `font-bold` resolves to the 600 face. If the scale ever names 700, add
  the face deliberately. There are no italic faces, so `italic` renders a synthesised oblique.
- **No third-party font origin** (Google Fonts was removed), so a future Content-Security-Policy needs no
  `font-src` exception.
- `index.html` preloads only `dm-sans-400.woff2`.

**Radius (D63).** `rounded-sm` 6px (a part inside a control), `rounded` 8px (and toasts), `rounded-md` 10px (buttons and
fields), `rounded-lg` 12px (dialogs, notices), `rounded-xl` 16px (cards). In Tailwind v4, `--radius` only reaches the bare
`rounded` utility and the toast variable; the others read the `--radius-*` scale. `rounded-xs` stays Tailwind's 2px and
`rounded-full` is a shape (pills, avatars, dots).

**Breakpoints: two sets, each with its own job.**

| Variant | Width | Job |
|---|---|---|
| `sm:` / `md:` / `lg:` | 640 / 768 / 1024 | **The shared shell** (sidebar, header, drawer), unchanged. The JS in `shouldOpenNavDrawerForTourStep.ts` and `OnboardingTour.tsx` hard-codes 640 and 1024 to match. |
| `page-sm:` / `page-md:` / `page-lg:` | 420 / 800 / 1100 | **Page content** from the After Hours four-role CSS. The prototype writes them as max-width queries, so `max-page-md:` (below 800) is the direct translation of "below 800px it stacks". |

docs/03 says to keep the existing shared shell and use the four-role values as content-driven page
breakpoints, so `lg` still means 1024. **The token JSON's 720/1050 are legacy metadata: never use them.**

**Which set new code uses:** `page-*` for any page-level layout band (when a page's columns stack, where a
page's grid changes). `sm:` / `md:` / `lg:` only for the shell, or inside a component that has its own
reason to differ from the page, and say that reason in a comment.

**Authenticated pages.** The rule: a page's
columns stack below 800 (`sm:grid-cols-N` → `page-md:grid-cols-N`, and title/actions rows likewise); a side
column joins at 1100 (`lg:` → `page-lg:`), so **a 1024–1099px window gets the stacked layout**; a small control
pair goes side by side at 420 (`page-sm:`). Deliberately left on the shell scale: page header and scope-bar
gutters (`px-4 sm:px-6`, which must line up with the shell header's own gutter), anything inside a fixed-width
card (the viewport is the wrong measure there), sheet widths (the sheet primitive's own), and component-internal
layout (`DataTable`'s card/table switch, `ConnectionRow`).

**The public product pages follow the same rule** (the creator's public page, Discover, the portfolio feed), so a
visitor sees the same column count on a creator's work signed in or out. Left on the shell scale there: the image
lightboxes' split (`md:`, sized to the dialog's own `max-w-3xl` = 768px, not to the page) and the horizontal
scrollers' gutter bleed (`-mx-4 px-4 sm:mx-0 sm:px-0`). **The marketing pages stay out** (pricing and
legal; the features page was deleted in UX9).

**Target sizes: 44px and 46px are project targets, not WCAG.** docs/03 sets frequent controls at a
46px minimum height, with 44px as a comfortable-target project goal. WCAG 2.2 AA (2.5.8) is **24x24 CSS px
with spacing exceptions** (docs/08). Never describe 44 or 46 as a WCAG or AA requirement in a comment, PR
or test name. Check width and spacing too, not height alone.

---

## Public catalog layout (UX1, 2026-11-28)

`features/public/components/PublicCatalogLayout.tsx` is the one shell of the public catalog: `/` (signed out),
`/charts/*`, `/genre/*`, `/track/*`, `/release/*`, `/artist/*` and `/discover`. It renders `PublicPageHeader`,
`<main id="main-content">` and `SiteFooter`; the palette comes from the app-wide scope below. `width="narrow"` (default, `max-w-3xl`) is the reading width of the track, release, genre, chart and
creator pages; `width="wide"` (`max-w-6xl`) is the home page's multi-column width and, since D24, `/discover`'s
(a dense table from `page-lg`). `density="compact"` trims the top padding to `pt-6` (default `py-10`); only Discover
uses it (D26 DP14: 11 rows on a 1280×900 screen then; 10 since D48, below). **Discover's filters and Sort (D48:
PD88, PD91, DA3, DA4; D49: PD97, DB1, DB2; D37 AI4's row of five is gone):** four filters, Genre, Made with, Vocals
and AI use (the filter was "AI label" under PD63; its values and `?classification=` are unchanged), and Sort. One
`SortSelect` component renders Sort in three places, each with its own id, and CSS shows one at a time:

- **`discover-sort`, the list's header row**, from `page-lg`, **whenever the list has tracks, filtered or not
  (PD97)**: `TrackList headerStart` is one `flex items-center justify-between gap-3` cell that ends with an inline
  "Sort" label and a 44 px trigger (`w-40`). Unfiltered it starts with the count; with a filter set it starts with
  an `aria-hidden` "Title" (DB1), and the count stays on the line with the chips. Sort is at the same x and width in
  both views, so it doesn't move when the visitor sets or clears a filter.
- **`discover-grid-sort`, the filter grid**, only from `page-md` to `page-lg` (three columns; AI use and Sort on
  the second line). From `page-lg` the grid is always `page-lg:grid-cols-4` and its Sort cell is always
  `page-lg:hidden`.
- **`discover-sheet-sort`, the Filters sheet**, below `page-md`, with the four filters.

**No tracks, no Sort from `page-lg` (DB2):** an empty catalog, a filter that matches nothing, a failed request and
any first load show the four filters and no Sort control from `page-lg` (there is no header row, and nothing to
sort); the grid already has its final shape while loading, so the row never reflows (D48-C1, now for filtered loads
too). jsdom applies no CSS, so in Vitest both the grid's and the header's Sort are in the DOM: scope queries with
`within(track-list-header)`.
**The compact filter bar (D54, PD122):** in the grid (`page-md` up) `FilterSelect` is `compact`: the facet's name sits
inside the trigger as an `aria-hidden` muted prefix ("Genre  All"), the `Label` stays for the accessible name with
`sr-only`, and the trigger keeps `border-input` (3.99:1 light, 4.46:1 dark: never a fainter border). The value
truncates in its own wrapper, because Radix's `SelectValue` drops `className`. The Filters sheet keeps the visible
label above. Sort is not a filter and keeps its label: in the grid its cell takes `-mt-6`, so its trigger lines up with
the filters beside it (D54-C1).
**One height (D62, N54):** in the grid a filter's hint is `sr-only` (it still describes the select), so all five filters
are their 44 px trigger and share one top and one bottom edge. Only the Filters sheet shows hints. Between `page-md` and
`page-lg` the grid's two rows are `gap-y-8` apart, which keeps Sort's lifted label clear of the Vocals filter.
**Spacing (DA4, F5):** with Sort in the header, the list wrapper is `page-lg:mt-3` and the filter grid
`page-lg:mt-4`: the five-lines key starts 12 px under the filters and the column labels' text box 50 px under them, and the
lede's text was 24 px above the filter labels' until D54; the filters' triggers start there now. Filtered, the line with
the chips sits in between too (118 px from the filters to the column labels). **Density:** the header row is 53 px with
the 44 px control (25 px before), the list starts at y = 286 at 1280×900 (306 before D62 hid the filters' hints; D58's key had added 24 px
to D54's 282) and 10 rows fit whole (PD40 allows 10; the guard in
`e2e/public-page-breakpoints.spec.ts` is 10, with the list top at most 286). **Filtered (D49):** the list starts at
y = 354 (374 before D62) and 9 rows fit whole, as before; the same
spec guards "at least 9", with the list top at most 354. The count in the header row keeps `text-foreground`:
it is data, and the column labels beside it are `text-muted-foreground` labels. **Every new public catalog page
uses `PublicCatalogLayout`** rather than building its own header/main/footer.

**The home page (D64, PD158, PD159).** `HomePage`, `width="wide"`: a first screen with one featured track, "How it was
made" (its five parts, each a line in a channel, with the words), Top 10, Staff picks, Hype 10, New tracks, Genres, and
"Upload your music". It makes the same five reads as before.
- **The featured track** (`features/public/featuredTrack.ts`): the entry whose rank **is 1**, else the first staff pick, else
  the newest track; "No. 1 this week", "Staff pick" or "New" says which. It waits for every better source to answer or fail
  (`featuredWhenSettled`), and is kept once chosen, so the first screen never swaps tracks. A No. 1 plays in the Top 10's
  queue; the others alone. With nothing at all, the page is its `h1` and one empty state.
- **The record** (`shared/components/RecordArt.tsx`): the cover as a sleeve with its disc half out. Two rings of light on
  the disc, and one around the big play key, turn **only while that track plays**, stop where they are on pause, and never
  move below `page-md` or under reduced motion. The rule is CSS (`flare`), driven by `data-playing`.
- **Charts are plates:** `TrackList variant="plate"` inside a `surface-plate`, two columns from `page-lg`, filled downwards.
  A plate row has a 48 px cover, the title, the track's five lines in a channel (the provenance button itself), a round
  play key and the menu, all visible without hovering. Below `page-md` the channel gives way and the menu's first line says
  how the track was made. The title keeps at least 72 px at 320. In a list under 12rem wide (200% text on a phone) the
  cover goes and the keys take a second line.
- **Crates:** `TrackCrate` (staff picks, new tracks) is a channel that scrolls sideways, by touch, scrollbar and keyboard: a
  square cover with its disc showing behind (`CrateSleeve`), title, creator, "Fully AI" / "AI-assisted". No arrows, no
  autoplay. The creator page's releases use the same sleeve in a grid.

**The track page (D64).** `width="wide"`: the record (its sleeve links to the release), the title, the creator, the
`ProvenanceBadge`, then the row of the big play key, `Share` (or `Copy link` where the browser can't share;
`useShareTrack`, shared with the row's menu), `Report`, and `Manage this track` for admins. Release, genre, released and
length sit in one `<dl>` channel (`data-testid="track-facts"`); a value the track lacks is left out with its name.
`TrackOriginBlock` is two plates side by side from `page-lg`, declared first; its list of parts follows its own box
(container queries at 14rem and 26rem), so it also fits at 200% text on a phone. The detection meter's fill is `bg-foreground`:
green would read as "good", and blue and orange belong to the five lines.

**Chart and result-type links** use `LinkTabs` (`shared/components`): the look of `TabsList`, but links in a `<nav>` with
`aria-current="page"`, because each has its own address. Lists on those pages stay flat on the page, with hairlines.

**Track lists (D24, 2026-12-02).** Every catalog list of tracks renders `TrackList` + `TrackRow`
(`features/tracks/components/catalog/`): Discover, the charts, the genre, creator and release pages, and the home
page's lists. Never hand-build a track `<li>` again.
- `TrackList` sets `variant` (`table`: genre, released and length cells from `page-lg`, under an `aria-hidden`
  column header; `compact`: none, those values move into the row's actions menu) and `columns` (a page drops a
  column every row would repeat: the genre page has no genre column, the release page only length). The column headers
  are plain labels (PD157): normal weight, the default cursor, no hover style, no icon, no `aria-sort`; Sort is the
  control. "Length" and its values end at the same edge (measured, 0 px apart). `ordered`
  renders an `<ol>`. No outer border; hairlines use `divide-rule`. `headerStart` replaces "Title" as the header row's
  first cell and is read by screen readers (the column labels stay `aria-hidden`): Discover puts its result count there
  when no filter is set, and hides its standalone count line from `page-lg` (D26 DP13). With filters, the line with the
  chips stays and the header cell says "Title" (its own `aria-hidden` span, D49 DB1), followed by Sort like the
  unfiltered one.
- `TrackRow`: optional `leading` (rank and movement, a track number), `showCover`, `showCreator`. The row is
  56 px. **Stretched link:** the title link's `::after` covers the row, so the whole row opens the track and the
  link's name is the title alone; every other control in the row (creator, genre, provenance, actions) is
  `relative z-10` so it stays its own target and tab stop, in visual order.
- **Empty cells (D48 DA1):** a column the list shows but the row has no value for renders a dash (`—`,
  `aria-hidden`) plus an `sr-only` "Genre: not set" (or "Released: not set", "Length: not set"), so no cell is blank
  under its header. Never a default and never a guess. Only the list's own `columns` get one (a release page's rows
  show length alone), and the actions menu's info block still lists only the values a row has.
- **Row tag (D48 PD90, DA2):** when `aiClassification` is known, a small text tag from `CLASSIFICATION_LABELS`
  ("Fully AI" / "AI-assisted") follows the title on the title's line, in `table` and `compact` rows, on every surface
  that uses `TrackRow` (`data-testid="row-ai-tag"`; `rounded-full border border-border px-2 text-xs
  text-muted-foreground`, no colour-only meaning). Title and tag share a `flex min-w-0 items-center gap-2` line: the
  title keeps `truncate` and shrinks first, the tag is `shrink-0`, so a long title never wraps and never hides the tag.
  The tag is plain text under the stretched link (no `z-10`): a click on it opens the track, and it is not part of the
  link's name. It is 18 px tall on a 24 px line, so the row stays 56 px. A row whose track has no
  classification (no provenance) shows no tag. **Release pages carry the label since D49 (PD100):**
  `PublicRelease.tracks[].aiClassification` (the public release payload's `AiClassification`, mapped as on chart
  rows), so their rows show the tag like every other list's. `RowProvenance` is unchanged.
- **The tag gives way on a narrow row (D48-C2, a Code decision that narrows DA2's "on every surface").** The row's
  text column is a size container (`@container`), and the tag is `hidden @[9.5rem]:block`: it shows only when that
  column is at least 152 px (the widest tag, 81 px, its 8 px gap, and 63 px of title). Without this the `shrink-0`
  tag took the whole column on a chart row at 360 (60 px of text column then) and the title, the row link's only visible
  name, had no width at all. Measured text columns: Discover, genre and creator rows 156 px at 360 (tag shown, also
  at every wider width); chart rows 104 / 134 / 158 px at 360 / 390 / 414 since D69 put the movement under the rank
  (tag at 414), and 128 px from `page-lg` (no tag; shown between `page-md` and `page-lg`, 468 px); home rail rows
  120 / 150 px at 360 / 390 and 121 / 139 px at 1100 / 1280
  (no tag; shown at 414, 174 px, and at 800, 560 px); release page rows (no cover, no creator line) 172 / 202 /
  226 px at 360 / 390 / 414, 580 px at 800 and 520 px from `page-lg` (tag shown at every width; D49,
  `e2e/track-row-tag.spec.ts`). Where the tag is hidden the label is still the first line of
  the provenance toggletip. Browsers that still apply layout containment to `container-type` (before the 2024 spec
  change) make the text column the stretched link's containing block, so there a click opens the track only from
  the title's column; Chromium 159 and Firefox 159 were checked and cover the whole row.
- **Rows in a narrow list (D69, PP2, PD212).** `TrackList` is a size container. In a list under 17rem wide (a 390 px phone
  from about 132 % text; never at normal text size) a `table` row takes two lines: the rank and the text, then play,
  provenance and the actions menu on one line. The cover goes, and `PlayButton`'s `overlay` turns into a bordered button there. On charts below
  `page-md` the movement sits under the rank (`Place` in `ChartPage`, `data-testid="chart-place"`); `TrackRowSkeleton`
  takes `leading="place"` for the same shape. `e2e/rows-on-phones.spec.ts` holds covers, titles and 125 to 200 % text.
- **Catalog-list type scale (DP10):** title 16 px semibold (`text-base font-semibold`), meta 12 px (`text-xs`).
- **Targets (D62, WCAG 2.5.8):** every target in a row is at least 24 px. The creator link is 16 px of text plus 8 px of
  padding below it, given back by the line's `-mb-2`, so the row keeps its height; `e2e/track-row-tag.spec.ts` runs axe's
  `target-size` rule on Discover, a chart and a genre page.
- `RowProvenance` is the compact provenance form (a 44 px icon toggletip, no new package; its name shows under the icon on
  hover and keyboard focus, never on touch, D62); the track page keeps
  `ProvenanceBadge` (the header pill) and shows `TrackOriginBlock` (D39 LD1/LD2): one "How this track was made"
  section with "Declared by the creator" (`DeclaredPart`) and "Detected" (`DetectedPart`, the listener's condensed
  detection; the creator view keeps `AiDetectionPanel`). `TrackRowActions`: Share (only with `navigator.share`), Copy link,
  Report (`ReportDialog`, controllable, mounted only while open).
- **Skeletons (DP11):** a list that loads on its own shows `TrackRowSkeleton` at the row's final height (Discover,
  charts, the home page's lists); a page that waits on one read (genre, creator, release) keeps its page-level
  loading line.

## Theme and brand mark (D63, PD161, PD162; UX6)

**One palette, dark for everyone.** The Pressing theme's values are declared once, in `@theme` in `index.css`, so they sit
on `:root` and everything inherits them: pages, Radix portals, toasts, and `index.html` before React mounts. There is no
scope, no `data-theme` and no light set, and nothing reads `prefers-color-scheme`. `pressingTheme.test.ts` fails if any other
selector sets a `--color-*` token.

- `AppThemeScope` (`main.tsx`) is only the box that paints the canvas: `min-h-screen bg-background`.
- `:root { color-scheme: dark }` and `<meta name="color-scheme" content="dark">` make native controls, scrollbars and the
  first paint dark.
- **A `dark:` class always applies** (`@custom-variant dark (&:where(*))`). Old pairs such as `text-red-700
  dark:text-red-400` therefore paint their dark half. Don't write new ones: use a token.
- Playwright runs one project, `chromium-dark`. `e2e/dark-only.spec.ts` compares every element's painted colours on a light
  and a dark device. If a light theme ever returns, bring the second project back with it.
- Embeds and the crawler shell are API-rendered and don't load `index.css`. The embed card repeats five of the palette's
  values in its own `<style>` (PD174, `SeoRendering.cs`; `SeoTests` pins them, `embed-card.spec.ts` runs axe on it); the crawler shell has no style. The user
  manual repeats the palette too and is dark for everyone since D64 (no theme button; `userManual.test.ts` compares it with
  `@theme`). Its print rules are black on white.

The palette is SynthCrate's own design (PD161): don't adjust a value toward another site's.

The header's brand mark is `Wordmark variant="monogram"` (a Bodoni "S", `aria-hidden`; the link carries the name),
shown only where the full wordmark is hidden. It is a **placeholder pending a real logo**.

**The public header folds (D26 DP15).** `PublicPageHeader` measures its inner row with `useHeaderFold`
(`HEADER_FOLD_BELOW_REM.public` = 17rem, measured for D69; the hook also folds on real overflow). Signed out it has three
states (PD197, `e2e/phone-menu.spec.ts`):

| Header | In the row, after the brand | In the "Menu" |
|---|---|---|
| From `sm`, fits | Search, Discover, Charts, Sign in, Sign up, For creators | no Menu |
| Below `sm`, fits | Search, Discover, Sign up, Menu | Top 100, Hype, Staff picks, Sign in, For creators |
| Folded (enlarged text) | Search, Discover, Menu | the same, and Sign up |

The `sm` switch is classes, so nothing jumps on load; folding is the measured value. One `SiteMenu` (`aria-label="Site menu"`,
the icon alone below 400 px) is told whether it holds Sign up (`withSignUp`). Signed in there is no Menu: Charts shows on
phones too and hides only while the row is narrow, and the account menu always stays (the `HeaderActions` "save at
least two controls" rule). Below `sm` the links have no gaps between them (PD213).

**The public header and footer since D48 (PD92, DA5, DA6, DA7).**

- **Contained row (PD92).** The header's inner row (`data-testid="public-header-row"`, the element
  `useHeaderFold` measures) is `mx-auto w-full max-w-6xl px-4 py-1.5`, the wide page content's width and padding,
  so the wordmark's left edge is the content's on a wide page (Discover, the home page): 80 px at 1280, 400 px at
  1920, checked to 1 px in `e2e/public-header-footer.spec.ts`. The `<header>` itself keeps the full-width
  background and border, and its 57 px height. On a `narrow` page (`max-w-3xl`) the row is wider than the content,
  as the home page's rails are.
- **Charts is a menu (D64, PD160).** `ChartsMenu`: a button that opens Top 100, Hype and Staff picks
  (`WEEKLY_CHARTS` in `plays.types.ts`), each with its description. It opens on click, Enter, Space and Down, never on
  hover. On `/charts/*` the button has the green line and `aria-current="true"`; the open chart's item has `"page"`.
  "For creators" is a grey key and the search box a channel. After a resize across 400 px the header can hold the old
  width's styles for one frame (also before D64): a browser test must wait two frames before it measures.
- **Current section (DA7).** The inline nav link with `aria-current="page"` keeps its weight and colour and adds a
  2 px line in `bg-primary` under its text (`ACTIVE_LINK`: an `after:` pseudo-element at `inset-x-3 bottom-1.5`,
  inside the 44 px link). The line is a non-text indicator: primary on the canvas is 14.15:1 (3:1 needed). The "Site menu"
  button gets the line and `aria-current="true"` on `/charts/*` (D69); its items mark the open chart with weight and colour only.
- **Initials circle.** Theme tokens, not raw `violet-*`: `bg-primary/15 border text-link`, hover
  `bg-primary/25`. Its border is the default `--color-border`. Initials on the circle: 11.01:1 at rest (alpha composited
  on the canvas first).
- **Account menu (DA5, DA6).** The email, then one home item, "Help", "Sign out". The home item is "Dashboard"
  (`getRoleRedirectPath(role)`) for a creator, label manager or admin, and "Account" for a listener
  (`LISTENER_ACCOUNT_PATH` = `/account/change-password`, the first account page a listener can open; the signed-in
  layout's sidebar lists Change email and Delete account), because a listener's dashboard is `/discover`, the page
  they are usually on. "Help" is a plain `<a role="menuitem">` to `USER_MANUAL_HREF`
  (`shared/constants/help.ts`, `/user-manual/index.html`): the manual is a static page outside the SPA. There is no
  `HelpMenu` in the public header.
- **Footer (DA5; D64, PD158).** `SiteFooter` sits on a channel, at the content's width: the wordmark and year, then three
  `<nav>` groups, "Listen" (Discover, the three charts, Search), "Create" (left out when signed in) and "Help and policies".
  It reads the store, so a test needs a provider. The last group's nav is labelled "Help and policy links" and starts with
  "Help", the same plain link, on every public page, signed in or out. Benchmark (2026-12-06): Bandcamp's footer has "Help"
  (`get.bandcamp.help`); Beatport's and SoundCloud's pages refused automated fetches, so their footers were not
  verified that day.
- **Select chevron (F12).** `ui/select.tsx`'s trigger chevron is `text-muted-foreground`, not `opacity-50`, on every
  select in the app.

## Accent (D53, L7, 2026-12-09)

**The brand accent is `primary`**, a glowing green (`#6CFF3A`, D63), not the `accent` token. `accent` is shadcn's name for
the quiet hover surface (`hover:bg-accent`), a naming trap: never use it to make something stand out.

**Ink on the green is dark** (`text-primary-foreground`, `#0E1F07`, 13.14:1). White on it is 1.31:1, so `text-white` never
goes on a brand-coloured surface. **Blue and orange belong to the five lines** (PD133): never use them as accents.

| Need | Use | Never |
|---|---|---|
| A primary action, a selected state, a focus or current-section line | `bg-primary` / `text-primary-foreground`, `border-primary`, `bg-primary/15` tints | `bg-green-500`, `bg-violet-600`, `text-white` on it |
| Accent-coloured text, links, the initials | `text-link` (`#B4FF93`, 11.07:1 or more) | `text-primary` for text (it reads as a control or a status), `text-violet-*` |
| Status text | `text-success-text`, `text-warning-text`, `text-info-text`, `text-destructive-text` | `text-green-600`, `text-amber-500`, `text-blue-600`, `text-red-600` |
| Quiet text and hairlines | `text-muted-foreground`, `border-rule` (decorative), `border-border`/`border-input` (controls) | `text-gray-*`, `border-slate-*` |
| Hover surfaces | `hover:bg-accent`, `hover:bg-muted/40` | raw greys |
| Decorative colour (cover placeholders, D53 L6) | `from-cover-N-from to-cover-N-to` (eight pairs) | raw palette gradients |

**Border colours paint (D55, PD126).** The default `* { border-color: var(--color-border) }` is in `@layer base`, so
a `border-<colour>` class on an element overrides it (before D55 the rule was unlayered and cancelled every one). A
control's boundary (input, textarea, select trigger, outlined button, checkbox, switch) keeps 3:1 against what is
behind it: measure it (`scripts/measure-rendered-contrast.ts`, `border` mode) before giving it a colour
or an opacity. `border-destructive` is not a field boundary: `--color-destructive` is a fill (#B3261E, 2.84:1 on
the canvas). Invalid fields use `border-destructive-text` instead: Input, SelectTrigger and Textarea carry
`aria-invalid:border-destructive-text` (D56, PD127; 3:1 or more on every surface a field renders on), so a field gets
the red border by setting `aria-invalid`, never by a class of its own, beside its error text and red focus ring. Tabs
underline the current item with `border-primary` over `border-transparent`; decorative lines and containers may use
`border-rule`, `/40`-style opacities and status tints.

A raw palette class was picked against some other background, which is why it fails when the palette changes; a token
changes with it.

**The guard.** `scripts/check-raw-palette.mjs` (run by `pnpm lint`, alone as `pnpm lint:palette`; no package) fails on
a raw Tailwind palette class (`bg|text|border|ring|fill|stroke|from|via|to|outline|divide|placeholder` with
`slate…rose` and a shade, with or without `/opacity`) in `src/features/**` or `src/layouts/**`, tests excluded,
unless the file and class are in `scripts/raw-palette-allowlist.json`. The allowlist holds the uses that predate the
rule; an entry whose class is gone is reported so the list only shrinks. To migrate a file, swap its classes for
tokens (table above) and delete its entries. `src/shared/**` is not scanned: the design system's own primitives may
need raw values, reviewed there. Test: `scripts/__tests__/checkRawPalette.test.ts`.

**Counts:** 198 allowlisted on 2026-12-09 (D53 Part B), 173 since D63, which moved the auth pages and the last live violet
and purple classes to tokens. Violet or purple is left only in dormant modules (plans, promo codes, the pricing page's
buttons; PD128).

## Surfaces and keys (D63, PD161, PD163)

Light comes from above. `index.css` has six utilities for surfaces and keys; the primitives use them, so pages rarely need
to. D64 added five more for the public pages, below the table.

| Utility | What it is | Used by |
|---|---|---|
| `surface-quiet` | a panel, slightly raised | `Card` |
| `surface-plate` | a raised panel with a deeper edge | the home page's charts, a creator's photo and name, the track page's two origin boxes, the player bar |
| `surface-well` | a channel cut into the page | `Input`, `Textarea`, `SelectTrigger`, the `TabsList` and `LinkTabs`, the switch's track, crates, the five lines' channels, the footer |
| `key-raised` | a grey key | `Button` `outline` and `secondary`, the open tab, the switch's thumb |
| `key-lit` | the green key, with a still halo (`--glow-key`) | `Button` `default` |
| `key-danger` | a solid red key, no halo | `Button` `destructive` |

| D64's utilities | What it is | Used by |
|---|---|---|
| `page-ground`, `page-grooves` | the page's light from above, and the rings pressed into it (`--groove-x`) | `PublicCatalogLayout`, `PublicContentLayout` |
| `record-disc` | a record | `RecordArt`, `CrateSleeve` |
| `flare` | a soft ring of light that turns only with `data-playing="true"`, never below `page-md` or under reduced motion | `RecordArt`, the `dome` play key |
| `range-cut` | a native slider as a channel, green up to a grey key (`--range-fill`, 0 to 1, set through React's `style`) | the player's two sliders |

- **Never re-create a key by hand:** use `Button`, or `buttonVariants()` on a link. A page's own `bg-*` class doesn't show
  through a gradient; give the element its own variant instead.
- **Shadows go through `--tw-shadow`** and Tailwind's composed `box-shadow`, so a focus ring is drawn on top of the raised
  edge instead of replacing it. A new utility must do the same (`pressingTheme.test.ts` checks).
- **Focus** is the light ring (`--color-ring`) with a 2px gap in the page's colour (`ring-offset-background`), never the halo
  alone. **Pressed:** the key moves down 2px in 80ms and its edge shortens. Nothing moves under `prefers-reduced-motion`,
  or when the button is refused (`disabledReason`, `loading`).
- **No halo in the admin area (PD163):** `AdminLayout`'s root has `data-area="admin"`, and a rule on `<body>` empties
  `--glow-key`, so its dialogs lose it too.
- **Forced colours** drop gradients and shadows. Keys get a border there (`forced-colors:border`), and controls use
  `outline-hidden`, not `outline-none`, so the focus outline still shows.
- **Contrast on a gradient isn't checked by axe** (it reports "incomplete", never a violation). A new gradient under text
  needs its stops in `pressingTheme.test.ts`.

---

## Images: covers, cropping and uploads (D16, D18)

- `shared/components/CoverArt` shows a release cover (`sm` 40 px rows, `md` 96 px, `lg` up to 320 px) with explicit
  width/height, lazy loading in rows, `alt=""` when the title sits beside it, and the `Disc3` placeholder.
- `shared/components/ImageCropDialog` (default export, react-easy-crop 6.2.5) is **always** loaded with `React.lazy`
  and a `Suspense` fallback ("Loading editor…"), so the library stays out of the entry bundle. It returns a
  `PixelArea` in source pixels; keyboard: the "Crop area" group takes arrows (10 px, Shift 50 px) and +/-, plus four
  visible nudge buttons.
- `shared/utils/prepareImage` (`checkImageFile`, `prepareImage(file, { area, output, minSourcePx })`) crops, scales down
  and re-encodes to JPEG through a canvas; jsdom has no canvas, so component tests mock it and the crop dialog.
- The upload itself is a user action: start (RTK mutation) → `shared/utils/putWithProgress` → complete (RTK mutation).
  `ProfileImageEditor` and `ReleaseCoverEditor` follow the same states (preparing, uploading with progress and Cancel,
  saving, error, toast, remove with a confirm dialog).

## Service worker (D24, 2026-12-02)

`public/sw.js` makes the production build an installable PWA with an offline shell. `src/app/serviceWorker.ts`
(`setUpServiceWorker`, called once from `main.tsx`) decides where it runs:

- **Production builds only** (DP1). In development the call unregisters every worker for the origin, deletes every
  `synthcrate-shell-*` cache and, if a worker still controlled the tab, reloads once (`sessionStorage`
  `sc-sw-dev-cleanup`). The dev server's module URLs (`/src/**`, `/@vite/client`, `/node_modules/.vite/**`) aren't
  content-hashed, so a worker there kept serving a tab the code it cached first. The main Playwright suite runs against
  the dev server, so it never has a worker either; the built-site suite does ("Browser tests on the built site").
- **Which request gets which strategy** (DP2): cross-origin, `/api/`, `/hubs/` and non-GET requests are never
  intercepted. Navigations and `/manifest.json`: network-first, falling back to the cached `/` shell offline.
  `/assets/*` (Vite's hashed output, which nginx serves `immutable`): cache-first. Everything else (`public/` files such
  as `/fonts/*`, `/icons/*`, `/og-image.png`, the user manual): network-first, the cached copy only offline. An
  offline miss answers `Response.error()`, never `respondWith(undefined)`.
- **Bump `CACHE_NAME`** (`synthcrate-shell-v<N>`) on any change to `sw.js`: the byte change installs the new worker and
  its `activate` deletes the older caches.
- **Clearing it by hand:** DevTools → Application → Service workers → Unregister, then Storage → Clear site data.
- Tests: `src/app/__tests__/serviceWorker.test.ts` (registration and dev cleanup) and `swRouting.test.ts` (runs the real
  `sw.js` in a `node:vm` sandbox).

## Five lines (D58, 2026-12-16)

Every track declares how its five parts were made (`PART_ORDER`: composition, lyrics, vocals, instruments, mixing and
mastering). D58 draws them as five lines (PD130); D63 kept them as they were.

- **Data:** catalog rows carry `partOrigins`, five letters (A = AI, S = AI-assisted, H = person, N = none); read it
  with `parsePartOrigins` (`features/tracks/components/provenanceLinePaths.ts`), which gives null for anything that
  isn't five of those letters. Null draws nothing: no strip, no placeholder (D58-C4).
- **Tokens:** `--color-line-ai` and `--color-line-person` (`text-line-ai`, `text-line-person`), strokes only, never
  text; in `@theme`, 5.36:1 or more on every surface.
- **The rule (PD133, PD135):** colour is one cue of three. Weight: AI 1 px, person 2.4 px, capped at 0.52 × pitch so
  two heavy lines never touch; every lane is centred on a half pixel (`laneCentre`), so the 1 px line fills one pixel
  row and renders at its colour instead of anti-aliased (D58-C9). Keep a drawing's top on a whole CSS pixel (no
  centring in an odd-height box), or the 1 px line blurs again.
  Shape: AI straight, person hand-drawn. AI-assisted alternates thin AI and heavy person runs;
  none draws two short ticks in the ink. Under forced colours the strokes take `CanvasText` (D58-C5).
- **Components:** `ProvenanceLines` (a track's five lanes in one SVG), `ProvenanceLine` (one lane, or a faint
  `--color-rule` rule when no origin is chosen), `ProvenanceLinesKey` (the key, real text). The key reads "Five lines
  show who made each part:", the four swatches, then a link, "What the five parts are", to the manual's AI labels section
  (`FIVE_PARTS_HELP_HREF`, PD156). It is one 16 px line from 736 px of its own width up (a container query takes smaller
  gaps between 44 and 49rem, for the charts' reading column) and wraps below that; the link is a 24 px target. All are `aria-hidden` except
  the key's text; the facts are always in words nearby. SVG only: `viewBox` plus `preserveAspectRatio="none"` and
  `vector-effect="non-scaling-stroke"`, widths as SVG attributes, no inline `style`, no effect, no measurement. The
  wobble is seeded by the track id and the part's index (never `Math.random`), so a track draws the same lines everywhere.
- **Where:** `TrackRow` (the Parts column, 40 × 96 px at pitch 8, from page-lg where the list has it; otherwise under
  the creator line, 35 px at pitch 7, as wide as the text column up to 20rem (PP3); charts and creator pages never get the column,
  D58-C3), `RowProvenance` (the five parts in words), the track page's `DeclaredPart` (one line per part, pitch 12),
  `ProvenanceForm` (a live preview under the selects), and the key before the list on Discover and the charts.

## Component Rules

- One component per file. File name matches component name.
- No inline styles. Tailwind only.
- Use `shadcn/ui` primitives before writing a custom component.
- Never fetch data inside a component — use RTK Query hooks.
- Never access Redux state outside of components/hooks — no store imports in utilities.
- Export components as named exports, not default (easier refactoring).

### Component states (slice 6a)

The 8 states (default, hover, focus-visible, pressed/selected, disabled-with-explanation, loading, error, settled
success) live in the shared primitives, so use them rather than re-creating them:

- **A control that can't be used right now says why:** `<Button disabledReason="...">`. It stays focusable and the
  reason shows on hover and keyboard focus and is read as its description. A `title` is not a reason (no keyboard,
  no touch). If you can't give a reason, don't disable the control: leave it out, or let it refuse with a message.
- **A running action:** `<Button loading>`, not `disabled={isLoading}`. Disabling a focused button drops keyboard
  focus to the page; `loading` keeps it and refuses repeat clicks.
- **A field in error:** set `aria-invalid` on `Input`/`Textarea`/`SelectTrigger` and it looks invalid by itself.
- **Announcing a status:** `LiveAnnouncement` only, mounted before its text changes. Announce what the person caused,
  once, politely; never announce a ticking value on every tick (pass a message that changes only at thresholds).
  For a list's result count after a search or filter, use `useResultCountAnnouncement`.
- Selected state (`aria-pressed`/`aria-selected`) stays the caller's styling: several toggles switch variant on it.
- **A suspended creator's pages are read-only (D29-SF4):** `useCreatorSuspended()` (`features/artists/hooks/`) reads the
  owner-only `isSuspended` from the cached `GET /artists/me`. A page shows `<SuspendedCreatorBanner />` at the top and passes
  `suspended` to its write components; inside, spread `suspendedButtonProps(suspended)` on a `Button` (a `disabledReason`
  plus `aria-describedby` on the banner) and `suspendedFieldProps(suspended)` on a native field, file input or `<fieldset>`
  (`features/artists/suspendedCreator.ts`). A new creator write control on those pages takes the same prop.
- **Crop-and-upload images through `useCroppedImageUpload` (D29-SF6):** pass `prepare`, `start`, `complete`, `remove` and
  the messages; the hook owns the phases, progress, errors, announcements and the crop/confirm state. Don't copy the flow
  into a third editor.
- **Fixed bottom UI must not hide content (D29-SF8):** the cookie banner sets `--cookie-banner-h`; `body` padding, `html`
  `scroll-padding-bottom`, `min-h-screen` and the sticky sidebar subtract it. Anything else sized to the viewport height
  (`100vh`) should subtract `var(--cookie-banner-h, 0px)` too, or short pages scroll by the banner's height.

---

## Back and scroll position (D29-SF7, D67)

`ScrollRestorationRoot` (`app/router.tsx`) puts a page you return to where you left it. Two parts do it:

- **React Router's `ScrollRestoration`** saves the position and scrolls to it **once**, when the route renders. Fresh
  document loads are keyed by their path, in-app navigations by their own key.
- **`useHoldRestoredScroll`** (D67) finishes the job. At that first moment a list is still its loading rows, and a page
  can't scroll past its end, so the browser stops short. The hook waits for the page to grow tall enough, then scrolls
  there once. It happens on every Back after a full page load, and inside the app once RTK Query has dropped the list
  (60 s after the page was left).

The visitor wins: a wheel, touch, pointer or key press ends the wait, and so does any move of the page that isn't the
router's or the layout's own (dragging the scrollbar). The wait also ends after 10 s and when the page is left. A list
that is shorter now stays at its end. Nothing here may change the cache time or the loading rows' heights to help: a page
must restore whatever its list does. A box that scrolls sideways inside a page isn't restored.

Tests: `app/__tests__/useHoldRestoredScroll.test.tsx` (one per rule) and `e2e/scroll-restoration.spec.ts`, whose lists
answer late on purpose.

## Browser tests on the built site (D67)

`pnpm test:e2e` runs the whole suite on the dev server, which loads modules one by one and slowly, with no service
worker. Mocked data then arrives before the page does, and that order hid the Back bug above from every run.
`pnpm build && pnpm test:e2e:built` (`playwright.built.config.ts`) runs five files on `dist`, served by `vite preview`:
`scroll-restoration`, `critical-path`, `public-header-footer`, `preview-player`, `home-front` (D64: the first screen depends on
which of five reads answers first). CI runs it in the Frontend job, after the
main suite, on the `dist` that job built.

- **Keep it small.** A file joins only if it can catch something the dev server hides: load order, lazy chunks, the
  service worker. Not `route-splitting` (it looks for dev module addresses) or `public-page-breakpoints` (one test is
  about the dev server).
- CI's `dist` has no `VITE_*` value set, and none of the five files needs one.
- Port 4173, or `PLAYWRIGHT_BUILT_PORT`: Windows sometimes reserves 4173. It never reuses a running server.

## Testing "X never appears before Y"

A test that asserts something is never shown before something else (a first paint, a flash of the wrong state) can use neither `findBy*` nor a plain assertion straight after `render()`. Both see the screen after effects have run: `findBy*` retries until it matches, and RTL wraps `render()` in `act()`, which flushes effects before it returns. Either would pass on a page that does flash. Record the first commit instead, from a `useLayoutEffect` in a probe component mounted after the component under test, and assert on what it captured (the template's `FirstCommitProbe` did this; it went with the payment page it tested and can be restored from the seed commit). Prove the probe works with a mutation check: make the page show X on its first render only, and check the test fails.

---

## TypeScript Rules

- `strict: true` in `tsconfig.json` — no exceptions.
- No `any`. Use `unknown` and narrow.
- All API response shapes typed in `shared/types/` or co-located in the feature.
- Const objects + type aliases for roles and status values — never raw strings in logic.
- Do NOT use TypeScript `enum` — the project has `erasableSyntaxOnly: true` in tsconfig which disallows enums.

```typescript
// shared/types/roles.ts
export const Role = {
  Listener:     "listener",
  Creator:      "creator",
  LabelManager: "label_manager",
  Admin:        "admin",
} as const;

export type Role = (typeof Role)[keyof typeof Role];
```

---

## Genres (D50, 2026-12-07)

RTK (`features/tracks/tracksApi.ts`, tag `Genres`): `getGenreOptions` (`catalog/genres`, public), `getAdminGenres`,
`createGenre`, `updateGenre` (`platform/genres`), `updateTrack` (`{ id, title, genreId, subGenreId }`, always all
three), `getPublicGenre({ slug, sub? })`. The admin mutations invalidate `Genres`, so the picker's list follows.

- **`TrackGenreForm`** (the "Track details" card on `/creator/tracks/:id`): native selects, 44 px. Genre lists the
  active genres plus the track's own when it was switched off ("(no longer offered)"); Sub-genre shows only when the
  chosen genre has sub-genres to offer. After the first publish a filled field is disabled for a creator and described
  by "Contact us to change the genre of a published track."; an admin (`usePermission(Role.Admin)`) keeps both
  enabled. Save sends the title with both values. States: loading, error with retry, "No genres yet: ask an admin."
  `#track-genre` in the address focuses the Genre field (the My Tracks reminder links there).
- **Publish** on the same page: `disabledReason` "Choose a genre to publish." while a track that was never published
  has no genre, with the same sentence visible under the button. The server decides.
- **My Tracks:** a published track with no genre gets a "Choose a genre" link (`aria-label` "Choose a genre for
  {title}", `min-h-11`).
- **`GenresAdminPage`** (`/platform/genres`, nav "Genres", `data-tour="admin-genres-nav"`): one table, each genre
  followed by its sub-genres (the sub-genre's row header reads "Sub-genre of {genre}: {name}" to a screen reader).
  One `Dialog` for add genre, add sub-genre and rename; an `AlertDialog` before Deactivate. Focus returns to the button
  that opened a dialog, or to "Reactivate" on the same row after a confirmed deactivation. `genreSlug.ts` previews the
  slug and holds the name messages; it mirrors the server's `GenreSlug` and must change with it.
- **Discover:** the Genre filter's options are the genres of `getGenreOptions` with `visibleTrackCount >= 1`. The
  home page still reads `getPublicGenreList` (`/genres`, the ≥ 3 rule).
- **Genre page** (`/genre/:slug`): a "Sub-genre" select (the same Radix `Select` as Discover's filters, "All" first)
  when the genre has sub-genres with visible tracks; the choice is `?sub=<slug>`. The list's name follows the choice
  ("Latest Deep House tracks"); the heading and the chart link stay the genre's. `<SeoHead robots="noindex,follow">`
  on a `?sub=` view.
- **Track page:** "House › Deep House" in the details line; the genre alone without a sub-genre.
- **"Manage this track"** on a public track page, for admins only, links to the track's creator page (D50-C9).

e2e mocks: `mockGenreOptions(page)` and `genreOptionsOf([...])` in `e2e/helpers.ts`. A spec that opens a creator track
page or Discover needs the list; the catch-all's `[]` reads as "no genres".

## Account pages (D51, 2026-12-07)

Decisions: `architecture.md` Decisions Log, AS8 and D51-C12 to D51-C16.

| Route | Page | For an account with a password | Without one (Google or Apple sign-up) |
|---|---|---|---|
| `/account` | `features/account/components/AccountPage` | email, "How you sign in", links: Change email, Change password, Delete account | the same, with "Set a password" in place of "Change password" |
| `/account/delete` | `features/account/components/DeleteAccountPage` | password, then the final dialog | confirm, then the final dialog |
| `/account/change-email` | `features/auth/components/RequestChangeEmailPage` | current password and the new address | confirm, then the new address |
| `/account/set-password` | `features/account/components/SetPasswordPage` | "already has a password", link to Change password | confirm, then the new password twice |
| `/account/change-password` | `features/auth/components/ChangePasswordPage` | unchanged | a pointer to Set a password |

All five sit behind the same `RoleGuard` (every role). `LISTENER_ACCOUNT_PATH` is `/account`; every role's `UserMenu`
has "Account" first; the listener sidebar's Account section has "Overview".

- **Data:** `accountApi` (`getMyAccount`, `issueReauthNonce`, `requestAccountActionLink`, `setPassword`,
  `deleteMyAccount`); the change-email mutation stays in `authApi`. The pages branch on `getMyAccount().hasPassword`.
- **The confirmation step:** `PasswordlessProofStep` (shared by the three action pages). "Confirm with Google" asks
  for a nonce for the page's action, then renders `GoogleSignInButton` with it (`loadGoogleIdentity()` loads Google's
  script only then; no CSP change). "Email me a link instead" asks for a link and shows "Check your inbox: the link
  works for 30 minutes." An account known to be Apple-only is offered the link alone.
- **`useAccountProof`** (`features/account/accountProof.ts`) holds the confirmation: the link's token from
  `?confirm=`, or the Google ID token in component state. Never write either to storage or a log. `clear()` takes
  the token out of the address. `proofErrorMessage` and `proofWasRefused` decide what a refusal says and whether the
  confirmation is spent (the generic 422 and a 404 are; the lockout 429 and other refusals are not).
- **Signed out:** the guard sends an emailed link to `/login?redirect=…`, token included, and sign-in comes back to
  it (`loginPathFor`).
- **Delete:** after the 204 the page navigates home, then signs out (D51-C14).
- **Your devices (D68):** `YourDevicesCard` on `/account`; `accountApi` (`getMySessions`, `endMySession`,
  `endMyOtherSessions`), tag `Sessions`.
- **An unconfirmed email (D68):** `useEmailUnconfirmed()` reads `emailConfirmed` from `account/me`, unless the token says
  the email is confirmed. `ConfirmEmailNotice` shows on `/account` and in the creator layout (`UnconfirmedEmailNotice`,
  loaded only when it may be needed, as the layout is in the entry chunk). While it shows, it asks again when the person
  comes back to the tab.
  `SendConfirmationLink` is its button, also on `VerifyEmailPage`. "Upload audio" and "Publish" stay focusable and say
  why they don't work. The server decides either way (403 `EMAIL_NOT_CONFIRMED`).
- **Tests:** Vitest per page (both branches, Google mocked at `GoogleSignInButton`, link states, each refusal);
  `e2e/account-actions.spec.ts` (mock stand-in with single-use nonces and links, `stubGoogleSignIn` and
  `mockMyAccount` in `e2e/helpers.ts`, axe at 1280 and 360); `e2e-csp/enforced.spec.ts` covers the four pages with
  Google loaded. `mockApiFallback` answers `account/me` with an account that has a password.

## Player (D60, PD86, 2026-12-17)

- **One slice, one element.** `features/player/playerSlice.ts` (status idle, loading, playing, paused, error; the queue
  and index; the clip window; position; volume and mute; `previewsOff` and `unavailable` for controls that must hide;
  `attempt`, part of the preview query's argument, so every start, retry and re-resolve asks for a fresh 5-minute link).
  `PlayerHost` owns the only `<audio>` and is mounted in the router's root element (`ScrollRestorationRoot`), so it
  survives every route change, public catalog pages included (they are siblings of `AppRoot`, PD151). Logout clears it.
- **Data:** `previewApi` (`getTrackPreview`, `getCreatorTrackPreview`); its `onQueryStarted` writes the clip window, a 404
  (`unavailable`, or `previewsOff` on the `PREVIEWS_OFF` code) or a failure into the slice. No fetching in effects; the
  one approved effect syncs the element and the Media Session (`conventions.md`).
- **Row control:** `PlayButton` over the 40 px cover (`overlay`, a 44 px target with a 28 px dark disc behind the icon
  so the cover stays visible, PP1; shown on hover, focus and touch), over a crate's large cover (`corner`, PD211) or a
  visible button (`standalone`: release rows with no cover, the creator's audition on `/creator/tracks/:id`; `round`, D64:
  plate rows; `dome`, D64: the 110 px key of the home page and the track page). Rendered only for `hasPreview` tracks. The queue
  is the list's (`TrackList tracks=…`, through
  `TrackListContext`); the first queued row carries `data-tour="listener-play-button"`.
- **Bar:** `PlayerBar`, lazy-loaded (not in the entry chunk), fixed at the bottom, one row from `page-md`, two rows below;
  since D64 a plate with round keys for play, previous and next, and both sliders as channels (`range-cut`);
  volume hidden on touch; "Close player"; a spacer after the page keeps content clear of it. States: loading
  (`aria-busy`, spinner `motion-safe:animate-spin`), error ("Couldn't load this preview." and "Try again").
- **Never autoplays:** the element has no `src` until a listener presses play; a refused `play()` leaves it paused.
- **Counting plays (P4):** `listening.ts` measures time actually played (seeks, scrubs, pauses and gaps over 5 s add
  nothing). One `startPlay` per play session (the slice's `session`: a new track, not a resume or a re-resolved link),
  one `completePlay` once the session reaches the link's `minListenMs`. Errors are ignored; an audition never counts.
- **Tests:** `features/player/__tests__`, `e2e/preview-player.spec.ts`, and two media-src cases in `e2e-csp/enforced.spec.ts`.

