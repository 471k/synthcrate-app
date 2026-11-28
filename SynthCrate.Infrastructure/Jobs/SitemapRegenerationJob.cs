using Hangfire;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SynthCrate.Application.Seo;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.Infrastructure.Jobs;

/// <summary>
/// Regenerates sitemap shards (risk-areas P6.5) into object storage under <c>seo/sitemaps/{type}-{n}.xml</c>, splitting at
/// <c>Seo:SitemapShardMaxUrls</c> or <c>Seo:SitemapShardMaxBytes</c>, whichever comes first, and deleting shards a type no
/// longer needs. Daily for every type, and enqueued for the affected types after a takedown, hide or suspension
/// (P5.4). Idempotent; one log line per run.
/// </summary>
[DisableConcurrentExecution(timeoutInSeconds: 1800)]
public class SitemapRegenerationJob(
    SitemapBuilder builder, IR2Service storage, IAppSettings settings, IOptions<SeoOptions> options, ILogger<SitemapRegenerationJob> logger)
{
    public async Task RunAsync(string[]? types, CancellationToken ct = default)
    {
        string site = settings.BaseUrl.TrimEnd('/');
        string[] which = types is { Length: > 0 } ? types : SitemapTypes.All;
        int shards = 0, urls = 0;
        foreach (string type in which.Where(t => SitemapTypes.All.Contains(t)))
        {
            List<Application.Public.Queries.SitemapUrlEntry> entries = await builder.EntriesAsync(type, ct);
            List<string> documents = SitemapShards.Split(entries, site, options.Value.SitemapShardMaxUrls, options.Value.SitemapShardMaxBytes);
            for (int i = 0; i < documents.Count; i++)
                await storage.UploadAsync(SitemapTypes.Key(type, i + 1), System.Text.Encoding.UTF8.GetBytes(documents[i]), "application/xml", ct);

            HashSet<string> keep = Enumerable.Range(1, documents.Count).Select(n => SitemapTypes.Key(type, n)).ToHashSet();
            foreach (R2ObjectInfo stale in (await storage.ListByPrefixAsync($"{SitemapTypes.StoragePrefix}{type}-", ct)).Where(o => !keep.Contains(o.Key)))
                await storage.DeleteAsync(stale.Key, ct);

            shards += documents.Count;
            urls += entries.Count;
        }
        logger.LogInformation("SitemapRegenerationJob: {Shards} shards, {Urls} URLs for {Types}", shards, urls, string.Join(",", which));
    }
}
