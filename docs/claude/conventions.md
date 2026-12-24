# Conventions — Naming, Formatting, Patterns

> Load this file when unsure about naming, file placement,
> or code style in either the backend or frontend.

---

## C# Conventions

```csharp
// Classes, methods, properties — PascalCase
public class UpdateArtistHandler { }
public Task<ArtistResponse> Handle() { }
public Guid ArtistId { get; set; }

// Private fields — _camelCase
private readonly AppDbContext _db;
private readonly ICurrentUser _currentUser;

// Local variables, parameters — camelCase
var imageId = Guid.NewGuid();
async Task UpdateAsync(UpdateArtistCommand command)

// Constants — PascalCase
public const string DefaultPolicy = "ListenerAndAbove";

// Async methods always suffixed with Async
public async Task<Result> UpdateArtistAsync() { }

// Records for commands, queries, DTOs (immutable by default)
public record UpdateArtistCommand(Guid ArtistId, UpdateArtistRequest Request)
    : IRequest<ArtistResponse>;

// No regions. If a file needs regions, split it into smaller files.
// No commented-out code committed to the repo.
// var only when type is obvious from the right-hand side.
```

---

## TypeScript / React Conventions

```typescript
// Components — PascalCase, named export
export function ArtistCard({ artist }: ArtistCardProps) {}

// Hooks — camelCase, use prefix
export function useSignalR() {}
export function useCurrentUser() {}

// Types and interfaces — PascalCase
interface ArtistCardProps { artist: ArtistResponse; }
type Role = "listener" | "creator" | "label_manager" | "admin";

// Constants — SCREAMING_SNAKE_CASE
const MAX_ATTACHMENTS = 3;

// RTK Query hooks — use generated hooks directly, no wrappers
const { data, isLoading } = useGetMyArtistQuery();

// No default exports for components (named exports only)
// No index barrel files that re-export everything — import directly
// No inline object/array creation in JSX props (causes re-renders)
```

---

## File Naming

| Type | Convention | Example |
|---|---|---|
| C# class | PascalCase.cs | `UpdateArtistCommand.cs` |
| C# interface | IPascalCase.cs | `ICurrentUser.cs` |
| C# migration | EF generated | `20261127170553_InitialBaseline.cs` |
| React component | PascalCase.tsx | `ArtistCard.tsx` |
| React hook | useCamelCase.ts | `useCurrentUser.ts` |
| RTK Query slice | camelCaseApi.ts | `artistsApi.ts` |
| Redux slice | camelCaseSlice.ts | `authSlice.ts` |
| Utility | camelCase.ts | `formatCurrency.ts` |
| Type file | camelCase.types.ts | `moderation.types.ts` |

---

## HTTP Status Codes

Always return the correct code. Never return 200 for everything.

```
200 OK              successful GET, successful PUT
201 Created         successful POST that created a resource
204 No Content      successful DELETE
400 Bad Request     validation failure (FluentValidation returns this)
401 Unauthorized    no token or token invalid
403 Forbidden       token valid but role insufficient
404 Not Found       resource does not exist, or belongs to someone else (OwnershipGuard never says 403 for that)
409 Conflict        duplicate record (e.g. a second review of the same image)
422 Unprocessable   semantic validation failure
500 Internal        unexpected — never expose exception detail to client
```

---

## Git Conventions

```
feat:     new feature
fix:      bug fix
chore:    build, deps, config — no production code change
refactor: code change that is not a fix or feature
test:     adding or updating tests
docs:     documentation only
migrate:  database migration

Examples:
feat(portfolio): tag an image with its style
fix(auth): refresh token not rotating on concurrent requests
migrate: add a soft delete column to portfolio images
```

Branch naming: `feat/portfolio-styles`, `fix/token-refresh`, `chore/update-deps`

---

## Testing Conventions

```csharp
// Test method naming: MethodName_Scenario_ExpectedResult
[Fact]
public async Task RequestAiReview_SecondRequestWhileOneIsOpen_ThrowsConflictException()

// Arrange / Act / Assert — always separated with blank lines
[Fact]
public async Task Decide_TakeDown_ClosesTheReportAsActioned()
{
    // Arrange
    DecideCommand command = new(report.Id, new ModerationDecisionRequest("TakeDown", "Spam", "Facts."));

    // Act
    await _handler.Handle(command, CancellationToken.None);

    // Assert
    report.Status.Should().Be(ContentReportStatus.Actioned);
}
```

```typescript
// Frontend: describe + it blocks
describe("ModerationNoticesPage", () => {
  it("shows the frozen statement of reasons", () => {});
  it("never shows who filed the report", () => {});
});
```

---

## What to Never Do

**Backend**
- No business logic in endpoints — endpoints call MediatR only
- No EF Core queries in Domain layer
- No `Console.WriteLine` or `Debug.WriteLine`
- No `Thread.Sleep` — use `Task.Delay` or Hangfire scheduling
- No synchronous I/O in async methods
- No Hangfire job that can finish without its one outcome line, zero and "skipped" included
  (`architecture.md` "Jobs: one line per run"). Silence must mean "it didn't run", never "nothing to do"

**Frontend**
- No `useEffect` for data fetching — use RTK Query
  - **Approved exception (D60, PD150): the player's one effect.** `features/player/components/PlayerHost.tsx` has one
    `useEffect` that keeps the single `<audio>` element in step with the player slice (src, play, pause, volume, mute)
    and the Media Session with the current track. It is device synchronisation, not data fetching: the preview link
    comes from RTK Query (`previewApi`), and the element's events go back to the slice through its props. Nothing else
    in the player may use an effect
  - **Approved exception (D62): the provenance button's Escape listener.** `RowProvenance.tsx` listens for Escape on the
    document while the button's visible name is shown, because a mouse can show it without moving the focus there (WCAG
    1.4.13). A keyboard event, like `PublicPageHeader.tsx`'s; the listener exists only while the label does
  - **Approved exception (D67): finishing a restored scroll.** `app/useHoldRestoredScroll.ts` waits, after a Back, until
    the page is tall enough for the place the router saved, then scrolls there once. It watches the page's height and the
    visitor's input, both of which exist only in the DOM; it fetches nothing and holds no state
- No direct `store.getState()` outside Redux middleware
- No `console.log` committed to the repo
- No hardcoded API URLs — always from environment config
- No role checks in component render logic — use `usePermission` hook
- No record ids and no list URLs in browser storage (`sessionStorage`, `localStorage`, IndexedDB).
  A list URL carries the search term, which on a people list is a person's name. Keep return
  targets in memory, as `recordLinkContract.ts` does (CodeQL failed the `sessionStorage` version in
  PR #375)

**Every feature, regardless of layer (CLAUDE.md rules #6/#7 — not optional)**
- No shipping a pattern that falls behind this category's current industry
  standard (see `architecture.md`'s "Industry-Standard Benchmark Set") without
  explicitly flagging the gap
- No shipping a user-facing change without updating `helpContent.ts`, the
  standalone manual, and any affected onboarding-tour step in the same change

---

## Mobile / Responsive Conventions

Breakpoints: use Tailwind's default `sm` (640px) and `lg` (1024px) tokens
only — do not add custom breakpoints to `index.css`'s `@theme`.

- Below `sm`: phone. Stacked/card layouts, full-width controls.
- `sm`–`lg`: tablet/narrow desktop. Most pages behave like desktop but
  dense controls (nav, action-button rows) still collapse.
- `lg`+: desktop. No special-casing needed beyond what's already there.

Touch targets: minimum 44×44px hit area for any tappable element below
`sm` (buttons, nav items, icon-only actions, table row actions). Above
`sm`, denser desktop sizing is fine.

Navigation: use `shared/components/NavDrawer.tsx` (a `Sheet`-based drawer,
`lg:hidden`) for any role layout's primary nav — do not build a new
off-canvas/hamburger pattern. Desktop (`lg`+) nav stays a plain horizontal
`<nav>`, wrapped `hidden lg:flex`.

Tables: use `DataTable`'s `mobileCard` prop for any list of records with
more than ~3 columns — do not ship a bare `<Table>` for tabular data meant
to be usable on a phone. `DataTable` without `mobileCard` still gets an
`overflow-x-auto` wrapper automatically, so it never regresses, but a
horizontally-scrolled dense table is a fallback, not a target state.
