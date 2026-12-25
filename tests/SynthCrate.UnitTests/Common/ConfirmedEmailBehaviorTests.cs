using FluentAssertions;
using MediatR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using SynthCrate.API.Extensions;
using SynthCrate.Application.Common.Behaviors;
using SynthCrate.Application.Tracks.Commands;
using SynthCrate.Application.Uploads;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Common;

public record ConfirmedEmailFakeCommand : IRequest<string>, IRequiresConfirmedEmail;

/// <summary>D68 (PD191, SE11): who gets past <see cref="ConfirmedEmailBehavior{TRequest,TResponse}"/>, what carries the marker, and that the API registers it.</summary>
public class ConfirmedEmailBehaviorTests
{
    private readonly ICurrentUser _user = Substitute.For<ICurrentUser>();
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly Guid _userId = Guid.NewGuid();
    private bool _handled;

    private Task<string> SendAsync<TRequest>(TRequest request, string role, bool confirmed) where TRequest : notnull
    {
        _user.UserId.Returns(_userId);
        _user.Role.Returns(role);
        _identity.IsEmailConfirmedAsync(_userId, Arg.Any<CancellationToken>()).Returns(confirmed);
        return new ConfirmedEmailBehavior<TRequest, string>(_user, _identity).Handle(request, _ =>
        {
            _handled = true;
            return Task.FromResult("ok");
        }, CancellationToken.None);
    }

    [Theory]
    [InlineData("creator")]
    [InlineData("label_manager")]
    [InlineData("listener")]
    public async Task AnUnconfirmedEmail_StopsAMarkedCommand_BeforeItsHandler(string role)
    {
        Func<Task> act = () => SendAsync(new ConfirmedEmailFakeCommand(), role, confirmed: false);

        await act.Should().ThrowAsync<EmailNotConfirmedException>()
            .WithMessage("Confirm your email address first. We can send the link again.");
        _handled.Should().BeFalse();
    }

    [Fact]
    public async Task AConfirmedEmail_Passes() =>
        (await SendAsync(new ConfirmedEmailFakeCommand(), "creator", confirmed: true)).Should().Be("ok");

    [Fact]
    public async Task AnAdmin_Passes_Unconfirmed() =>
        (await SendAsync(new ConfirmedEmailFakeCommand(), "admin", confirmed: false)).Should().Be("ok");

    [Fact]
    public async Task ACommandWithoutTheMarker_IsNotChecked()
    {
        (await SendAsync(new PlainFakeCommand(), "creator", confirmed: false)).Should().Be("ok");
        await _identity.DidNotReceiveWithAnyArgs().IsEmailConfirmedAsync(default, default);
    }

    // The three commands that put a creator's work on the site. Add to this list on purpose, never by accident.
    [Fact]
    public void UploadingAndPublishing_CarryTheMarker_AndNothingElseDoes() =>
        typeof(ConfirmedEmailBehavior<,>).Assembly.GetTypes()
            .Where(t => t is { IsClass: true } && t.IsAssignableTo(typeof(IRequiresConfirmedEmail)))
            .Should().BeEquivalentTo(
                [typeof(StartOriginalUploadCommand), typeof(CompleteOriginalUploadCommand), typeof(PublishTrackCommand)]);

    [Fact]
    public void TheApi_RegistersIt_RightAfterValidation()
    {
        ServiceCollection services = new();
        services.AddApplicationPipeline();

        services.Where(s => s.ServiceType == typeof(IPipelineBehavior<,>)).Select(s => s.ImplementationType).Should().Equal(
            typeof(ValidationBehavior<,>), typeof(ConfirmedEmailBehavior<,>), typeof(PlanLimitBehavior<,>), typeof(AuditLogBehavior<,>));

        // Program.cs is top-level statements that need the whole environment to run, so its call is read, not run.
        DirectoryInfo? root = new(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "SynthCrate.slnx"))) root = root.Parent;
        File.ReadAllText(Path.Combine(root!.FullName, "SynthCrate.API", "Program.cs"))
            .Should().Contain("builder.Services.AddApplicationPipeline();").And.NotContain("typeof(IPipelineBehavior<,>)");
    }
}
