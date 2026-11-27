using FluentAssertions;
using SynthCrate.Application.Social.Commands;
using SynthCrate.Domain.Constants;
using SynthCrate.Domain.Enums;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Social;

public class SocialCommandAuditTests
{
    private readonly Guid _id = Guid.NewGuid();

    [Fact]
    public void ArtistSubjectCommands_AuditAsArtistTargets()
    {
        (IAuditableCommand Command, string Action)[] cases =
        [
            (new UpdateSocialHandleCommand(SocialLinkSubjectType.Artist, _id, SocialPlatform.X, "h"), AuditActions.SocialHandleUpdated),
            (new RequestSocialVerificationCodeCommand(SocialLinkSubjectType.Artist, _id, SocialPlatform.X), AuditActions.SocialVerificationRequested),
            (new VerifySocialBioCodeCommand(SocialLinkSubjectType.Artist, _id, SocialPlatform.X), AuditActions.SocialVerificationAttempted),
            (new DisconnectSocialAccountCommand(SocialLinkSubjectType.Artist, _id, SocialPlatform.X), AuditActions.SocialDisconnected),
        ];

        foreach ((IAuditableCommand command, string action) in cases)
        {
            command.AuditAction.Should().Be(action);
            command.AuditTargetType.Should().Be(AuditTargetTypes.Artist);
            command.AuditTargetId.Should().Be(_id);
        }
    }

    [Fact]
    public void AuditActions_FollowTheNounDotVerbConvention()
    {
        string[] actions =
        [
            AuditActions.SocialHandleUpdated, AuditActions.SocialVerificationRequested,
            AuditActions.SocialVerificationAttempted, AuditActions.SocialDisconnected,
            AuditActions.SocialConnectedViaOAuth,
        ];

        actions.Should().OnlyContain(a => a.StartsWith("SocialLink.") && a.Split('.').Length == 2);
    }
}
