import { useEffect, useState } from "react";
import { Link, useSearchParams } from "react-router-dom";
import { Search } from "lucide-react";
import { PortfolioFeed }  from "./PortfolioFeed";
import { AuthenticatedNav, BrandMark } from "./PublicPageHeader";
import { useDocumentMeta } from "@/shared/utils/useDocumentMeta";
import { useAppSelector } from "@/app/hooks";
import { SITE_URL } from "@/shared/constants/legalEntity";
import { ROUTE_META } from "@/shared/seo/siteRoutes";

// ── Constants ─────────────────────────────────────────────────────────────────

type ActiveTab = "portfolio";

// ── Meta ──────────────────────────────────────────────────────────────────────

function DiscoverMeta() {
  useDocumentMeta({
    title:       ROUTE_META["/discover"].title,
    description: ROUTE_META["/discover"].description,
    canonical:   `${SITE_URL}/discover`,
  });
  return null;
}

// ── Main page ─────────────────────────────────────────────────────────────────

export function DiscoverPage() {
  // The template also found the visitor's location (browser geolocation, or a city looked up on OpenStreetMap's
  // Nominatim) to show nearby studios' work; the feed has no location filter since the studios went (P2).
  const token  = useAppSelector((s) => s.auth.token);
  const user   = useAppSelector((s) => s.auth.user);
  const role   = useAppSelector((s) => s.auth.role);

  // Free-text content search, debounced with a setTimeout/cleanup — a timer side-effect, not data fetching;
  // RTK Query still owns the actual request.
  const [keywordInput, setKeywordInput] = useState("");
  const [keyword,      setKeyword]      = useState("");

  useEffect(() => {
    const id = setTimeout(() => setKeyword(keywordInput.trim()), 400);
    return () => clearTimeout(id);
  }, [keywordInput]);

  // Tab state lives in the URL so a shared /discover?tab=studios link opens on the
  // right tab instead of always defaulting to portfolio.
  const [, setSearchParams] = useSearchParams();
  const activeTab: ActiveTab = "portfolio";
  function setActiveTab(tab: ActiveTab) {
    setSearchParams((prev) => {
      const next = new URLSearchParams(prev);
      if (tab === "portfolio") next.delete("tab");
      else next.set("tab", tab);
      return next;
    }, { replace: true });
  }

  // ── Render ────────────────────────────────────────────────────────────────
  return (
    <div className="min-h-screen bg-background flex flex-col">
      <DiscoverMeta />

      {/* ── Sticky header ───────────────────────────────────────────────── */}
      <header className="sticky top-0 z-[100] border-b bg-background/95 backdrop-blur-sm">
        {/* Top row: brand + nav */}
        <div className="flex items-center justify-between px-4 py-2.5">
          <BrandMark />

          <nav className="flex items-center gap-1" aria-label="Site navigation">

            {token ? (
              <AuthenticatedNav user={user} role={role} />
            ) : (
              <>
                <Link to="/login"
                  className="text-xs text-muted-foreground hover:text-foreground
                             transition-colors px-3 py-2 rounded-md hover:bg-muted/40">
                  Sign in
                </Link>
                <Link to="/register"
                  className="text-xs text-muted-foreground hover:text-foreground
                             transition-colors px-3 py-2 rounded-md hover:bg-muted/40">
                  Sign up
                </Link>
              </>
            )}
          </nav>
        </div>

        {/* Value-prop strip for logged-out visitors */}
        {!token && (
          <div className="px-4 pt-1 pb-2.5 border-b border-border/40">
            <p className="text-xs text-muted-foreground max-w-sm">
              Discover creators and their work. Browse portfolios, save what you like
              and read reviews.
            </p>
          </div>
        )}

        {/* Bottom row: search + tabs. flex-wrap: below page-md the search takes the full row. */}
        <div className="flex flex-wrap items-center gap-2 px-4 pb-2.5 pt-2.5">
          {/* Keyword search (Portfolio tab only) */}
          <div className="flex flex-1 min-w-full page-md:min-w-0 items-center gap-2 max-w-full page-md:max-w-lg">
            {activeTab === "portfolio" && (
              <div className="relative flex-1 min-w-[110px]">
                <Search className="absolute left-2.5 top-1/2 -translate-y-1/2 h-3.5 w-3.5
                                   text-muted-foreground pointer-events-none" aria-hidden="true" />
                <input
                  type="search"
                  placeholder="Search styles, artists…"
                  value={keywordInput}
                  onChange={(e) => setKeywordInput(e.target.value)}
                  aria-label="Search styles or creator names"
                  className="w-full h-9 pl-8 pr-3 rounded-md border bg-background text-xs
                             focus:outline-none focus:ring-2 focus:ring-ring focus:ring-offset-1
                             placeholder:text-muted-foreground"
                />
              </div>
            )}
          </div>

          {/* Tab toggle — underline style with pronounce active state */}
          <div
            role="tablist"
            aria-label="Content type"
            className="flex items-center gap-0 border-b border-border/40"
          >
            {(["portfolio"] as const).map((tab) => (
              <button
                key={tab}
                role="tab"
                id={`tab-${tab}`}
                aria-selected={activeTab === tab}
                aria-controls={`panel-${tab}`}
                onClick={() => setActiveTab(tab)}
                className={`px-4 py-2 text-xs font-medium transition-colors capitalize
                            border-b-2 -mb-px
                            ${activeTab === tab
                              ? "border-violet-500 text-foreground font-semibold"
                              : "border-transparent text-muted-foreground hover:text-foreground"
                            }`}
              >
                Portfolio
              </button>
            ))}
          </div>

        </div>

      </header>

      {/* ── Content area ─────────────────────────────────────────────────── */}
      <main className="flex-1 px-4 py-5 max-w-6xl mx-auto w-full">
        {/* The page's one heading. The template's lived in the location hero removed in P2, which left Discover with
            none (found by the e2e pass, P6); a heading is how a screen-reader user finds where the content starts. */}
        <h1 className="text-lg font-semibold tracking-tight mb-4">Discover</h1>

        {/* Tab panel with fade transition on switch */}
        <div key={activeTab} className="animate-in fade-in">
          {/* Portfolio tab */}
          <div
            id="panel-portfolio"
            role="tabpanel"
            aria-labelledby="tab-portfolio"
            hidden={activeTab !== "portfolio"}
          >
            {activeTab === "portfolio" && (
              <PortfolioFeed keyword={keyword} />
            )}
          </div>

        </div>
      </main>

      {/* ── Footer ───────────────────────────────────────────────────────── */}
      <footer className="py-5 border-t border-border/40">
        <div className="max-w-6xl mx-auto px-4 flex flex-col page-md:flex-row items-center
                        justify-between gap-3 text-xs text-foreground/65">
          <span>© {new Date().getFullYear()} SynthCrate. All rights reserved.</span>
          <nav aria-label="Footer links" className="flex items-center gap-4">
            {!token && (
              <>
                <Link to="/register" className="hover:text-foreground/80 transition-colors">
                  Sign up
                </Link>
              </>
            )}
          </nav>
        </div>
      </footer>
    </div>
  );
}
