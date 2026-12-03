/* The user manual's behaviour (theme, role tabs, collapsible nav and the rest). A file, not an inline <script>:
   the enforced Content-Security-Policy (script-src 'self', no 'unsafe-inline') refuses inline scripts (D21). */
(function () {
  "use strict";

  /* ── Theme ─────────────────────────────────────────────────── */
  var root = document.documentElement;
  var savedTheme = null;
  try { savedTheme = localStorage.getItem("manualTheme"); } catch (e) {}
  if (savedTheme) root.setAttribute("data-theme", savedTheme);
  document.getElementById("theme-toggle").addEventListener("click", function () {
    var current = root.getAttribute("data-theme");
    var prefersDark = window.matchMedia && window.matchMedia("(prefers-color-scheme: dark)").matches;
    var isDarkNow = current ? current === "dark" : prefersDark;
    var next = isDarkNow ? "light" : "dark";
    root.setAttribute("data-theme", next);
    try { localStorage.setItem("manualTheme", next); } catch (e) {}
  });

  /* ── Role tabs ─────────────────────────────────────────────── */
  var roleTabs = Array.prototype.slice.call(document.querySelectorAll(".role-tab"));
  var roleGroups = Array.prototype.slice.call(document.querySelectorAll(".role-nav-group"));

  function setActiveRole(role, fromScroll) {
    roleTabs.forEach(function (t) { t.setAttribute("aria-selected", t.getAttribute("data-role") === role ? "true" : "false"); });
    roleGroups.forEach(function (g) { g.classList.toggle("active", g.getAttribute("data-role") === role); });
  }
  roleTabs.forEach(function (tab) {
    tab.addEventListener("click", function () { setActiveRole(tab.getAttribute("data-role")); });
  });

  /* ── Collapsible nav sub-groups ────────────────────────────── */
  Array.prototype.slice.call(document.querySelectorAll(".nav-section-toggle")).forEach(function (btn) {
    btn.addEventListener("click", function () {
      var expanded = btn.getAttribute("aria-expanded") === "true";
      btn.setAttribute("aria-expanded", expanded ? "false" : "true");
      var list = btn.nextElementSibling;
      if (list) list.classList.toggle("collapsed", expanded);
    });
  });

  /* ── Hash routing / smooth scroll ──────────────────────────── */
  var navLinks = Array.prototype.slice.call(document.querySelectorAll("[data-nav-link]"));

  function highlightLink(id) {
    navLinks.forEach(function (a) {
      a.classList.toggle("current", a.getAttribute("href") === "#" + id);
    });
  }

  function goToSection(id, push) {
    var el = document.getElementById(id);
    if (!el) return;
    el.scrollIntoView({ behavior: "smooth", block: "start" });
    highlightLink(id);
    try { localStorage.setItem("lastSection", "#" + id); } catch (e) {}
    if (push && history.pushState) history.pushState(null, "", "#" + id);
    var role = el.getAttribute("data-role");
    if (role && role !== "intro" && role !== "reference-solo") setActiveRole(role.indexOf("ref-") === 0 ? "reference" : role);
  }

  navLinks.forEach(function (a) {
    a.addEventListener("click", function (e) {
      var href = a.getAttribute("href");
      if (href && href.charAt(0) === "#") {
        e.preventDefault();
        goToSection(href.slice(1), true);
      }
    });
  });

  /* ── On load: hash or remembered section ──────────────────── */
  window.addEventListener("load", function () {
    var hash = window.location.hash ? window.location.hash.slice(1) : null;
    if (!hash) {
      try { hash = (localStorage.getItem("lastSection") || "").replace(/^#/, "") || null; } catch (e) {}
    }
    if (hash && document.getElementById(hash)) {
      setTimeout(function () { goToSection(hash, false); }, 30);
    }
  });

  /* ── IntersectionObserver: active-section tracking ─────────── */
  var sections = Array.prototype.slice.call(document.querySelectorAll("section[id]"));
  if ("IntersectionObserver" in window) {
    var io = new IntersectionObserver(function (entries) {
      var best = null;
      entries.forEach(function (entry) {
        if (entry.isIntersecting) {
          if (!best || entry.intersectionRatio > best.intersectionRatio) best = entry;
        }
      });
      if (best) {
        var id = best.target.id;
        highlightLink(id);
        try { localStorage.setItem("lastSection", "#" + id); } catch (e) {}
        var role = best.target.getAttribute("data-role");
        if (role) {
          var tabRole = role.indexOf("ref-") === 0 || role === "reference" ? "reference" : role;
          if (tabRole !== "intro") setActiveRole(tabRole);
        }
      }
    }, { rootMargin: "-15% 0px -70% 0px", threshold: [0, 0.25, 0.5, 0.75, 1] });
    sections.forEach(function (s) { io.observe(s); });
  }

  /* ── Print-this-section (buttons injected into each section's h2) ── */
  sections.forEach(function (section) {
    var heading = section.querySelector("h1, h2");
    if (!heading) return;
    var btn = document.createElement("button");
    btn.type = "button";
    btn.className = "print-btn";
    btn.textContent = "🖨 Print";
    btn.setAttribute("aria-label", "Print this section");
    btn.addEventListener("click", function () {
      section.classList.add("print-target");
      document.body.classList.add("printing-single");
      window.print();
    });
    heading.appendChild(btn);
  });
  window.addEventListener("afterprint", function () {
    document.body.classList.remove("printing-single");
    Array.prototype.slice.call(document.querySelectorAll(".print-target")).forEach(function (s) {
      s.classList.remove("print-target");
    });
  });

  /* ── Search ─────────────────────────────────────────────────── */
  var searchIndex = [];
  function buildSearchIndex() {
    var nodes = document.querySelectorAll("#main-content h2, #main-content h3, #main-content .step-title");
    searchIndex = Array.prototype.map.call(nodes, function (node) {
      var section = node.closest("section[id]");
      return {
        text: node.textContent.replace(/\s+/g, " ").trim(),
        id: section ? section.id : null,
      };
    }).filter(function (item) { return item.id; });
  }
  buildSearchIndex();

  var overlay = document.getElementById("search-overlay");
  var input = document.getElementById("search-input");
  var results = document.getElementById("search-results");
  var selIndex = -1;

  function openSearch() {
    overlay.classList.add("open");
    overlay.setAttribute("aria-hidden", "false");
    input.value = "";
    renderResults("");
    setTimeout(function () { input.focus(); }, 10);
  }
  function closeSearch() {
    overlay.classList.remove("open");
    overlay.setAttribute("aria-hidden", "true");
  }
  function renderResults(query) {
    results.innerHTML = "";
    selIndex = -1;
    var q = query.trim().toLowerCase();
    var matches = !q ? searchIndex.slice(0, 20) : searchIndex.filter(function (item) {
      return item.text.toLowerCase().indexOf(q) !== -1;
    }).slice(0, 30);
    if (matches.length === 0) {
      var empty = document.createElement("div");
      empty.id = "search-empty";
      empty.textContent = "No matching sections.";
      results.appendChild(empty);
      return;
    }
    matches.forEach(function (item) {
      var btn = document.createElement("button");
      btn.type = "button";
      btn.innerHTML = item.text + '<div class="muted">#' + item.id + "</div>";
      btn.addEventListener("click", function () {
        closeSearch();
        goToSection(item.id, true);
      });
      results.appendChild(btn);
    });
  }
  input.addEventListener("input", function () { renderResults(input.value); });
  document.getElementById("search-open-btn").addEventListener("click", openSearch);
  overlay.addEventListener("click", function (e) { if (e.target === overlay) closeSearch(); });
  document.addEventListener("keydown", function (e) {
    if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === "k") {
      e.preventDefault();
      openSearch();
    } else if (e.key === "Escape") {
      closeSearch();
    }
  });

  /* Service worker registration is intentionally NOT active here — see the
     integration notes at the bottom of this file for an offline-caching
     snippet you can wire up if this manual is served from within the app. */
})();
