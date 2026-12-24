using System.Net;
using System.Security;
using System.Text;
using SynthCrate.Application.Public.Queries;
using SynthCrate.Contracts.Responses;

namespace SynthCrate.Application.Seo;

/// <summary>
/// The crawler shell (risk-areas P6.4): the HTML a named crawler or link-preview bot receives instead of the SPA. It
/// is rendered from the same <see cref="SeoPayloadResponse"/> the SPA's head uses, so the title, canonical, robots,
/// Open Graph and JSON-LD are identical by construction (Google treats differing content for crawlers as cloaking).
/// Every value is HTML-encoded; the JSON-LD is already escaped by <see cref="JsonLd.Serialize"/>.
/// </summary>
public static class SeoShellRenderer
{
    public static string Render(SeoPayloadResponse p)
    {
        StringBuilder html = new();
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"UTF-8\" />");
        html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        html.Append("<title>").Append(E(p.Title)).Append("</title>");
        Meta(html, "name", "description", p.Description);
        Meta(html, "name", "robots", p.Robots);
        html.Append("<link rel=\"canonical\" href=\"").Append(E(p.Canonical)).Append("\" />");
        Meta(html, "property", "og:type", p.Og.Type);
        Meta(html, "property", "og:site_name", SeoPayloadBuilder.SiteName);
        Meta(html, "property", "og:title", p.Og.Title);
        Meta(html, "property", "og:description", p.Og.Description);
        Meta(html, "property", "og:url", p.Og.Url);
        Meta(html, "property", "og:image", p.Og.Image);
        if (p.Og.Audio is not null) Meta(html, "property", "og:audio", p.Og.Audio);
        Meta(html, "name", "twitter:card", "summary_large_image");
        Meta(html, "name", "twitter:title", p.Og.Title);
        Meta(html, "name", "twitter:description", p.Og.Description);
        Meta(html, "name", "twitter:image", p.Og.Image);
        html.Append("<script type=\"application/ld+json\">").Append(p.JsonLd).Append("</script>");
        html.Append("</head><body><main>");
        html.Append("<h1>").Append(E(p.Heading)).Append("</h1>");
        html.Append("<p>").Append(E(p.Description)).Append("</p>");
        if (p.Links.Count > 0)
        {
            html.Append("<ul>");
            foreach (SeoLinkResponse link in p.Links)
                html.Append("<li><a href=\"").Append(E(link.Href)).Append("\">").Append(E(link.Text)).Append("</a></li>");
            html.Append("</ul>");
        }
        html.Append("<p><a href=\"").Append(E(p.Canonical)).Append("\">Open on SynthCrate</a></p>");
        html.Append("</main></body></html>");
        return html.ToString();
    }

    /// <summary>A minimal page for a shell request that ends in 404 or 410, with no content of the target.</summary>
    public static string Status(int statusCode) =>
        $"<!doctype html><html lang=\"en\"><head><meta charset=\"UTF-8\" /><meta name=\"robots\" content=\"noindex\" />" +
        $"<title>{(statusCode == 410 ? "Removed" : "Not found")} | SynthCrate</title></head><body><h1>" +
        $"{(statusCode == 410 ? "This content was removed." : "Not found.")}</h1></body></html>";

    private static void Meta(StringBuilder html, string attr, string key, string value) =>
        html.Append("<meta ").Append(attr).Append("=\"").Append(key).Append("\" content=\"").Append(E(value)).Append("\" />");

    private static string E(string value) => WebUtility.HtmlEncode(value);
}

/// <summary>
/// The embed shell (risk-areas P6.6): a small standalone HTML page for /embed/track/:slug and /embed/release/:slug,
/// framable anywhere, with no app, no sign-in and no state. With no public preview rendition yet it shows the details and
/// a "Listen on SynthCrate" link; it would play audio only if a public preview existed (and those plays would carry
/// <c>Source=Embed</c>, P4).
/// </summary>
public static class EmbedRenderer
{
    public static string Render(SeoPayloadResponse p) => Render(p, defaultImageUrl: null);

    /// <summary>
    /// Renders the card. When the payload's og:image isn't the site's default image (a release cover, D18 CV6), the card
    /// shows it as a square thumbnail before the details.
    /// </summary>
    public static string Render(SeoPayloadResponse p, string? defaultImageUrl)
    {
        string link = WebUtility.HtmlEncode(p.Canonical);
        StringBuilder html = new();
        html.Append("<!doctype html><html lang=\"en\"><head><meta charset=\"UTF-8\" />");
        html.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\" />");
        html.Append("<meta name=\"robots\" content=\"noindex\" />");
        html.Append("<link rel=\"canonical\" href=\"").Append(link).Append("\" />");
        html.Append("<title>").Append(WebUtility.HtmlEncode(p.Title)).Append("</title>");
        // PD174: the site's palette (frontend/src/index.css) and nothing else of its look.
        html.Append("<style>body{margin:0;font-family:system-ui,sans-serif;background:#131314;color:#F1F1F2}")
            .Append("main{padding:16px}h1{font-size:18px;margin:0 0 4px}p{font-size:14px;margin:0 0 12px;color:#A9A9AD}")
            .Append("a{display:inline-block;padding:10px 14px;min-height:44px;box-sizing:border-box;border-radius:10px;background:#6CFF3A;color:#0E1F07;text-decoration:none;font-weight:600}")
            .Append("a:focus-visible{outline:3px solid #F1F1F2;outline-offset:2px}")
            .Append("img{display:block;width:96px;height:96px;object-fit:cover;border-radius:6px;margin:0 0 12px}</style>");
        html.Append("</head><body><main>");
        if (defaultImageUrl is not null && !string.IsNullOrEmpty(p.Og.Image) && p.Og.Image != defaultImageUrl)
            html.Append("<img src=\"").Append(WebUtility.HtmlEncode(p.Og.Image)).Append("\" alt=\"")
                .Append(WebUtility.HtmlEncode($"Cover of {p.Heading}")).Append("\" width=\"96\" height=\"96\" />");
        html.Append("<h1>").Append(WebUtility.HtmlEncode(p.Heading)).Append("</h1>");
        html.Append("<p>").Append(WebUtility.HtmlEncode(p.Description)).Append("</p>");
        if (p.Og.Audio is not null)
            html.Append("<audio controls preload=\"none\" src=\"").Append(WebUtility.HtmlEncode(p.Og.Audio)).Append("\"></audio>");
        html.Append("<a href=\"").Append(link).Append("\" target=\"_blank\" rel=\"noopener\">Listen on SynthCrate</a>");
        html.Append("</main></body></html>");
        return html.ToString();
    }
}

/// <summary>
/// Sitemap shards (risk-areas P6.5): splits URLs into urlset documents of at most <c>maxUrls</c> URLs and
/// <c>maxBytes</c> uncompressed bytes, whichever is hit first.
/// </summary>
public static class SitemapShards
{
    private const string Head = "<?xml version=\"1.0\" encoding=\"UTF-8\"?><urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">";
    private const string Tail = "</urlset>";

    public static List<string> Split(IEnumerable<SitemapUrlEntry> urls, string siteBaseUrl, int maxUrls, int maxBytes)
    {
        List<string> shards = [];
        StringBuilder current = new(Head);
        int count = 0;
        int bytes = Encoding.UTF8.GetByteCount(Head) + Encoding.UTF8.GetByteCount(Tail);
        int baseBytes = bytes;
        foreach (SitemapUrlEntry url in urls)
        {
            string entry = Entry(url, siteBaseUrl);
            int entryBytes = Encoding.UTF8.GetByteCount(entry);
            if (count > 0 && (count >= maxUrls || bytes + entryBytes > maxBytes))
            {
                shards.Add(current.Append(Tail).ToString());
                current = new StringBuilder(Head);
                count = 0;
                bytes = baseBytes;
            }
            current.Append(entry);
            count++;
            bytes += entryBytes;
        }
        if (count > 0) shards.Add(current.Append(Tail).ToString());
        return shards;
    }

    public static string Index(IEnumerable<(string Loc, DateTime? LastModified)> shards)
    {
        StringBuilder sb = new("<?xml version=\"1.0\" encoding=\"UTF-8\"?><sitemapindex xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">");
        foreach ((string loc, DateTime? lastModified) in shards)
        {
            sb.Append("<sitemap><loc>").Append(SecurityElement.Escape(loc)).Append("</loc>");
            if (lastModified is DateTime lm) sb.Append("<lastmod>").Append(lm.ToString("yyyy-MM-dd")).Append("</lastmod>");
            sb.Append("</sitemap>");
        }
        return sb.Append("</sitemapindex>").ToString();
    }

    private static string Entry(SitemapUrlEntry url, string siteBaseUrl)
    {
        string loc = SecurityElement.Escape(siteBaseUrl + url.Path) ?? string.Empty;
        return url.LastModified is DateTime lm
            ? $"<url><loc>{loc}</loc><lastmod>{lm:yyyy-MM-dd}</lastmod></url>"
            : $"<url><loc>{loc}</loc></url>";
    }
}
