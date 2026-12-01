namespace SynthCrate.Application.Catalog.Delete;

/// <summary>
/// The delete flow's restore window (configuration section <c>CatalogDelete</c>, D19 DL3). An admin can restore a deleted
/// track or release for this many days; after it the purge job removes its audio from storage and a restore is refused.
/// </summary>
public class CatalogDeleteOptions
{
    public const string SectionName = "CatalogDelete";

    public int RestoreDays { get; set; } = 30;
}
