using SynthCrate.Application.Catalog;
using SynthCrate.Domain.Entities;

namespace SynthCrate.Application.Charts;

/// <summary>
/// Chart eligibility, defined apart from visibility (risk-areas P1.3): a track can be visible and still not be
/// eligible for charts. Eligible = publicly visible (<see cref="CatalogVisibility"/>) + not excluded by fraud logic +
/// from a play source the F7 configuration allows. The play-level parts (fraud exclusions, anonymous and embed
/// sources) are applied to play events by P4's sweep and aggregation; this is the track-level part every chart
/// computation and chart read composes.
/// </summary>
public static class ChartEligibility
{
    public static IQueryable<Track> WhereChartEligible(this IQueryable<Track> tracks) =>
        tracks.WherePubliclyVisible();
}
