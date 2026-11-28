using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SynthCrate.Application.Seo;

/// <summary>
/// JSON-LD builders (risk-areas P6.3). Only properties defined on the schema.org type or a parent are used; the list
/// and where each is defined is in docs/claude/seo.md. Nothing that is not shown on the page is emitted, and never
/// <c>aggregateRating</c> or review markup. URLs are absolute; null values are omitted.
/// </summary>
public static class JsonLd
{
    public const string Context = "https://schema.org";

    /// <summary>
    /// Serialises with the default encoder (not the relaxed one), which escapes <c>&lt;</c>, <c>&gt;</c>, <c>&amp;</c>
    /// and quotes, so a title such as <c>&lt;/script&gt;</c> can never close the script element.
    /// </summary>
    public static string Serialize(JsonObject document) =>
        Prune(document)!.ToJsonString(new JsonSerializerOptions { Encoder = JavaScriptEncoder.Default });

    /// <summary>A graph of several nodes in one document.</summary>
    public static JsonObject Graph(params JsonObject?[] nodes) => new()
    {
        ["@context"] = Context,
        ["@graph"] = new JsonArray(nodes.Where(n => n is not null).Select(n => (JsonNode)n!).ToArray()),
    };

    public static JsonObject MusicRecording(
        string name, string url, JsonObject byArtist, JsonObject? inAlbum, int? durationMs, string? genre, DateTime? datePublished,
        string? image, string? description) => new()
        {
            ["@type"] = "MusicRecording",
            ["name"] = name,
            ["url"] = url,
            ["byArtist"] = byArtist,
            ["inAlbum"] = inAlbum,
            ["duration"] = durationMs is int ms ? IsoDuration(ms) : null,
            ["genre"] = genre,
            ["datePublished"] = datePublished?.ToString("yyyy-MM-dd"),
            ["image"] = image,
            ["description"] = description,
        };

    public static JsonObject MusicAlbum(string name, string url, JsonObject byArtist, IReadOnlyList<(string Name, string Url)> tracks,
        DateTime? datePublished, string? image) => new()
        {
            ["@type"] = "MusicAlbum",
            ["name"] = name,
            ["url"] = url,
            ["byArtist"] = byArtist,
            ["numTracks"] = tracks.Count,
            ["track"] = ItemList(tracks),
            ["datePublished"] = datePublished?.ToString("yyyy-MM-dd"),
            ["image"] = image,
        };

    /// <summary>A reference to a creator, nested in a recording or album.</summary>
    public static JsonObject ArtistRef(string name, string? url) => new() { ["@type"] = "MusicGroup", ["name"] = name, ["url"] = url };

    public static JsonObject MusicGroup(string name, string url, string? description, string? image, IReadOnlyList<(string Name, string Url)> tracks) => new()
    {
        ["@type"] = "MusicGroup",
        ["name"] = name,
        ["url"] = url,
        ["description"] = description,
        ["image"] = image,
        ["track"] = tracks.Count == 0 ? null : ItemList(tracks),
    };

    public static JsonObject ItemList(IReadOnlyList<(string Name, string Url)> items, string? name = null)
    {
        JsonArray elements = [];
        for (int i = 0; i < items.Count; i++)
            elements.Add(new JsonObject { ["@type"] = "ListItem", ["position"] = i + 1, ["name"] = items[i].Name, ["url"] = items[i].Url });
        return new JsonObject { ["@type"] = "ItemList", ["name"] = name, ["numberOfItems"] = items.Count, ["itemListElement"] = elements };
    }

    public static JsonObject Breadcrumbs(params (string Name, string Url)[] crumbs)
    {
        JsonArray elements = [];
        for (int i = 0; i < crumbs.Length; i++)
            elements.Add(new JsonObject { ["@type"] = "ListItem", ["position"] = i + 1, ["name"] = crumbs[i].Name, ["item"] = crumbs[i].Url });
        return new JsonObject { ["@type"] = "BreadcrumbList", ["itemListElement"] = elements };
    }

    /// <summary>ISO 8601 duration, e.g. 185000 ms → PT3M5S.</summary>
    public static string IsoDuration(int milliseconds)
    {
        TimeSpan t = TimeSpan.FromMilliseconds(milliseconds);
        string hours = t.Hours > 0 ? $"{(int)t.TotalHours}H" : string.Empty;
        return $"PT{hours}{t.Minutes}M{t.Seconds}S";
    }

    /// <summary>Drops null-valued properties at every depth.</summary>
    private static JsonNode? Prune(JsonNode? node)
    {
        switch (node)
        {
            case JsonObject obj:
                foreach (string key in obj.Where(p => p.Value is null).Select(p => p.Key).ToList()) obj.Remove(key);
                foreach (KeyValuePair<string, JsonNode?> p in obj.ToList()) Prune(p.Value);
                return obj;
            case JsonArray arr:
                foreach (JsonNode? item in arr) Prune(item);
                return arr;
            default:
                return node;
        }
    }
}
