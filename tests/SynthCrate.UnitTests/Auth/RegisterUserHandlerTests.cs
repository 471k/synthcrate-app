using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using SynthCrate.Application.Auth.Commands;
using SynthCrate.Contracts.Requests;
using SynthCrate.Domain.Exceptions;
using SynthCrate.Domain.Interfaces;

namespace SynthCrate.UnitTests.Auth;

public class RegisterUserHandlerTests
{
    private readonly IIdentityService _identity = Substitute.For<IIdentityService>();
    private readonly IEmailRenderer _emailRenderer = Substitute.For<IEmailRenderer>();
    private readonly INotificationService _notifications = Substitute.For<INotificationService>();
    private readonly IAppSettings _appSettings = Substitute.For<IAppSettings>();
    private readonly Guid _userId = Guid.NewGuid();

    public RegisterUserHandlerTests()
    {
        _appSettings.BaseUrl.Returns(string.Empty);
        _identity.GenerateEmailConfirmationTokenAsync(Arg.Any<Guid>()).Returns("token");
    }

    private RegisterUserHandler CreateSut() => new(
        _identity, _emailRenderer, _notifications, _appSettings,
        NullLogger<RegisterUserHandler>.Instance);

    private void IdentitySucceeds() =>
        _identity.CreateUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
                 .Returns((true, _userId, Array.Empty<string>()));

    [Fact]
    public async Task Handle_ValidRequest_DoesNotThrow()
    {
        IdentitySucceeds();

        Func<Task> act = () => CreateSut().Handle(
            new RegisterUserCommand(ValidRequest()), default);

        await act.Should().NotThrowAsync();
    }

    [Fact]
    public async Task Handle_IdentityFailure_ThrowsBusinessRuleViolationException()
    {
        _identity.CreateUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
                 .Returns((false, Guid.Empty, new[] { "Email already taken.", "Weak password." }));

        Func<Task> act = () => CreateSut().Handle(
            new RegisterUserCommand(ValidRequest()), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("*Email already taken*")
            .WithMessage("*Weak password*");
    }

    [Fact]
    public async Task Handle_SingleIdentityError_ThrowsWithThatMessage()
    {
        _identity.CreateUserAsync(Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<string?>())
                 .Returns((false, Guid.Empty, new[] { "Passwords must be at least 8 characters." }));

        Func<Task> act = () => CreateSut().Handle(
            new RegisterUserCommand(ValidRequest()), default);

        await act.Should().ThrowAsync<BusinessRuleViolationException>()
            .WithMessage("Passwords must be at least 8 characters.");
    }

    [Fact]
    public async Task Handle_ValidRequest_CallsIdentityServiceWithCorrectArguments()
    {
        IdentitySucceeds();

        await CreateSut().Handle(
            new RegisterUserCommand(new RegisterUserRequest("test@example.com", "Password1!", "listener", "Ana")),
            default);

        await _identity.Received(1).CreateUserAsync("test@example.com", "Password1!", "listener", "Ana");
    }

    private static RegisterUserRequest ValidRequest() =>
        new("test@example.com", "Password1!", "listener");
}
