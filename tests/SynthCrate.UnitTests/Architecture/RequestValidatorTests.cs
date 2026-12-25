using System.Reflection;
using FluentAssertions;
using FluentValidation;
using MediatR;
using SynthCrate.Application.Common.Behaviors;

namespace SynthCrate.UnitTests.Architecture;

/// <summary>
/// Every MediatR request has a FluentValidation validator, even one with nothing to check (CLAUDE.md, "Never"; D68). The list
/// holds the requests that had none when this test was written: mostly the dormant billing and payments modules, and reads
/// without input. It can only shrink. A new request without a validator fails, and so does a name that got its validator
/// or is gone but is still listed.
/// </summary>
public class RequestValidatorTests
{
    private static readonly string[] StillWithout =
    [
        "CancelPlanChangeCommand",
        "DeletePromoCodeCommand",
        "GetArtistQuery",
        "GetAuditLogVocabularyQuery",
        "GetCancellationQuoteQuery",
        "GetFailedSubscriptionRefundsQuery",
        "GetHelpSearchInsightsQuery",
        "GetLiveTrafficSnapshotQuery",
        "GetMrrHistoryQuery",
        "GetMrrMovementsQuery",
        "GetMyArtistQuery",
        "GetMyFeedbackReportsQuery",
        "GetOnboardingTourStatusQuery",
        "GetPaymentCapabilitiesQuery",
        "GetPlanUsageQuery",
        "GetPlanUsageReportQuery",
        "GetPlansQuery",
        "GetPlatformStatsQuery",
        "GetPokConnectionStatusQuery",
        "GetPromoCodeQuery",
        "GetPromoCodesQuery",
        "GetPublicPlansQuery",
        "GetRevenueRetentionQuery",
        "GetSubscriptionQuery",
        "HandleInvoicePaidCommand",
        "HandleRefundUpdatedCommand",
        "HandleSubscriptionDeletedCommand",
        "HandleSubscriptionUpdatedCommand",
        "SendSubscriptionCancelledNotificationCommand",
        "SetDunningExclusionCommand",
    ];

    [Fact]
    public void EveryRequest_HasAValidator_ExceptTheOnesListed()
    {
        Assembly application = typeof(ValidationBehavior<,>).Assembly;
        List<Type> classes = application.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }).ToList();
        HashSet<Type> validated = classes
            .SelectMany(t => t.GetInterfaces())
            .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IValidator<>))
            .Select(i => i.GenericTypeArguments[0])
            .ToHashSet();

        List<string> without = classes
            .Where(t => t.IsAssignableTo(typeof(IBaseRequest)) && !validated.Contains(t))
            .Select(t => t.Name)
            .Order(StringComparer.Ordinal)
            .ToList();

        without.Except(StillWithout).Should().BeEmpty("a new request needs an AbstractValidator, even an empty one");
        StillWithout.Except(without).Should().BeEmpty("the list may only shrink: take these names out");
    }
}
